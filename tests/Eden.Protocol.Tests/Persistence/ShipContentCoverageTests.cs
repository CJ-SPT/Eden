using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Content;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Thermal;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Persistence;

public sealed class ShipContentCoverageTests
{
    [Fact]
    public void PublishedInventoryRetainsUnknownExternalAndDeferredEntriesAndRequiresAnNpcHost()
    {
        using CatalogFixture fixture = new();
        fixture.Add(900001, 900101, InventoryCategory.Module);
        fixture.Add(900002, 900102, InventoryCategory.Module, published: false);
        fixture.Add(900003, 900103, InventoryCategory.Material);
        fixture.Add(900004, 900104, InventoryCategory.StructureModule);
        fixture.Add(900005, 4777, InventoryCategory.Fighter);
        fixture.Add(900006, 954, InventoryCategory.Subsystem, tech: 3);
        fixture.Add(900007, 963, InventoryCategory.Ship, tech: 3);
        fixture.Add(900008, 38, InventoryCategory.Module, meta: 15);
        fixture.Add(34580, 53, InventoryCategory.Module);
        using CatalogDbContext catalog = new(fixture.Path);
        var report = ShipContentAudit.Read(catalog);
        Assert.Equal(BuildContentPolicy.PinnedBuild, report.Build);
        Assert.Equal(report.Entries.Count, report.Totals.Sum(total => total.Count));
        Assert.DoesNotContain(report.Entries, entry => entry.TypeId is 900002 or 900003);
        Assert.Equal(ContentSupportState.EvidenceBlocked, Entry(900001).State);
        Assert.Equal(ContentSupportState.ExternalDependency, Entry(900004).State);
        Assert.Equal(ContentSupportState.ExternalDependency, Entry(900005).State);
        Assert.Equal(ContentSupportState.Planned, Entry(900006).State);
        Assert.Contains(Entry(900006).Checks, check => check.Milestone == ShipContentMilestone.TechThree && !check.Implemented);
        Assert.Contains(Entry(900007).Checks, check => check.Operation == ContentOperation.Assembly && !check.Implemented);
        Assert.Equal(ContentSupportState.DeferredSpecial, Entry(900008).State);
        var integratedWeapon = Entry(34580);
        Assert.False(integratedWeapon.Admitted);
        Assert.Equal(ContentSupportState.EvidenceBlocked, integratedWeapon.State);
        Assert.Contains(integratedWeapon.Issues, issue => issue.Reason.Contains("verified NPC firing host", StringComparison.Ordinal));
        Assert.All(
            report.Entries,
            entry =>
            {
                Assert.True(entry.Checks.Count + entry.Issues.Count > 0);
                Assert.All(entry.Checks, check => Assert.True(Enum.IsDefined(check.Milestone)));
                Assert.All(entry.Issues, issue => Assert.True(Enum.IsDefined(issue.Milestone)));
            }
        );
        Assert.Equal(report.Entries.Select(entry => entry.TypeId).Order(), report.Entries.Select(entry => entry.TypeId));
        Assert.Equal(ShipContentAudit.Serialize(report), ShipContentAudit.Serialize(ShipContentAudit.Read(catalog)));

        ShipContentCoverageEntry Entry(int id) => Assert.Single(report.Entries, entry => entry.TypeId == id);
    }

    [Fact]
    public void StasisWebificationProbeIsAdmittedByTheProductionChargeClassifier()
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadInterdiction(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var probe = Assert.Single(ShipContentAudit.Read(catalog).Entries, entry => entry.TypeId == InterdictionRules.WebificationProbe);
        Assert.True(probe.Admitted);
        Assert.Equal(ContentSupportState.Complete, probe.State);
        Assert.Contains(probe.Checks, check => check.Operation == ContentOperation.ChargeLoading && check.Implemented);
    }

