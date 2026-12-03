using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.Server.Authentication;
using Eden.Server.Launcher;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed class EncodedFragmentTests
{
    [Fact]
    public async Task NativeDecodeServesOnlyAuthorizedFragmentMediaAndExpiresWithoutConsumingInventory()
    {
        const int station = 60003760;
        const int system = 30000142;
        const int fragment = 65020;
        const int unmappedType = 65021;
        const long leaderId = 90000001;
        const long leaderAccount = 1000001;
        const long memberAccount = 1000002;
        const long office = CorporationStorageRules.FirstOfficeId;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        WorldDatabase database = new(fixture.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES(17,'Commodity');
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES(280,'General',17);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES(65020,'Fragment',280),(65021,'Other Fragment',280);
                INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES
                    ('client/typelist','492',json_object('includedTypeIDs',json_array(65020,65021)));
                """
            );
        }
        var root = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(database.Path)!, "fragments"));
        byte[] png = DiscoverySampleAsset.Png(0);
        File.WriteAllBytes(Path.Combine(root.FullName, "65020.png"), png);
        File.WriteAllBytes(Path.Combine(root.FullName, "65021.png"), "Not a PNG"u8.ToArray());
        File.WriteAllBytes(Path.Combine(root.FullName, "34.png"), png);
        fixture.Services.Dispose();

        LauncherOptions options = new() { ApiPort = AvailablePort() };
        using var host = ServerServices.Build(
            database,
            clock,
            options,
            population: new TestNpcPopulationSeeder(),
            liveWorld: true,
            simulationObjects: false,
            encodedFragments: new(root.FullName)
        );
        var live = host.GetRequiredService<LiveWorld>();
        long personalId;
        long corporateId;
        long unmapped;
        long wrongType;
        using (var setup = live.Economy.Begin())
        {
            setup.Add(
                new SavedCorporationOffice
                {
                    Id = office,
                    CorporationId = corporation,
                    StationId = station,
                    SystemId = system,
                }
            );
            personalId = Add(leaderId, station, (int)InventoryFlag.Hangar, fragment);
            corporateId = Add(corporation, office, CorporationStorageRules.FirstFlag, fragment);
            unmapped = Add(leaderId, station, (int)InventoryFlag.Hangar, unmappedType);
            wrongType = Add(leaderId, station, (int)InventoryFlag.Hangar, 34);
            setup.Commit();

            long Add(long owner, long location, int flag, int type)
            {
                long id = setup.NextItemId();
                setup.Add(
                    new OwnedItem
                    {
                        Id = id,
                        TypeId = type,
                        OwnerId = owner,
                        LocationId = location,
                        FlagId = flag,
                        Quantity = 2,
                    }
                );
                return id;
            }
        }

        using CorporationTestClient leader = new(host, leaderAccount);
        using CorporationTestClient member = new(host, memberAccount);
        Assert.Same(PilotCallResult.None, member.CallService("encodedItems", "DecodeItem", [personalId]));
        Assert.Same(PilotCallResult.None, member.CallService("encodedItems", "DecodeItem", [corporateId]));
        Assert.Same(PilotCallResult.None, leader.CallService("encodedItems", "DecodeItem", [unmapped]));
        Assert.Same(PilotCallResult.None, leader.CallService("encodedItems", "DecodeItem", [wrongType]));
        Assert.IsType<PilotCallResult.Failure>(leader.CallService("encodedItems", "DecodeItem", [personalId, fragment]));
        string url = FragmentUrl(leader, personalId);
        Assert.Equal(url, FragmentUrl(leader, corporateId));
        Assert.EndsWith(".png", url);
        Assert.Equal(options.ApiOrigin.Authority, new Uri(url).Authority);

        LauncherReadiness readiness = new();
        readiness.Open(
            new(host.GetRequiredService<LauncherStore>(), host.GetRequiredService<DevelopmentIdentity>(), null, null, null)
            {
                EncodedFragments = host.GetRequiredService<EncodedFragmentMedia>(),
            }
        );
        await using var api = LauncherApi.Create(options, readiness);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await api.StartAsync(timeout.Token);
        using HttpClient http = new();
        using var response = await http.GetAsync(url, timeout.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal(png, await response.Content.ReadAsByteArrayAsync(timeout.Token));
        using HttpRequestMessage range = new(HttpMethod.Get, url);
        range.Headers.Range = new RangeHeaderValue(0, 15);
        using var part = await http.SendAsync(range, timeout.Token);
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(png[..16], await part.Content.ReadAsByteArrayAsync(timeout.Token));
        using var forged = await http.GetAsync(url.Replace("/65020/", "/34/", StringComparison.Ordinal), timeout.Token);
        Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);
        clock.AdvanceWallTime(TimeSpan.FromMinutes(5));
        using var expired = await http.GetAsync(url, timeout.Token);
        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        Assert.NotEqual(url, FragmentUrl(leader, personalId));
        Assert.Equal(2, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(personalId)!.Quantity));
        Assert.Equal(2, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(corporateId)!.Quantity));
        await api.StopAsync(timeout.Token);
    }

    private static string FragmentUrl(CorporationTestClient client, long item)
    {
        var result = Assert.IsType<PilotCallResult.Success>(client.CallService("encodedItems", "DecodeItem", [item]));
        return BlueRead.Text(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)));
    }

    private static int AvailablePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
