using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Modding;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Modding;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Administration;

public sealed class SystemSecurityModTests
{
    private const int System = 30000142;
    private const long TestAccount = 1000001;

    [Fact]
    public void NativeMapSecurityReadsFollowTheActivatedCatalogAndEnforceCrimewatch()
    {
        using TestWorld world = new();
        WorldDatabase database = new(world.Path);
        using (var action = new WorldActionScope(database, new(pilots: [world.Store.FindPilot(TestAccount)!.PilotId])))
        {
            var account = action.World.Set<Account>().Find(TestAccount)!;
            account.CloneGrade = AccountCloneGrade.Alpha;
            account.OmegaExpiresAt = 0;
            action.Commit();
        }
        world.Services.Dispose();

        using (CatalogDbContext catalog = new(database.OriginalCatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/systems','30000142','{{"securityStatus":0.8,"pseudoSecurity":0.8,"factionID":500001}}'),
                    ('client/solarsystemcontent','30000142','{{"security":0.8}}');
                """
            );
        }
        byte[] original = File.ReadAllBytes(database.OriginalCatalogPath);
        AssertWorld(active: false);

        string set = new('8', 64);
        string directory = SkillPackageActivation.DirectoryPath(world.Path, set);
        Directory.CreateDirectory(directory);
        string projected = Path.Combine(directory, "catalog.sqlite");
        File.Copy(database.OriginalCatalogPath, projected);

        var mod = Package(new ModSystemSecurity(System, 0.2));
        Assert.Throws<InvalidDataException>(() => ModPackages.Validate(mod.Manifest with { ApiVersion = ModFormat.TravelApiVersion }));
        var missingValue = mod with
        {
            Contents = new Dictionary<string, byte[]> { [ModSystemSecurity.PackagePath] = "[{\"systemId\":30000142}]"u8.ToArray() },
        };
        Assert.Throws<JsonException>(() => SystemSecurityProjection.Apply(projected, [missingValue]));
        Assert.Throws<InvalidDataException>(() => SystemSecurityProjection.Apply(projected, [mod, mod]));
        Assert.Throws<InvalidDataException>(() =>
            SystemSecurityProjection.Apply(projected, [Package(new(System, 0.2), new(30999999, 0.1))])
        );
        Assert.Equal(0.8, CatalogProvider.Open(projected).SystemSecurity[System]);
        Assert.Empty(CatalogProvider.Open(projected).SystemSecurityChanges);

        SystemSecurityProjection.Apply(projected, [mod]);
        File.WriteAllText(Path.Combine(directory, "skills.json"), "[]");
        File.WriteAllText(
            Path.Combine(directory, "package.json"),
            JsonSerializer.Serialize(new SkillClientPackage(set, 0, new string('9', 64), 1), ModFormat.Json)
        );
        string marker = Path.GetFullPath(world.Path) + ".skills-active";
        File.WriteAllText(marker, set);
        AssertWorld(active: true);
        File.Delete(marker);
        AssertWorld(active: false);
        Assert.Equal(original, File.ReadAllBytes(database.OriginalCatalogPath));

        void AssertWorld(bool active)
        {
            WorldDatabase current = new(world.Path);
            using var services = ServerServices.Build(current, liveWorld: true, simulationObjects: false);
            using var scope = services.CreateScope();
            var store = services.GetRequiredService<SqliteWorld>();
            var pilot = store.FindPilot(TestAccount)!;
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            var objects = services.GetRequiredService<ISystemObjects>().Load(pilot.SystemId);
            using PilotCallContext context = new(
                TestAccount,
                pilot.Account,
                [pilot],
                p => new(store, p, TimeProvider.System, new(), objects),
                42,
                SignedSettings.Empty
            );
            Assert.False(context.Selected);
            var selection = Assert.IsType<BlueInstance>(Read("map", "GetSecurityModifiedSystems"));
            var fields = BlueRead.Fields(selection.State);
            Assert.Equal(
                new[] { "solarSystemID", "security", "modifiedSecurity" },
                Assert.IsType<List<object?>>(fields["header"]).Select(BlueRead.Text)
            );
            var mapRows = Assert.IsType<List<object?>>(fields["lines"]);
            context.Select(pilot);
            var bySystem = Read("securityMgr", "get_modified_systems");
            var safety = scope.ServiceProvider.GetRequiredService<IPilotSafety>();
            if (active)
            {
                Assert.Equal(new object?[] { (long)System, 0.8, 0.2 }, Assert.IsType<object?[]>(Assert.Single(mapRows)));
                var entry = Assert.Single(Assert.IsType<Dictionary<long, object?>>(bySystem));
                Assert.Equal((long)System, entry.Key);
                var details = BlueRead.Fields(Assert.IsType<BlueInstance>(entry.Value).State);
                Assert.Equal((long)System, details["solarSystemID"]);
                Assert.Equal(0.2, details["modifiedSecurity"]);
                safety.Set(pilot.PilotId, ShipSafetyLevel.Disabled);
                Assert.Equal(ShipSafetyLevel.Disabled, safety.Read(pilot.PilotId));
            }
            else
            {
                Assert.Empty(mapRows);
                Assert.Empty(Assert.IsType<Dictionary<string, object?>>(bySystem));
                Assert.Throws<InvalidDataException>(() =>
                {
                    safety.Set(pilot.PilotId, ShipSafetyLevel.Disabled);
                });
            }
            Assert.Equal(active ? 0.2 : 0.8, current.Catalog.SystemSecurity[System]);

            object? Read(string service, string method)
            {
                var result = router.Call(context, service, method, Array.Empty<object?>(), _ => { });
                return BlueMarshal.Decode(Assert.IsType<PilotCallResult.Success>(result).Reply.EncodeReply());
            }
        }
    }

    private static ModPackage Package(params ModSystemSecurity[] changes)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(changes, ModFormat.Json);
        var manifest = new ModManifest
        {
            Id = "test.system-security",
            Name = "System security test",
            ApiVersion = ModFormat.SecurityApiVersion,
            CatalogFingerprint = new string('A', 64),
            Files = [new(ModSystemSecurity.PackagePath, ModPackages.Hash(data), data.Length)],
        };
        ModPackages.Validate(manifest);
        return new(manifest, "test", new Dictionary<string, byte[]> { [ModSystemSecurity.PackagePath] = data });
    }
}