    [Fact]
    public void PublishedStandupChargesPassLoadingAndOperationCoverage()
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadStructures(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var entries = ShipContentAudit.Read(catalog).Entries.ToDictionary(entry => entry.TypeId);
        int[] charges = [37821, 37822, 37823, 37824, 37843, 37844, 37846, 37847, 37848, 37849, 37850, 47300, 47301, 47336, 63195];
        Assert.All(
            charges,
            typeId =>
            {
                var entry = entries[typeId];
                Assert.Equal(InventoryCategory.Charge, entry.Category);
                Assert.True(entry.Admitted, $"{entry.Name}: {string.Join(", ", entry.Issues.Select(issue => issue.Reason))}");
                Assert.Equal(ContentSupportState.Complete, entry.State);
                Assert.Contains(entry.Checks, check => check.Operation == ContentOperation.ChargeLoading && check.Implemented);
                Assert.Contains(entry.Checks, check => check.Operation == ContentOperation.Operation && check.Implemented);
            }
        );
    }

    [Theory]
    [InlineData(4274, 2, 43551)]
    [InlineData(4276, 2, 43551)]
    [InlineData(4278, 2, 43551)]
    [InlineData(22553, 1, 42528)]
    [InlineData(22555, 1, 42528)]
    [InlineData(22557, 1, 42528)]
    public void RetiredMiningForemanLinkCoverageRequiresTheWorkingSameTierReplacement(int type, int tier, int replacement)
    {
        const int retiredGroup = 316;
        using CatalogFixture fixture = new();
        fixture.Add(type, retiredGroup, InventoryCategory.Module, tech: tier);
        using (CatalogDbContext catalog = new(fixture.Path))
        {
            var unresolved = Assert.Single(ShipContentAudit.Read(catalog).Entries, entry => entry.TypeId == type);
            Assert.False(unresolved.Admitted);
            Assert.Equal(ContentSupportState.Planned, unresolved.State);
        }

        PassiveCatalogFixture.LoadCommandBursts(fixture.Path);
        using CatalogDbContext loaded = new(fixture.Path);
        var entries = ShipContentAudit.Read(loaded).Entries;
        var converted = Assert.Single(entries, entry => entry.TypeId == type);
        Assert.False(converted.Admitted);
        Assert.Equal(ContentSupportState.Complete, converted.State);
        var check = Assert.Single(converted.Checks);
        Assert.Equal(ContentOperation.Operation, check.Operation);
        Assert.Contains(replacement.ToString(), check.Evidence, StringComparison.Ordinal);
        Assert.True(Assert.Single(entries, entry => entry.TypeId == replacement).Admitted);
    }

    [Fact]
    public void DroneCoverageUsesProductionProfilesAndDoesNotDeferWorkingHullBays()
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadCombatDrones(fixture.Path);
        PassiveCatalogFixture.LoadDroneHulls(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var report = ShipContentAudit.Read(catalog);
        var drones = report.Entries.Where(entry => entry.Category == InventoryCategory.Drone).ToArray();
        Assert.Equal(76, drones.Count(entry => entry.Admitted));
        Assert.All(drones.Where(entry => entry.Admitted), entry => Assert.Equal(ContentSupportState.Complete, entry.State));
        var oldReport = HullSupportAudit.Read(catalog);
        foreach (int hull in BuildContentPolicy.Current.DroneHullTypes)
        {
            var entry = Assert.Single(report.Entries, entry => entry.TypeId == hull);
            Assert.True(entry.Admitted, $"Hull {hull} {entry.Name} was not admitted.");
            Assert.Contains(entry.Checks, check => check.Role == HullCapability.CombatDrones && check.Implemented);
            Assert.DoesNotContain(HullCapability.CombatDrones, Assert.Single(oldReport.Hulls, entry => entry.TypeId == hull).Deferred);
        }
    }

