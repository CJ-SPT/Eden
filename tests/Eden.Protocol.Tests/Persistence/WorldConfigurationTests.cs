using System.Text.Json;
using System.Text.Json.Nodes;
using Eden.Data.World.Configuration;
using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Data.World.Mining;
using Eden.Data.World.Skills;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Content;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Server.Configuration;
using Eden.World.Catalog;
using Eden.World.Configuration;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class WorldConfigurationTests
{
    private const int BeltSystem = 30000142;

    [Fact]
    public void OlderSavedSettingsLoadWhileImportsStillRejectUnknownSettings()
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        var configuration = new WorldConfigurationStore(database, TimeProvider.System);
        var active = configuration.Read();
        var draft = active.Active.Draft;
        configuration.Save(
            active.Generation,
            draft with
            {
                Settings = draft.Settings with { Capsuleers = draft.Settings.Capsuleers with { ActivePilotCap = 12 } },
            },
            "admin"
        );

        using (WorldDbContext checkpoint = new(database.Path))
        {
            var revisions = checkpoint.Set<SavedConfigurationRevision>();
            var original = revisions.OrderBy(revision => revision.Id).ToArray();
            long activeId = original[^1].Id + 1;
            long pendingId = activeId + 1;
            foreach (
                var (revision, id, parent) in new[] { (original[0], activeId, (long?)null), (original[1], pendingId, (long?)activeId) }
            )
            {
                var document = JsonNode.Parse(revision.Document)!;
                document["settings"]!["retiredSetting"] = true;
                document["settings"]!["capsuleers"]!["retiredPopulationSetting"] = 5;
                revisions.Add(
                    new()
                    {
                        Id = id,
                        ParentId = parent,
                        Author = revision.Author,
                        CreatedAt = revision.CreatedAt,
                        Document = document.ToJsonString(),
                    }
                );
            }
            var saved = checkpoint.Set<SavedConfigurationState>().Single();
            saved.ActiveRevisionId = activeId;
            saved.PendingRevisionId = pendingId;
            checkpoint.SaveChanges();
        }

        var state = configuration.Read();
        Assert.Equal(draft.Settings.Capsuleers.ActivePilotCap, state.Active.Draft.Settings.Capsuleers.ActivePilotCap);
        Assert.Equal(12, state.Pending!.Draft.Settings.Capsuleers.ActivePilotCap);
        Assert.DoesNotContain("retiredSetting", configuration.Export(state.Active.Id));
        using (WorldDbContext checkpoint = new(database.Path))
        {
            string original = checkpoint.Set<SavedConfigurationRevision>().Find(state.Active.Id)!.Document;
            Assert.Throws<JsonException>(() => configuration.Import(state.Generation, original, "admin"));
        }

        WorldInitialization.Initialize(database);
        Assert.Equal(12, database.Settings.Capsuleers.ActivePilotCap);
        Assert.Equal(state.Pending.Id, configuration.Read().Active.Id);
        Assert.NotEmpty(WorldInitialization.Open(database).ListPilots(1000001));
    }

    [Theory]
    [InlineData(true, 14, 2, 3, 30002547, 60015162, 588)]
    [InlineData(true, 11, 4, 5, 30003489, 60015154, 596)]
    [InlineData(true, 18, 1, 1, 30001392, 60015159, 601)]
    [InlineData(true, 22, 8, 7, 30005305, 60015161, 606)]
    [InlineData(false, 18, 1, 1, 30001392, 60015159, 601)]
    public async Task StartingEquipmentPolicyAppliesOnlyToNewPilotsInResidentWorld(
        bool enabled,
        int school,
        int race,
        int bloodline,
        int system,
        int station,
        int hull
    )
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        TestCatalog.AddSchool(database.CatalogPath, school, race, bloodline, system, station, hull);
        var config = new WorldConfigurationStore(database, TimeProvider.System);
        var state = config.Read();
        config.Save(
            state.Generation,
            state.Active.Draft with
            {
                Settings = state.Active.Draft.Settings with
                {
                    Progression = state.Active.Draft.Settings.Progression with { GrantStartingEquipment = enabled },
                },
            },
            "admin"
        );
        WorldInitialization.Initialize(database);
        const long account = 1000001;
        const long existingPilot = 90000001;
        long pilot;
        long ship;
        InventoryItem[] fit;
        var existingStation = fixture.Store.FindPilot(account, existingPilot)!.StationId;
        var existingEquipment = fixture.Services.GetRequiredService<IPilotInventory>().List(existingPilot, existingStation);
        Assert.NotEmpty(existingEquipment);
        using (var host = Eden.Server.ServerServices.Build(database, liveWorld: true))
        {
            var character = new NewCharacter("Equipment Pilot", race, bloodline, 1, 64, [1], [2], school);
            pilot = host.GetRequiredService<ICharacterCreation>().Create(account, character);
            var spawned = host.GetRequiredService<SqliteWorld>().FindPilot(account, pilot)!;
            Assert.Equal(hull, spawned.ShipTypeId);
            ship = spawned.ShipId;
            var inventory = host.GetRequiredService<IPilotInventory>();
            fit = inventory.List(pilot, ship).OrderBy(item => item.FlagId).ToArray();
            Assert.Empty(inventory.List(pilot, station));
            if (enabled)
            {
                var kit = BuildContentPolicy.Current.StartingEquipment;
                Assert.Equal(
                    new[] { (kit.MinerType, (int)InventoryFlag.HighSlot0), (kit.WeaponType, (int)InventoryFlag.HighSlot1) },
                    fit.Select(item => (item.TypeId, item.FlagId))
                );
                Assert.All(
                    fit,
                    item =>
                        Assert.Equal(
                            (pilot, ship, 1, true, true),
                            (item.OwnerId, item.LocationId, item.Quantity, item.Singleton, item.Online)
                        )
                );
            }
            else
            {
                Assert.Empty(fit);
            }
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }
        WorldInitialization.Initialize(database);
        using var reopened = Eden.Server.ServerServices.Build(database, liveWorld: true);
        var reopenedInventory = reopened.GetRequiredService<IPilotInventory>();
        Assert.Equal(fit, reopenedInventory.List(pilot, ship).OrderBy(item => item.FlagId));
        Assert.Empty(reopenedInventory.List(pilot, station));
        Assert.Equal(existingEquipment, reopenedInventory.List(existingPilot, existingStation));
    }

    [Fact]
    public void CustomPoliciesPreserveLegacyDefaultsAndRoundTripDisabledValuesAcrossRestart()
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var state = store.Read();
        var document = System.Text.Json.Nodes.JsonNode.Parse(store.Export(state.Active.Id))!;
        var settings = document["settings"]!;
        foreach (string field in new[] { "empireLpDatacores", "simulatedMarketHistory", "regionalHubSupply", "beginnerMarketSupply" })
        {
            settings["economy"]!.AsObject().Remove(field);
        }
        settings["progression"]!.AsObject().Remove("grantStartingEquipment");
        settings["capsuleers"]!.AsObject().Remove("exploration");
        settings["capsuleers"]!.AsObject().Remove("wreckSalvage");
        settings["capsuleers"]!.AsObject().Remove("runWithoutPlayers");
        settings["capsuleers"]!.AsObject().Remove("fundRefits");
        settings["capsuleers"]!["roamPercent"] = 30;
        settings["capsuleers"]!["generatedCombatPercent"] = 35;
        var imported = store.Import(state.Generation, document.ToJsonString(), "legacy");
        var legacy = imported.Pending!.Draft.Settings;
        Assert.True(legacy.Economy.EmpireLpDatacores);
        Assert.True(legacy.Economy.SimulatedMarketHistory);
        Assert.True(legacy.Economy.RegionalHubSupply);
        Assert.True(legacy.Economy.BeginnerMarketSupply);
        Assert.True(legacy.Progression.GrantStartingEquipment);
        Assert.True(legacy.Capsuleers.Exploration);
        Assert.True(legacy.Capsuleers.WreckSalvage);
        Assert.True(legacy.Capsuleers.RunWithoutPlayers);
        Assert.True(legacy.Capsuleers.FundRefits);
        Assert.Equal(30, legacy.Capsuleers.RoamPercent);
        Assert.Equal(35, legacy.Capsuleers.GeneratedCombatPercent);
        var disabled = legacy with
        {
            Economy = legacy.Economy with
            {
                EmpireLpDatacores = false,
                SimulatedMarketHistory = false,
                RegionalHubSupply = false,
                BeginnerMarketSupply = false,
            },
            Progression = legacy.Progression with { GrantStartingEquipment = false },
            Capsuleers = legacy.Capsuleers with
            {
                Enabled = false,
                Exploration = false,
                WreckSalvage = false,
                RunWithoutPlayers = false,
                FundRefits = false,
            },
        };
        var saved = store.Save(imported.Generation, imported.Pending.Draft with { Settings = disabled }, "admin");
        Assert.True(database.Settings.Economy.EmpireLpDatacores);
        Assert.True(database.Settings.Progression.GrantStartingEquipment);
        Assert.True(database.Settings.Capsuleers.Enabled);
        Assert.True(database.Settings.Capsuleers.Exploration);
        Assert.True(database.Settings.Capsuleers.WreckSalvage);
        var exported = store.Export(saved.Pending!.Id);
        var roundTrip = store.Import(saved.Generation, exported, "round trip");
        Assert.Equal(disabled, roundTrip.Pending!.Draft.Settings);
        WorldInitialization.Initialize(database);
        Assert.Equal(disabled, database.Settings);
        WorldInitialization.Initialize(database);
        Assert.Equal(disabled, new WorldConfigurationStore(new(fixture.Path), TimeProvider.System).Read().Active.Draft.Settings);
    }

    [Fact]
    public void AutopilotDistanceDefaultsForLegacyDocumentsAndActivatesOnlyAfterRestart()
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var original = store.Read();
        Assert.Equal(15000, database.Settings.Navigation.AutopilotGateLandingMeters);
        var legacy = JsonNodeWithoutNavigation(store.Export(original.Active.Id));
        var imported = store.Import(original.Generation, legacy, "legacy import");
        Assert.Equal(15000, imported.Pending!.Draft.Settings.Navigation.AutopilotGateLandingMeters);
        foreach (int invalid in new[] { -1, 100001 })
        {
            Assert.Throws<InvalidDataException>(() =>
                store.Save(
                    imported.Generation,
                    original.Active.Draft with
                    {
                        Settings = original.Active.Draft.Settings with { Navigation = new(invalid) },
                    },
                    "invalid"
                )
            );
        }
        var staged = store.Save(
            imported.Generation,
            original.Active.Draft with
            {
                Settings = original.Active.Draft.Settings with { Navigation = new(0) },
            },
            "admin"
        );
        Assert.Equal(15000, database.Settings.Navigation.AutopilotGateLandingMeters);
        WorldInitialization.Initialize(database);
        Assert.Equal(staged.Pending!.Id, store.Read().Active.Id);
        Assert.Equal(0, database.Settings.Navigation.AutopilotGateLandingMeters);
        Assert.Equal(
            0,
            new WorldConfigurationStore(new(fixture.Path), TimeProvider.System)
                .Read()
                .Active.Draft.Settings.Navigation.AutopilotGateLandingMeters
        );

        static string JsonNodeWithoutNavigation(string document)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(document)!;
            node["settings"]!.AsObject().Remove("navigation");
            return node.ToJsonString();
        }
    }

    [Fact]
    public void BotRoutineSettingsUseLegacyDefaultsAndActivateAnImportedRevisionAfterRestart()
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var original = store.Read();
        var defaults = original.Active.Draft.Settings.Capsuleers;
        var legacy = JsonNode.Parse(store.Export(original.Active.Id))!;
        var capsuleers = legacy["settings"]!["capsuleers"]!.AsObject();
        capsuleers.Remove("civilianTravel");
        capsuleers.Remove("miningRoutine");
        capsuleers.Remove("pve");
        capsuleers.Remove("patrol");
        capsuleers.Remove("combatRoutine");
        capsuleers.Remove("regionalRoutine");
        capsuleers.Remove("preparationRoutine");
        capsuleers.Remove("industryRoutine");
        capsuleers.Remove("careerRoutine");
        capsuleers.Remove("organizationRoutine");
        var imported = store.Import(original.Generation, legacy.ToJsonString(), "legacy bot settings");
        Assert.Equal(defaults, imported.Pending!.Draft.Settings.Capsuleers);

        var tuned = defaults with
        {
            CivilianTravel = defaults.CivilianTravel with { LocalLayoverSeconds = 45, QuietLongDistanceWeight = 1 },
            MiningRoutine = defaults.MiningRoutine with { CrewSize = 2, MineIce = false },
            Pve = defaults.Pve with { ExplorationSites = CapsuleerExplorationSites.RelicOnly, AnomalyDepartureInterval = 2 },
            Patrol = defaults.Patrol with { ExpeditionRoamingPercent = 65, CampClosedSeconds = 0 },
            CombatRoutine = defaults.CombatRoutine with { GangFormationPercent = 15, SpareMagazines = 2 },
            RegionalRoutine = defaults.RegionalRoutine with { Raids = false, DefenseMaximumJumps = 1 },
            PreparationRoutine = defaults.PreparationRoutine with
            {
                PrepareLowsec = false,
                Priority = CapsuleerPreparationPriority.HighsecFirst,
            },
            IndustryRoutine = defaults.IndustryRoutine with { MaximumProductionRuns = 3, ResearchAgents = false },
            CareerRoutine = defaults.CareerRoutine with { PersonalSpendingReserveIsk = 5000, ReplacementOrderDays = 3 },
            OrganizationRoutine = defaults.OrganizationRoutine with { RecruitmentJumps = 4, SovereigntyDefense = false },
        };
        var draft = original.Active.Draft with { Settings = original.Active.Draft.Settings with { Capsuleers = tuned } };
        var invalidPolicy = tuned with { Pve = tuned.Pve with { MaximumBelts = 0 } };
        Assert.Throws<InvalidDataException>(() =>
            store.Save(imported.Generation, draft with { Settings = draft.Settings with { Capsuleers = invalidPolicy } }, "invalid")
        );
        var saved = store.Save(imported.Generation, draft, "bot settings");
        var roundTrip = store.Import(saved.Generation, store.Export(saved.Pending!.Id), "reimport bot settings");
        Assert.Equal(tuned, roundTrip.Pending!.Draft.Settings.Capsuleers);
        Assert.Equal(defaults, database.Settings.Capsuleers);

        WorldInitialization.Initialize(database);
        Assert.Equal(roundTrip.Pending.Id, store.Read().Active.Id);
        Assert.Equal(tuned, database.Settings.Capsuleers);
    }

    [Fact]
    public void NewlyReconciledBeltDeadlinesUseTheActivatedPolicyAndSavedDeadlinesRemainUnchanged()
    {
        const int missingBelt = 40009232;
        const int savedBelt = 40009233;
        const int veldsparType = 1230;
        using TestWorld fixture = new();
        TestClock clock = new();
        WorldDatabase database = new(fixture.Path);
        AddBeltAnchors(database.CatalogPath, missingBelt, savedBelt);
        WorldConfigurationStore store = new(database, clock);
        var state = store.Read();
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        long savedDeadline = now + TimeSpan.FromDays(7).Ticks;
        using (WorldDbContext world = new(fixture.Path))
        {
            world.Add(
                new WorldAsteroid
                {
                    Id = AsteroidDefinitions.FirstAsteroidId + (long)missingBelt * AsteroidDefinitions.IdsPerBelt,
                    BeltId = missingBelt,
                    SystemId = BeltSystem,
                    TypeId = veldsparType,
                }
            );
            world.Add(
                new SavedBeltRenewal
                {
                    BeltId = savedBelt,
                    SystemId = BeltSystem,
                    NextRenewal = savedDeadline,
                }
            );
            world.SaveChanges();
        }
        store.Save(
            state.Generation,
            state.Active.Draft with
            {
                Settings = state.Active.Draft.Settings with { Resources = new(false, 7) },
            },
            "admin"
        );
        WorldInitialization.Initialize(database, clock);
        using WorldDbContext saved = new(fixture.Path);
        Assert.Equal(ResourceRenewalRules.Next(now, 7), saved.Set<SavedBeltRenewal>().Find(missingBelt)!.NextRenewal);
        Assert.Equal(savedDeadline, saved.Set<SavedBeltRenewal>().Find(savedBelt)!.NextRenewal);
    }

    [Fact]
    public void RestartPoliciesAffectNewPilotGrantsAndSkillsWithoutChangingExistingPilots()
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var state = store.Read();
        store.Save(
            state.Generation,
            state.Active.Draft with
            {
                Settings = state.Active.Draft.Settings with
                {
                    Progression = new(false),
                    DevelopmentSupply = state.Active.Draft.Settings.DevelopmentSupply with { GrantCents = 12345 },
                },
            },
            "admin"
        );
        WorldInitialization.Initialize(database);
        var creation = fixture.Services.GetRequiredService<ICharacterCreation>();
        long pilot = creation.Create(1000001, new("Configured Pilot", 1, 1, 1, 64, [1], [2], 18));
        using WorldDbContext world = new(database.Path);
        Assert.Empty(world.Set<PilotSkill>().Where(skill => skill.PilotId == pilot));
        Assert.Equal(12345, world.Set<PilotWallet>().Find(pilot)!.Cents);
        Assert.Equal(12345, world.Set<TestingWalletGrant>().Find(pilot)!.AmountCents);
        Assert.NotEmpty(world.Set<PilotSkill>().Where(skill => skill.PilotId != pilot));
    }

    [Fact]
    public void LocalCommandsExportImportAndRestoreWithoutActivatingPendingEdits()
    {
        using TestWorld fixture = new();
        WorldConfigurationStore store = new(new(fixture.Path), TimeProvider.System);
        string output = Path.Combine(Path.GetDirectoryName(fixture.Path)!, "configuration.json");
        Assert.True(ConfigurationCommands.TryRun(["--configuration-export", "1", "--output", output], fixture.Path));
        Assert.True(File.Exists(output));
        Assert.True(ConfigurationCommands.TryRun(["--configuration-import", output], fixture.Path));
        Assert.Equal(2, store.Read().Pending!.Id);
        Assert.Equal(1, store.Read().Active.Id);
        Assert.True(ConfigurationCommands.TryRun(["--configuration-restore", "1"], fixture.Path));
        Assert.Equal(3, store.Read().Pending!.Id);
        Assert.Equal(1, store.Read().Active.Id);
        Assert.Throws<InvalidDataException>(() => ConfigurationCommands.TryRun(["--configuration-import"], fixture.Path));
    }

    [Fact]
    public void StagingPreservesActiveValuesAndRestartIsolatesWorldsSharingOneCatalog()
    {
        const int belt = 40009232;
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        AddBeltAnchors(database.CatalogPath, belt);
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var original = store.Read();
        long balance;
        long deadline = DateTime.UtcNow.AddDays(7).ToFileTimeUtc();
        using (WorldDbContext world = new(database.Path))
        {
            balance = world.Set<PilotWallet>().Select(wallet => wallet.Cents).FirstOrDefault();
            world.Add(
                new SavedBeltRenewal
                {
                    BeltId = belt,
                    SystemId = BeltSystem,
                    NextRenewal = deadline,
                }
            );
            world.SaveChanges();
        }
        WorldDatabase other = new(Path.Combine(Path.GetDirectoryName(database.Path)!, "other.sqlite"));
        WorldInitialization.Initialize(other);
        Assert.Same(database.Catalog, other.Catalog);
        var draft = original.Active.Draft with
        {
            Settings = original.Active.Draft.Settings with { Resources = new(false, 3) },
            AdjustedPrices = [new(601, 123.456789m)],
            ManufacturingIndices = [new(30000142, 0.123456m)],
        };
        var staged = store.Save(original.Generation, draft, "Local administrator");
        Assert.Equal(original.Active, staged.Active);
        Assert.Equal(draft.Settings, staged.Pending!.Draft.Settings);
        Assert.Equal(draft.AdjustedPrices.ToArray(), staged.Pending.Draft.AdjustedPrices.ToArray());
        Assert.True(database.Settings.Resources.RenewBelts);
        WorldInitialization.Initialize(database);
        var active = store.Read();
        Assert.Null(active.Pending);
        Assert.Equal(staged.Pending.Id, active.Active.Id);
        Assert.False(database.Settings.Resources.RenewBelts);
        Assert.True(other.Settings.Resources.RenewBelts);
        Assert.Same(database.Catalog, other.Catalog);
        using WorldDbContext saved = new(database.Path);
        Assert.Equal(123.456789m, saved.Set<SavedAdjustedPrice>().Find(601)!.PriceIsk);
        Assert.Equal(0.123456m, saved.Set<SavedManufacturingIndex>().Find(30000142)!.Index);
        Assert.Equal(deadline, saved.Set<SavedBeltRenewal>().Find(belt)!.NextRenewal);
        Assert.Equal(balance, saved.Set<PilotWallet>().Select(wallet => wallet.Cents).FirstOrDefault());
        using WorldDbContext untouched = new(other.Path);
        Assert.Empty(untouched.Set<SavedAdjustedPrice>());
    }

    [Fact]
    public void ValidationStaleWritesAndImmutableHistoryProtectTheSavedWorld()
    {
        using TestWorld fixture = new();
        WorldConfigurationStore store = new(new(fixture.Path), TimeProvider.System);
        var original = store.Read();
        var draft = original.Active.Draft;
        Assert.Throws<InvalidDataException>(() =>
            store.Save(original.Generation, draft with { AdjustedPrices = [new(int.MaxValue, 1)] }, "admin")
        );
        Assert.Throws<InvalidDataException>(() =>
            store.Validate(draft with { Settings = draft.Settings with { Resources = new(true, 24) } })
        );
        Assert.Throws<InvalidDataException>(() => store.Validate(draft with { CatalogFingerprint = "wrong" }));
        Assert.Throws<InvalidDataException>(() => store.Validate(draft with { ManufacturingIndices = [new(30000142, 2)] }));
        Assert.Throws<InvalidDataException>(() => store.Validate(draft with { AdjustedPrices = [new(601, 1), new(601, 2)] }));
        Assert.Throws<JsonException>(() =>
            store.Import(
                original.Generation,
                store.Export(original.Active.Id).Replace("\"formatVersion\": 1", "\"formatVersion\": 1, \"volume\": 7"),
                "admin"
            )
        );
        Assert.Single(store.History());
        var staged = store.Save(original.Generation, draft, "admin");
        Assert.Throws<InvalidOperationException>(() => store.Save(original.Generation, draft, "stale"));
        Assert.Equal(staged.Generation, store.Read().Generation);
        using WorldDbContext world = new(fixture.Path);
        Assert.Throws<SqliteException>(() =>
            world.Database.ExecuteSqlRaw("UPDATE WorldConfigurationRevision SET Author='changed' WHERE Id=1")
        );
        Assert.Equal("Saved-world migration", store.Get(1).Author);
    }

    [Fact]
    public void RestoreAndImportCreateNewPendingRevisionsWithoutRewritingHistory()
    {
        using TestWorld fixture = new();
        WorldConfigurationStore store = new(new(fixture.Path), TimeProvider.System);
        var initial = store.Read();
        string exported = store.Export(initial.Active.Id);
        var staged = store.Save(
            initial.Generation,
            initial.Active.Draft with
            {
                Settings = initial.Active.Draft.Settings with { Progression = new(false) },
            },
            "first"
        );
        var restored = store.Restore(staged.Generation, initial.Active.Id, "restore");
        Assert.Equal(staged.Pending!.Id, restored.Pending!.ParentId);
        Assert.Equal(initial.Active.Id, restored.Active.Id);
        Assert.True(restored.Pending.Draft.Settings.Progression.GrantStartingSkills);
        var imported = store.Import(restored.Generation, exported, "import");
        Assert.Equal(4, imported.Pending!.Id);
        Assert.Equal(exported, store.Export(initial.Active.Id));
        Assert.Equal(4, store.History().Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidPendingRevisionRetainsThePreviousActiveConfigurationAndReportsFailure(bool malformed)
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var initial = store.Read();
        string invalid = malformed ? "{" : store.Export(1).Replace("\"renewalHourUtc\": 11", "\"renewalHourUtc\": 99");
        using (WorldDbContext world = new(fixture.Path))
        {
            world.Add(
                new SavedConfigurationRevision
                {
                    Id = 2,
                    Author = "invalid fixture",
                    Document = invalid,
                }
            );
            world.SaveChanges();
            world.Database.ExecuteSqlRaw("UPDATE WorldConfigurationState SET PendingRevisionId=2");
        }
        WorldInitialization.Initialize(database);
        var rejected = store.Read();
        Assert.Equal(initial.Active.Id, rejected.Active.Id);
        Assert.Null(rejected.Pending);
        Assert.Contains("Revision 2 rejected", rejected.ActivationFailure);
        Assert.Equal(initial.Active.Draft.Settings, database.Settings);
        Assert.Equal(2, store.History().Count);
        Assert.Equal(3, store.Restore(rejected.Generation, 1, "restore").Pending!.Id);
    }

    [Fact]
    public void Version98UpgradeCapturesExistingPoliciesAndRepeatedStartupNeverResetsThem()
    {
        using TestWorld fixture = new();
        using (WorldDbContext world = new(fixture.Path))
        {
            world.Database.ExecuteSqlRaw(
                """
                DROP TABLE WorldConfigurationState;
                DROP TABLE WorldConfigurationRevision;
                UPDATE WorldEconomicPolicy SET RenewalHourUtc=3, RenewBelts=0, DefaultManufacturingIndex='0.17';
                UPDATE WorldEconomy SET InstitutionalStock=77, TestingGrants=0;
                PRAGMA user_version=98;
                """
            );
        }
        WorldDatabase database = new(fixture.Path);
        WorldInitialization.Initialize(database);
        WorldInitialization.Initialize(database);
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var state = store.Read();
        Assert.Single(store.History());
        Assert.Equal(1, state.Generation);
        Assert.Equal(3, state.Active.Draft.Settings.Resources.RenewalHourUtc);
        Assert.False(state.Active.Draft.Settings.Resources.RenewBelts);
        Assert.Equal(0.17m, state.Active.Draft.Settings.Economy.DefaultManufacturingIndex);
        Assert.Equal(77, state.Active.Draft.Settings.DevelopmentSupply.InstitutionalStock);
        Assert.False(state.Active.Draft.Settings.DevelopmentSupply.TestingGrants);
    }

    [Fact]
    public void FailedStateWriteRollsBackTheNewRevisionAndAllowsAnUnchangedRetry()
    {
        using TestWorld fixture = new();
        WorldConfigurationStore store = new(new(fixture.Path), TimeProvider.System);
        var state = store.Read();
        using (WorldDbContext world = new(fixture.Path))
        {
            world.Database.ExecuteSqlRaw(
                """
                CREATE TRIGGER RejectConfiguration BEFORE UPDATE ON WorldConfigurationState
                BEGIN SELECT RAISE(ABORT,'interrupted configuration save'); END;
                """
            );
        }
        Assert.Throws<DbUpdateException>(() => store.Save(state.Generation, state.Active.Draft, "admin"));
        Assert.Single(store.History());
        Assert.Null(store.Read().Pending);
        using (WorldDbContext world = new(fixture.Path))
        {
            world.Database.ExecuteSqlRaw("DROP TRIGGER RejectConfiguration");
        }
        Assert.Equal(2, store.Save(state.Generation, state.Active.Draft, "retry").Pending!.Id);
    }

    [Fact]
    public async Task DurablePendingSavesSurviveCheckpointFailureAndRetryWithoutEarlyActivation()
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        bool fail = true;
        using LiveWorld live = new(
            database,
            TimeProvider.System,
            persist: (snapshot, path) =>
            {
                if (fail)
                {
                    throw new IOException("interrupted checkpoint");
                }
                LiveWorld.PersistSnapshot(snapshot, path);
            }
        );
        WorldConfigurationStore store = new(database, TimeProvider.System);
        var state = store.Read();
        Assert.Throws<IOException>(() => store.Save(state.Generation, state.Active.Draft, "admin"));
        Assert.Equal(2, store.Read().Pending!.Id);
        Assert.Equal(1, store.Read().Active.Id);
        fail = false;
        await live.FlushAsync();
        using var disk = WorldConnections.FileConnection(database.Path);
        disk.Open();
        using var command = disk.CreateCommand();
        command.CommandText = "SELECT PendingRevisionId FROM WorldConfigurationState";
        Assert.Equal(2L, command.ExecuteScalar());
        Assert.Throws<InvalidOperationException>(() => WorldConfigurationStore.Activate(database));
    }

    private static void AddBeltAnchors(string catalogPath, params int[] belts)
    {
        const int beltType = 15;
        using CatalogDbContext catalog = new(catalogPath, writable: true);
        foreach (int belt in belts)
        {
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z)
                VALUES ({belt},{BeltSystem},{beltType},{AsteroidDefinitions.BeltGroup},0,0,0)
                """
            );
        }
    }
}
