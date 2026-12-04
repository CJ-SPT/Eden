using System.Net;
using System.Net.Sockets;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Operations;
using Eden.Protocol.Docking;
using Eden.Protocol.Mining;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.Server;
using Eden.Server.Launcher;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Hosting;

public sealed class ServerServicesTests
{
    [Theory]
    [InlineData("""{"DiskBackedWorld": true}""", true)]
    [InlineData("""{"DiskBackedWorld": false}""", false)]
    [InlineData("{}", null)]
    public void ServerConfigSelectsLiveSqliteAndCheckpointBacking(string json, bool? diskBackedWorld)
    {
        using TestWorld world = new();
        string path = Path.Combine(Path.GetDirectoryName(world.Path)!, "server.json");
        File.WriteAllText(path, json);
        var options = LauncherOptions.Load(path);
        Assert.Equal(diskBackedWorld, options.DiskBackedWorld);

        using var services = ServerServices.Build(new(world.Path), new TestClock(), options, liveWorld: true);
        bool diskSqlite = diskBackedWorld ?? Environment.GetEnvironmentVariable("EDEN_LIVE_SQLITE_FILE") == "1";
        bool diskCheckpoint = diskBackedWorld ?? Environment.GetEnvironmentVariable("EDEN_CHECKPOINT_CAPTURE_FILE") == "1";
        AssertWorldBacking(services.GetRequiredService<LiveWorld>(), diskSqlite, diskCheckpoint);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ActivatedWorldBackingOverridesServerConfigAfterRestart(bool diskBackedWorld)
    {
        using TestWorld fixture = new();
        TestClock clock = new();
        LauncherOptions options = new() { DiskBackedWorld = !diskBackedWorld };
        using (var services = ServerServices.Build(new(fixture.Path), clock, options, liveWorld: true))
        {
            var configuration = services.GetRequiredService<IWorldConfiguration>();
            var state = configuration.Read();
            var draft = state.Active.Draft;
            var settings = draft.Settings with { Simulation = draft.Settings.Simulation with { DiskBackedWorld = diskBackedWorld } };
            var saved = configuration.Save(state.Generation, draft with { Settings = settings }, "Server backing test");
            Assert.Null(saved.Active.Draft.Settings.Simulation.DiskBackedWorld);
            Assert.Equal(diskBackedWorld, saved.Pending!.Draft.Settings.Simulation.DiskBackedWorld);
            AssertWorldBacking(services.GetRequiredService<LiveWorld>(), !diskBackedWorld, !diskBackedWorld);
        }

        WorldDatabase database = new(fixture.Path);
        WorldInitialization.Initialize(database, clock);
        using var restarted = ServerServices.Build(database, clock, options, liveWorld: true);
        var active = restarted.GetRequiredService<IWorldConfiguration>().Read();
        Assert.Null(active.Pending);
        Assert.Equal(diskBackedWorld, active.Active.Draft.Settings.Simulation.DiskBackedWorld);
        AssertWorldBacking(restarted.GetRequiredService<LiveWorld>(), diskBackedWorld, diskBackedWorld);
    }

    private static void AssertWorldBacking(LiveWorld live, bool diskSqlite, bool diskCheckpoint)
    {
        var backing = new SqliteConnectionStringBuilder(live.ConnectionString);
        Assert.Equal(diskSqlite ? SqliteOpenMode.ReadWrite : SqliteOpenMode.Memory, backing.Mode);
        live.ObjectsChanged();
        using var snapshot = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
        Assert.Equal(diskCheckpoint, snapshot.CaptureFile is not null);
    }

    [Fact]
    public async Task LauncherTicketsUseTheHostClockAndIdentity()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock);
        LauncherOptions options = new() { Name = "Launcher integration" };
        using var services = ServerServices.Build(new WorldDatabase(world.Path), clock, options);
        Assert.Same(options, services.GetRequiredService<LauncherOptions>());
        var accounts = services.GetRequiredService<LauncherStore>();
        accounts.Initialize();
        const string password = "launcher integration password";
        var account = accounts.Register(new("Launcher Integration", password));
        var session = accounts.SignIn(new("Launcher Integration", password, false));
        var identity = services.GetRequiredService<ILoginIdentity>();
        string ticket = (await accounts.IssueTicketAsync(session.AccessToken)).Ticket;
        Assert.Equal(account.AccountId, await identity.ValidateTicketAsync(ticket, CancellationToken.None));
        Assert.Null(await identity.ValidateTicketAsync(ticket, CancellationToken.None));
        Assert.Equal((long)PilotRole.Player, identity.ReadRoles(account.AccountId));
        string expired = (await accounts.IssueTicketAsync(session.AccessToken)).Ticket;
        clock.AdvanceWallTime(TimeSpan.FromSeconds(LauncherStore.TicketSeconds));
        Assert.Null(await identity.ValidateTicketAsync(expired, CancellationToken.None));
    }

    [Fact]
    public void SharesWorldAndGateButIsolatesPilotSessions()
    {
        using TestWorld world = new();
        using var first = world.Services.CreateScope();
        using var second = world.Services.CreateScope();
        var session = first.ServiceProvider.GetRequiredService<IPilotSession>();
        Assert.Same(session, first.ServiceProvider.GetRequiredService<PilotServices>());
        Assert.Contains(
            first.ServiceProvider.GetRequiredService<CatalogReadScope>(),
            first.ServiceProvider.GetServices<IPilotOperationScope>()
        );
        Assert.Single(first.ServiceProvider.GetServices<IPilotOperationScope>());
        Assert.Contains(
            first.ServiceProvider.GetRequiredService<MiningHandler>(),
            first.ServiceProvider.GetServices<IModuleEffectSource>()
        );
        Assert.NotSame(session, second.ServiceProvider.GetRequiredService<IPilotSession>());
        Assert.Same(world.Store, first.ServiceProvider.GetRequiredService<IPilotLookup>());
        Assert.IsType<PilotHealthStore>(first.ServiceProvider.GetRequiredService<IPilotHealth>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IPilotHealth>(), first.ServiceProvider.GetRequiredService<IPilotHealth>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<IPilotHealth>(), second.ServiceProvider.GetRequiredService<IPilotHealth>());
        Assert.Same(world.Store, second.ServiceProvider.GetRequiredService<IShipPositionStore>());
        Assert.Same(first.ServiceProvider.GetRequiredService<PilotGate>(), second.ServiceProvider.GetRequiredService<PilotGate>());
        Assert.Throws<InvalidOperationException>(() => world.Services.GetRequiredService<ClientConnection>());
    }

    [Fact]
    public async Task MalformedLoginDoesNotOccupyAnAccount()
    {
        using TestWorld world = new();
        using var scope = world.Services.CreateScope();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        using TcpClient client = new();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using TcpClient accepted = await listener.AcceptTcpClientAsync(timeout.Token);
        using ConnectionAdmission admission = new(world.Services.GetRequiredService<PilotGate>());
        Task serving = scope.ServiceProvider.GetRequiredService<ClientConnection>().ServeAsync(accepted, admission, timeout.Token);
        Assert.True(accepted.NoDelay);
        var wire = client.GetStream();
        await PacketStream.ReadAsync(wire, timeout.Token);
        await PacketStream.WriteAsync(
            wire,
            Convert.FromHexString("7E00000000140604E899020005F001080AC3F5285C8F0238400458E13700130A5632342E303140636370"),
            timeout.Token
        );
        // An incomplete key exchange has no authenticated account.
        await PacketStream.WriteAsync(wire, BlueMarshal.Encode(new object?[] { null, "VK", null }), timeout.Token);
        var gate = world.Services.GetRequiredService<PilotGate>();
        await PacketStream.WriteAsync(wire, BlueMarshal.Encode(null), timeout.Token);
        await serving;
        Assert.True(gate.TryEnter(1000001));
        Assert.True(gate.TryEnter(1000002));
        Assert.False(gate.TryEnter(1000001));
        gate.Leave(1000001);
        Assert.True(gate.TryEnter(1000001));
        Assert.False(gate.TryEnter(1000002));
    }
}