    [Fact]
    public void CapitalHullCoverageRecognizesSpecialistBonusesAndSharedServices()
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadCapitalTravel(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var entries = ShipContentAudit.Read(catalog).Entries.ToDictionary(entry => entry.TypeId);

        AssertRole(22430, HullCapability.CynosuralFields); // Sin
        AssertRole(44996, HullCapability.SecurityStatus); // Marshal
        AssertRole(52907, HullCapability.Smartbombs); // Zirnitra
        AssertRole(37604, HullCapability.CombatDrones); // Apostle
        AssertRole(28352, HullCapability.IndustrialCores); // Rorqual
        AssertRole(ShipCompressionRules.Orca, HullCapability.IndustrialCores);
        AssertRole(ShipCompressionRules.Orca, HullCapability.FleetAccess);
        AssertRole(ShipCompressionRules.Orca, HullCapability.FleetRefitting);
        AssertRole(ShipCompressionRules.Porpoise, HullCapability.FleetAccess);
        foreach (int hull in new[] { 23757, 23915, 23911, 24483, 92822, 92823, 92824, 92825 })
        {
            AssertRole(hull, HullCapability.Fighters);
            AssertRole(hull, HullCapability.Entosis);
            AssertRole(hull, HullCapability.FleetAccess);
            AssertRole(hull, HullCapability.FleetRefitting);
        }

        void AssertRole(int hull, HullCapability role) =>
            Assert.True(Assert.Single(entries[hull].Checks, check => check.Role == role).Implemented, $"Hull {hull} role {role}");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MiningBargeRoleChecksRequireSupportedCrystalsAndEligibleMiners(bool hasCrystals)
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadUtilityHulls(fixture.Path);
        PassiveCatalogFixture.LoadTechTwoHulls(fixture.Path);
        PassiveCatalogFixture.LoadMining(fixture.Path);
        if (!hasCrystals)
        {
            using CatalogDbContext writable = new(fixture.Path, writable: true);
            writable.Database.ExecuteSql(
                $"""
                DELETE FROM SourceRecord WHERE Dataset='client/types'
                AND Key IN ({MiningCrystalRules.SimpleTypeAOne.ToString()}, {MiningCrystalRules.MercoxitTypeAOne.ToString()})
                """
            );
        }

        using CatalogDbContext catalog = new(fixture.Path);
        var barges = ShipContentAudit
            .Read(catalog)
            .Entries.Where(entry => entry.GroupId is (int)HullClass.MiningBarge or (int)HullClass.Exhumer)
            .ToArray();
        Assert.Equal(6, barges.Length);
        Assert.All(
            barges,
            barge =>
            {
                Assert.True(barge.Admitted);
                Assert.Equal(hasCrystals, Assert.Single(barge.Checks, check => check.Role == HullCapability.MiningCrystals).Implemented);
                Assert.Equal(hasCrystals, Assert.Single(barge.Checks, check => check.Role == HullCapability.DeepCoreMining).Implemented);
            }
        );
    }

