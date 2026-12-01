using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Inventory;

public sealed partial class CargoContainerAssemblyTests
{
    [Fact]
    public void NativeContainerRepackagingResetsInstanceStateAtTheExactAuditExpiry()
    {
        TestClock clock = new();
        using Fixture f = new(clock);
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw("INSERT OR IGNORE INTO SourceRecord VALUES ('client/typelist','298','{{}}');");
        }
        long station = ContractAssetTestData.Station;
        long container = f.Assembled();
        long trashable = f.Assembled();
        long standard = f.Assembled(SmallStandardContainer);
        string binding = f.Open(container);
        Assert.Same(PilotCallResult.None, f.Service("SetPassword", [1L, null, "old-password"], binding));
        var store = f.Db.Services.GetRequiredService<ICargoContainers>();
        store.Rename(Owner, container, "Instance label");
        long content = f.Add(InventoryDefinitions.CivilianMinerType, 1);
        string standardBinding = f.Open(standard);
        Assert.Same(PilotCallResult.None, f.Service("Add", [content, station], standardBinding));
        Assert.IsType<PilotCallResult.Failure>(Repackage(standard));
        Assert.Single(store.Read(Owner, standard, new()).Items);
        Assert.Same(PilotCallResult.None, f.Service("Add", [content, standard], "@hangar"));
        clock.AdvanceWallTime(TimeSpan.FromDays(21) - TimeSpan.FromTicks(1));
        Assert.IsType<PilotCallResult.Failure>(f.Service("TrashItems", [new List<object?> { trashable }, station]));
        Assert.Equal("CanNotRepackageALSC", Assert.IsType<PilotCallResult.NamedFailure>(Repackage(standard, container)).Name);
        Assert.True(Assert.Single(f.Items(station, SmallStandardContainer)).Singleton);
        Assert.True(Assert.Single(f.Items(station, StationContainer), item => item.Id == container).Singleton);
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Same(PilotCallResult.None, f.Service("TrashItems", [new List<object?> { trashable }, station]));
        Assert.Same(PilotCallResult.None, Repackage(standard, container));
        Assert.False(Assert.Single(f.Items(station, SmallStandardContainer)).Singleton);
        Assert.False(Assert.Single(f.Items(station, StationContainer)).Singleton);
        Assert.Same(PilotCallResult.None, f.Call([container, null, 0d]));
        Assert.Null(store.RetrievePassword(Owner, container, CargoContainerPasswordType.General));
        Assert.Empty(store.Names(Owner, new HashSet<long> { container }));
        Assert.Equal(CargoContainerAuditAction.Assemble, Assert.Single(store.AuditLog(Owner, container, new(null, 1, true), new())).Action);

        PilotCallResult Repackage(params long[] items) =>
            f.Service(
                "RepackageItems",
                [new Dictionary<long, object?> { [station] = items.Select(id => (object?)new object?[] { id, station }).ToList() }],
                "repackagingSvc"
            );
    }

    [Fact]
    public void AuditHistoryMigrationRetainsVersion259ContainerSettings()
    {
        using Fixture f = new();
        long container = f.Assembled();
        var world = f.Db.Services.GetRequiredService<ICargoContainers>();
        world.Rename(Owner, container, "Preexisting label");
        world.SetPassword(Owner, container, CargoContainerPasswordType.General, null, "preexisting");
        f.Context.Dispose();
        f.Db.Services.Dispose();
        using (WorldDbContext saved = new(f.Db.Path))
        {
            saved.Database.ExecuteSqlRaw("ALTER TABLE WorldCargoContainer DROP COLUMN AuditLogJson; PRAGMA user_version=259");
        }
        WorldInitialization.Initialize(new(f.Db.Path));
        using var reopened = ServerServices.Build(new(f.Db.Path), liveWorld: true);
        var store = reopened.GetRequiredService<ICargoContainers>();
        Assert.Equal("Preexisting label", Assert.Single(store.Names(Owner, new HashSet<long> { container })).Name);
        Assert.Equal("preexisting", store.RetrievePassword(Owner, container, CargoContainerPasswordType.General));
        Assert.Empty(store.AuditLog(Owner, container, new(null, 1, true), new()));
        store.Rename(Owner, container, "New label");
        Assert.Equal(CargoContainerAuditAction.SetName, Assert.Single(store.AuditLog(Owner, container, new(null, 1, true), new())).Action);
    }

    [Fact]
    public void NativeContainerAuditPagesHistoryAndRedactsPasswordsAcrossCheckpoint()
    {
        using Fixture f = new();
        long container = f.Assembled();
        string binding = f.Open(container);
        Assert.Same(PilotCallResult.None, f.Service("SetPassword", [1L, null, "general"], binding));
        Assert.Same(PilotCallResult.None, f.Service("ALSCConfigSet", [(long)CargoContainerConfiguration.PasswordToViewLog], binding));
        using var second = f.AnotherContext();
        string secondBinding = f.Open(container, second);
        Assert.Equal(
            "SCGeneralPasswordRequired",
            Assert.IsType<PilotCallResult.NamedFailure>(f.Service("ALSCLogGet", [null, 1L, 1L], secondBinding, context: second)).Name
        );
        Assert.IsType<PilotCallResult.Failure>(f.Service("EnterPassword", [1L, "incorrect"], secondBinding, context: second));
        Assert.Same(PilotCallResult.None, f.Service("EnterPassword", [1L, "general"], secondBinding, context: second));

        var store = f.Db.Services.GetRequiredService<ICargoContainers>();
        for (int index = 0; index < 47; index++)
        {
            store.Rename(Owner, container, $"Audit event {index}");
        }
        var reply = Assert.IsType<CompatibilityRowset>(Success(f.Service("ALSCLogGet", [null, 1L, 1L], secondBinding, context: second)));
        var first = reply.Rows.Cast<CargoContainerAuditRow>().Select(row => row.Entry).ToArray();
        Assert.Equal(50, first.Length);
        Assert.Equal(CargoContainerAuditAction.Assemble, first[0].Action);
        Assert.Equal(Owner, first[0].Argument1);
        Assert.Equal(StationContainer, first[0].Argument2);
        Assert.Equal(CargoContainerAuditAction.EnterPassword, first[3].Action);
        Assert.False(first[3].Succeeded);
        Assert.True(first[4].Succeeded);
        Assert.Equal(1, first[3].Argument1);
        Assert.Equal(0, first[3].Argument2);
        var decoded = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(reply)));
        Assert.Equal("eve.common.script.sys.rowset.Rowset", decoded.Name);
        var fields = BlueRead.Fields(decoded.State);
        Assert.Equal(reply.Header, Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text));
        Assert.Equal(50, Assert.IsType<List<object?>>(fields["lines"]).Count);

        var next = store.AuditLog(Owner, container, new(null, first[^1].Id, true), new("general"));
        Assert.Equal(2, next.Count);
        Assert.All(next, entry => Assert.True(entry.Id > first[^1].Id));
        Assert.Equal(first[^1], store.AuditLog(Owner, container, new(null, next[0].Id, false), new("general"))[0]);
        second.Dispose();
        f.Context.Dispose();
        f.Db.Services.Dispose();
        using var reopened = ServerServices.Build(new(f.Db.Path), liveWorld: true);
        Assert.Equal(
            next,
            reopened.GetRequiredService<ICargoContainers>().AuditLog(Owner, container, new(null, first[^1].Id, true), new("general"))
        );
    }
}