    [Fact]
    public void RigFittingIncludesTheImplementedScanningMiningAndFighterConsumers()
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadRigs(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var rigs = ShipContentAudit
            .Read(catalog)
            .Entries.Where(entry => entry.Category == InventoryCategory.Module && RigRules.Groups.Contains(entry.GroupId))
            .ToArray();
        Assert.Equal(642, rigs.Length);
        Assert.All(
            rigs,
            entry =>
            {
                Assert.True(entry.Admitted);
                Assert.Contains(entry.Checks, check => check.Operation == ContentOperation.Fitting && check.Implemented);
                Assert.Contains(entry.Checks, check => check.Operation == ContentOperation.Operation && check.Implemented);
                Assert.Equal(ContentSupportState.Complete, entry.State);
            }
        );
        AssertConsumer(26104, ShipContentMilestone.InformationAndSalvage); // Large Signal Focusing Kit I
        AssertConsumer(32817, ShipContentMilestone.Mining); // Medium Deep Core Mining Optimization I
        AssertConsumer(32819, ShipContentMilestone.Mining); // Medium Ice Harvester Accelerator I
        AssertConsumer(33281, ShipContentMilestone.Fighters); // Capital Drone Durability Enhancer I

        void AssertConsumer(int type, ShipContentMilestone consumer) =>
            Assert.Contains(
                Assert.Single(rigs, entry => entry.TypeId == type).Checks,
                check => check.Operation == ContentOperation.ConsumerCoverage && check.Milestone == consumer && check.Implemented
            );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CapitalTractorCoverageRequiresItsAdmittedHull(bool hasHull)
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadInformation(fixture.Path, new HashSet<int> { 4252, 24644, 81949 });
        if (hasHull)
        {
            PassiveCatalogFixture.LoadCapitalTravel(fixture.Path);
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var tractors = ShipContentAudit.Read(catalog).Entries.Where(entry => entry.TypeId is 4252 or 24644 or 81949).ToArray();
        Assert.Equal(3, tractors.Length);
        Assert.All(
            tractors,
            tractor =>
            {
                Assert.True(tractor.Admitted);
                Assert.Equal(
                    hasHull,
                    Assert.Single(tractor.Checks, check => check.Operation == ContentOperation.ConsumerCoverage).Implemented
                );
                Assert.Equal(hasHull ? ContentSupportState.Complete : ContentSupportState.Partial, tractor.State);
            }
        );
    }

    [Fact]
    public void EntosisCoverageValidatesThePublishedPaidProfiles()
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadSovereignty(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var modules = ShipContentAudit.Read(catalog).Entries.Where(entry => entry.GroupId == EntosisRules.ModuleGroup).ToArray();
        Assert.Equal(6, modules.Length);
        Assert.All(modules, module => Assert.Equal(ContentSupportState.Complete, module.State));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NanitePasteCoverageChecksTheActualPaidRepairMaterial(bool priced)
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadAncillaryRepairs(fixture.Path);
        PassiveCatalogFixture.LoadOverload(fixture.Path);
        if (!priced)
        {
            using CatalogDbContext write = new(fixture.Path, writable: true);
            write.Database.ExecuteSql(
                $"""
                UPDATE SourceRecord SET Data=json_remove(Data,'$.basePrice')
                WHERE Dataset='client/types' AND Key={NaniteRepairRules.PasteType.ToString()}
                """
            );
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var paste = Assert.Single(ShipContentAudit.Read(catalog).Entries, entry => entry.TypeId == NaniteRepairRules.PasteType);
        Assert.True(paste.Admitted);
        Assert.Equal(priced, Assert.Single(paste.Checks, check => check.Operation == ContentOperation.ConsumerCoverage).Implemented);
        Assert.Equal(priced ? ContentSupportState.Complete : ContentSupportState.Partial, paste.State);
    }

    [Fact]
    public void MissileLaunchEvidenceRecognizesNativeOverheatingAndExcludesTheCivilianLauncher()
    {
        const int LightLauncher = 499;
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadMissileTiers(fixture.Path, new HashSet<int> { LightLauncher, MissileDefinitions.CivilianLauncher });
        PassiveCatalogFixture.LoadOverload(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var entries = ShipContentAudit.Read(catalog).Entries;
        var launcher = Assert.Single(entries, e => e.TypeId == LightLauncher);
        Assert.True(launcher.Admitted);
        Assert.Equal(ContentSupportState.Complete, launcher.State);
        var heat = Assert.Single(launcher.Checks, check => check.Operation == ContentOperation.Overheating);
        Assert.True(heat.Implemented);
        Assert.Contains("banked missile launches", heat.Evidence, StringComparison.Ordinal);
        var civilian = Assert.Single(entries, e => e.TypeId == MissileDefinitions.CivilianLauncher);
        Assert.DoesNotContain(civilian.Checks, check => check.Operation == ContentOperation.Overheating);
    }

    [Fact]
    public void ElectronicWarfareProfilesUseTheirVerifiedOverloadProfiles()
    {
        using CatalogFixture fixture = new();
        PassiveCatalogFixture.LoadPlayerEwar(fixture.Path);
        using CatalogDbContext catalog = new(fixture.Path);
        var report = ShipContentAudit.Read(catalog);
        var modules = report.Entries.Where(entry => entry.Category == InventoryCategory.Module && entry.Admitted).ToArray();
        Assert.NotEmpty(modules);
        var heatable = modules.Where(entry => entry.Checks.Any(check => check.Operation == ContentOperation.Overheating)).ToArray();
        Assert.NotEmpty(heatable);
        Assert.All(
            heatable,
            entry =>
                Assert.Equal(
                    OverloadCatalog.Definition(catalog, entry.TypeId) is not null,
                    Assert.Single(entry.Checks, check => check.Operation == ContentOperation.Overheating).Implemented
                )
        );
        Assert.Contains(
            report.Entries,
            entry =>
                entry.Category == InventoryCategory.Charge
                && entry.Admitted
                && entry.Checks.Any(check => check.Operation == ContentOperation.ChargeLoading && check.Implemented)
        );
    }

    [Fact]
    public void InvalidHullRolesAndMissingEffectDefinitionsRejectAdmissionAndRemainBlocked()
    {
        using CatalogFixture fixture = new();
        const int hull = 900021;
        const int module = 900022;
        const int unknownEffect = 900023;
        fixture.Add(hull, (int)HullClass.Frigate, InventoryCategory.Ship);
        fixture.Add(module, (int)PassiveModuleGroup.ShieldExtender, InventoryCategory.Module);
        using (CatalogDbContext writable = new(fixture.Path, writable: true))
        {
            string dogma = JsonSerializer.Serialize(new { dogmaEffects = new[] { new { effectID = unknownEffect, isDefault = 0 } } });
            writable.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/typedogma',{hull.ToString()},{dogma})"
            );
            string effect = JsonSerializer.Serialize(
                new
                {
                    effectID = unknownEffect,
                    effectCategory = 0,
                    modifierInfo = new[] { new { func = "UnownedModifier", domain = "shipID" } },
                }
            );
            writable.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/dogmaeffects',{unknownEffect.ToString()},{effect})"
            );
            dogma = JsonSerializer.Serialize(new { dogmaEffects = new[] { new { effectID = unknownEffect + 1, isDefault = 0 } } });
            writable.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/typedogma',{module.ToString()},{dogma})"
            );
        }
        using CatalogDbContext catalog = new(fixture.Path);
        var report = ShipContentAudit.Read(catalog);
        var hullEntry = Assert.Single(report.Entries, entry => entry.TypeId == hull);
        Assert.False(hullEntry.Admitted);
        Assert.Equal(ContentSupportState.EvidenceBlocked, hullEntry.State);
        Assert.Contains(hullEntry.Issues, issue => issue.Reason.Contains("Unclassified hull modifier", StringComparison.Ordinal));
        var moduleEntry = Assert.Single(report.Entries, entry => entry.TypeId == module);
        Assert.False(moduleEntry.Admitted);
        Assert.Equal(ContentSupportState.EvidenceBlocked, moduleEntry.State);
        Assert.Contains(moduleEntry.Issues, issue => issue.Reason.Contains("no catalog definition", StringComparison.Ordinal));
    }

    [Fact]
    public void ExportRejectsTheInputCatalogWithoutChangingItsBytes()
    {
        using CatalogFixture fixture = new();
        byte[] before = File.ReadAllBytes(fixture.Path);
        Assert.Throws<InvalidDataException>(() => ShipContentAudit.Export(fixture.Path, fixture.Path));
        Assert.Equal(before, File.ReadAllBytes(fixture.Path));
        string output = System.IO.Path.Combine(fixture.Directory, "coverage.json");
        ShipContentAudit.Export(fixture.Path, output);
        Assert.Equal(before, File.ReadAllBytes(fixture.Path));
        using var json = JsonDocument.Parse(File.ReadAllText(output));
        Assert.Equal(BuildContentPolicy.PinnedBuild, json.RootElement.GetProperty("build").GetInt32());
        Assert.NotEmpty(json.RootElement.GetProperty("entries").EnumerateArray());
    }

    private sealed class CatalogFixture : IDisposable
    {
        internal string Directory { get; } = TestDirectory.Create("ship-content-coverage-").FullName;
        internal string Path { get; }

        internal CatalogFixture()
        {
            Path = System.IO.Path.Combine(Directory, "catalog.sqlite");
            TestCatalog.Create(Path);
        }

        internal void Add(int type, int group, InventoryCategory category, bool published = true, int tech = 1, int? meta = null)
        {
            using CatalogDbContext catalog = new(Path, writable: true);
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES ({(int)category},{category.ToString()})");
            catalog.Database.ExecuteSql(
                $"INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES ({group},{group.ToString()},{(int)category})"
            );
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO ItemType(Id,Name,GroupId) VALUES ({type},{type.ToString()},{group})");
            string data = JsonSerializer.Serialize(
                new
                {
                    published = published ? 1 : 0,
                    techLevel = tech,
                    metaGroupID = meta,
                }
            );
            catalog.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/types',{type.ToString()},{data})"
            );
        }

        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
    }
}
