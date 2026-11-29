using System.Globalization;
using System.Text.Json.Nodes;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Protocol.Agents;
using Eden.Protocol.Docking;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.Inventory;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionGateAccessTests
{
    private const int ScarletMission = 15237;
    private const int ScarletAlternateMission = 15238;
    private const int GateKeyType = 2076;
    private const int FleetUnlockSeconds = 10;

    [Fact]
    public void ScarletBossCompletesMissionAndEarlierKeyCarriersStillDropOnlyOneKey()
    {
        using MissionFixture f = new(4, MissionRules.SecurityDivision);
        var mission = Scarlet(f);
        var rooms = f.Missions.Sites(mission.SystemId);
        foreach (var room in rooms)
        {
            f.Missions.Arrive(mission.SystemId, room.Position);
        }
        using (WorldDbContext world = new(f.Db.Path))
        {
            long boss = world.Set<SavedMissionMember>().Single(m => m.MissionId == mission.Id && m.CompletesMission).NpcId;
            f.Kill(boss);
        }
        Assert.True(f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!.ObjectiveComplete);
        using (WorldDbContext world = new(f.Db.Path))
        {
            var carriers = world
                .Set<SavedMissionMember>()
                .Where(m => m.MissionId == mission.Id && m.LootTypeId == GateKeyType)
                .Select(m => m.NpcId)
                .ToArray();
            foreach (long npc in carriers)
            {
                f.Kill(npc);
            }
        }
        Assert.Equal(1, Quantity(f, location: null));
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath))
        {
            var profile = MissionCatalog.Find(catalog, ScarletMission);
            Assert.True(profile.AttacksFaction(500010));
            Assert.True(profile.AttacksFaction(500020));
            Assert.False(profile.AttacksFaction(500001));
        }
        f.Dock(MissionFixture.StationId);
        Assert.NotNull(f.Missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id).BalanceCents);
        Assert.Throws<InvalidDataException>(() =>
            f.Missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Complete, mission.Id)
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScarletDropsOneReusableKeyAndNativeGateRejectsMissingCargoWithoutStartingWarp(bool resident)
    {
        using MissionFixture f = new(4, MissionRules.SecurityDivision, live: resident);
        var mission = Scarlet(f);
        var lobby = f.Missions.Sites(mission.SystemId).Single(s => s.Position == mission.Position);
        var gate = Assert.Single(lobby.Gates);
        Assert.Equal(new MissionGateKey(GateKeyType, FleetUnlockSeconds: FleetUnlockSeconds), gate.Access.Key);
        Assert.False(lobby.Deadspace);
        Move(f, mission.SystemId, gate.Position);
        AssertMissingKey(f.Call("keeper", "ActivateAccelerationGate", [gate.Id]));
        Assert.DoesNotContain(f.Context.Flight.Updates, u => u.Command is DestinyCommand.WarpTo);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        long[] carriers;
        using (WorldDbContext world = new(f.Db.Path))
        {
            carriers = world
                .Set<SavedMissionMember>()
                .Where(m => m.MissionId == mission.Id && m.LootTypeId == GateKeyType)
                .OrderBy(m => m.NpcId)
                .Select(m => m.NpcId)
                .ToArray();
        }
        Assert.Equal(4, carriers.Length);
        foreach (long id in carriers[..^1])
        {
            f.Kill(id);
            Assert.Equal(0, Quantity(f, location: null));
        }
        f.Kill(carriers[^1], commit: false);
        Assert.Equal(0, Quantity(f, location: null));
        f.Kill(carriers[^1]);
        Assert.Equal(1, Quantity(f, location: null));
        using (WorldDbContext world = new(f.Db.Path))
        {
            var key = world.Set<OwnedItem>().Single(i => i.TypeId == GateKeyType);
            var wreck = world.Set<WorldWreck>().Find(key.LocationId)!;
            Assert.Equal(carriers[^1], wreck.NpcId);
            Move(f, mission.SystemId, new(wreck.X, wreck.Y, wreck.Z));
            var changes = f
                .Services.GetRequiredService<IWrecks>()
                .Take(MissionFixture.PilotId, f.Context.Pilot.ShipId, wreck.Id, [key.Id], null, f.Clock.Now);
            Assert.Single(changes);
        }
        Move(f, mission.SystemId, gate.Position);
        Assert.Null(MissionFixture.Reply(f.Call("keeper", "ActivateAccelerationGate", [gate.Id])));
        Assert.Null(MissionFixture.Reply(f.Call("keeper", "ActivateAccelerationGate", [gate.Id])));
        Assert.Single(f.Context.Flight.Updates.Select(u => u.Command).OfType<DestinyCommand.WarpTo>());
        Assert.Equal(1, Quantity(f, f.Context.Pilot.ShipId));
        f.Clock.Seconds += 120;
        f.Context.Flight.Checkpoint();
        if (resident)
        {
            await LiveWorld.Find(f.Db.Path)!.FlushAsync();
            f.StopResident();
        }
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        Assert.Equal(1, Quantity(f, f.Context.Pilot.ShipId));
        Move(f, mission.SystemId, gate.Position);
        Assert.Null(MissionFixture.Reply(f.Call("keeper", "ActivateAccelerationGate", [gate.Id])));
        Assert.Equal(1, Quantity(f, f.Context.Pilot.ShipId));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Empty(saved.Set<SavedMissionGateUnlock>());
    }

    [Theory]
    [InlineData(ScarletMission)]
    [InlineData(ScarletAlternateMission)]
    public void ScarletFleetUnlockLetsKeylessMembersWarpUntilTheExactDeadline(int missionId)
    {
        const long memberAccount = 1000002;
        using MissionFixture f = new(
            4,
            MissionRules.SecurityDivision,
            live: true,
            configure: catalog =>
            {
                string key = missionId.ToString(CultureInfo.InvariantCulture);
                catalog.Database.ExecuteSql($"DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key<>{key}");
            }
        );
        var mission = Scarlet(f, missionId);
        var lobby = Assert.Single(f.Missions.Sites(mission.SystemId), s => s.Position == mission.Position);
        var gate = Assert.Single(lobby.Gates);
        Assert.Equal(new MissionGateKey(GateKeyType, FleetUnlockSeconds: FleetUnlockSeconds), gate.Access.Key);

        Move(f, mission.SystemId, gate.Position with { X = gate.Position.X + 100_000 });
        var owner = f.Context.Pilot;
        var member = f.Db.Store.FindPilot(memberAccount)!;
        f.Db.Store.SetPosition(member.ShipId, gate.Position, mission.SystemId);
        member = f.Db.Store.FindPilot(memberAccount)!;
        var live = f.Services.GetRequiredService<LiveWorld>();
        using (var action = live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId])))
        {
            action.Add(
                new OwnedItem
                {
                    Id = action.NextItemId(),
                    OwnerId = owner.PilotId,
                    LocationId = owner.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                    TypeId = GateKeyType,
                    Quantity = 1,
                }
            );
            action.Commit();
        }
        var fleets = f.Services.GetRequiredService<ICooperativeFleets>();
        fleets.Update(Guid.NewGuid(), new(owner.PilotId, owner.CorpId, owner.ShipId, owner.ShipTypeId, owner.SystemId, owner.Position));
        fleets.Update(
            Guid.NewGuid(),
            new(member.PilotId, member.CorpId, member.ShipId, member.ShipTypeId, member.SystemId, member.Position)
        );
        var fleet = fleets.Create(owner.PilotId);
        var placement = fleet.Members[0].Placement with { Role = FleetRole.Member };
        fleets.Invite(owner.PilotId, fleet.Id, member.PilotId, placement);
        fleets.Accept(member.PilotId, fleet.Id);

        using var scope = f.Services.CreateScope();
        using var context = new PilotCallContext(
            memberAccount,
            member.Account,
            [member],
            p => new(f.Db.Store, p, f.Clock, new(), f.Db.Objects, missions: f.Missions),
            43,
            SignedSettings.Empty
        );
        context.Select(member);
        context.Flight.Snapshot();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        AssertKeyRequired();

        var tooFar = Assert.IsType<PilotCallResult.Failure>(f.Call("keeper", "ActivateAccelerationGate", [gate.Id]));
        Assert.Contains("2,500 meters", tooFar.Message);
        Move(f, mission.SystemId, gate.Position);
        Assert.Equal(gate.Id, f.Missions.Gate(owner.PilotId, gate.Id).Id);
        AssertKeyRequired();

        fleets.Leave(member.PilotId, fleet.Id);
        fleets.Invite(owner.PilotId, fleet.Id, member.PilotId, placement);
        long openedAt = f.Clock.Now;
        Assert.Null(MissionFixture.Reply(f.Call("keeper", "ActivateAccelerationGate", [gate.Id])));
        Assert.Single(f.Context.Flight.Updates.Select(u => u.Command).OfType<DestinyCommand.WarpTo>());
        AssertKeyRequired();

        fleets.Accept(member.PilotId, fleet.Id);
        fleets.Leave(member.PilotId, fleet.Id);
        AssertKeyRequired();
        fleets.Invite(owner.PilotId, fleet.Id, member.PilotId, placement);
        fleets.Accept(member.PilotId, fleet.Id);

        long deadline = openedAt + FleetUnlockSeconds * TimeSpan.TicksPerSecond;
        f.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline - 1);
        Assert.Null(MissionFixture.Reply(ActivateMember()));
        Assert.Single(context.Flight.Updates.Select(u => u.Command).OfType<DestinyCommand.WarpTo>());

        // Start a fresh flight so the retry cannot acknowledge the warp already in progress.
        context.ChangeShip(f.Db.Store.FindPilot(memberAccount)!);
        context.Flight.Snapshot();
        f.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline);
        AssertKeyRequired();

        live.Economy.Inspect(world =>
        {
            var key = Assert.Single(world.Set<OwnedItem>().Where(item => item.TypeId == GateKeyType));
            Assert.Equal(owner.PilotId, key.OwnerId);
            Assert.Equal(owner.ShipId, key.LocationId);
            Assert.Equal((int)InventoryFlag.Cargo, key.FlagId);
            Assert.Equal(1, key.Quantity);
            Assert.Empty(world.Set<SavedMissionGateUnlock>());
            return true;
        });

        PilotCallResult ActivateMember() => router.Call(context, "keeper", "ActivateAccelerationGate", new object?[] { gate.Id }, _ => { });

        void AssertKeyRequired()
        {
            AssertMissingKey(ActivateMember());
            Assert.DoesNotContain(context.Flight.Updates, update => update.Command is DestinyCommand.WarpTo);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConsumedKeyPaymentIsAtomicAcrossStacksPersistsUnlockAndResetsAtExactDowntime(bool resident)
    {
        using MissionFixture f = new(4, MissionRules.SecurityDivision, live: resident);
        var mission = Scarlet(f);
        var gate = f.Missions.Sites(mission.SystemId).SelectMany(s => s.Gates).Single(g => g.Access.Key is not null);
        gate = gate with { Access = gate.Access with { Key = new(GateKeyType, 3, Consume: true) } };
        long ship = f.Context.Pilot.ShipId;
        AddKey(f, ship, 2);
        AddKey(f, ship, 2);
        var rolledBack = Pay(f, mission, gate, commit: false);
        Assert.Equal(2, rolledBack.Items.Count);
        Assert.Equal(4, Quantity(f, ship));
        using (WorldDbContext world = new(f.Db.Path))
        {
            Assert.Empty(world.Set<SavedMissionGateUnlock>());
        }
        var paid = Pay(f, mission, gate);
        Assert.Equal(2, paid.Items.Count);
        Assert.Equal(1, Quantity(f, ship));
        foreach (var item in paid.Items)
        {
            InventoryChangesWire.NotifyItemChange(f.Context, item, beforeFlight: true);
        }
        Assert.Equal(2, f.Context.NotificationsBeforeFlight.OfType<ItemChanged>().Count());
        Assert.Empty(f.Context.Notifications);
        if (resident)
        {
            await LiveWorld.Find(f.Db.Path)!.FlushAsync();
            f.StopResident();
        }
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        Assert.Empty(Pay(f, mission, gate).Items);
        Assert.Equal(1, Quantity(f, ship));
        Assert.Throws<InvalidDataException>(() => Pay(f, mission, gate, pilotId: 90000002));
        Assert.Throws<InvalidDataException>(() => Pay(f, mission, gate with { DungeonObjectId = gate.DungeonObjectId + 1 }));
        f.Clock.UtcNow = MissionGateAccessRules.NextDowntime(f.Clock.UtcNow);
        Assert.Throws<InvalidDataException>(() => Pay(f, mission, gate));
        Assert.Equal(1, Quantity(f, ship));
        AddKey(f, ship, 2);
        Assert.Equal(2, Pay(f, mission, gate).Items.Count);
        Assert.Equal(0, Quantity(f, ship));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Single(saved.Set<SavedMissionGateUnlock>());
        Assert.True(saved.Set<SavedMissionGateUnlock>().Single().ResetAt > f.Clock.Now);
    }

    [Theory]
    [InlineData(1, true, "DunGateLocked_OneKey")]
    [InlineData(3, true, "DunGateLocked_ManyKeys")]
    [InlineData(3, false, "DunGateLocked_ManyKeys")]
    public void MissingGateKeysUseNativeErrorArgumentsWithoutPaying(int quantity, bool consume, string name)
    {
        using MissionFixture f = new(4, MissionRules.SecurityDivision, live: true);
        var mission = Scarlet(f);
        var gate = f.Missions.Sites(mission.SystemId).SelectMany(s => s.Gates).Single(g => g.Access.Key is not null);
        gate = gate with { Access = gate.Access with { Key = new(GateKeyType, quantity, consume) } };
        long ship = f.Context.Pilot.ShipId;
        if (quantity > 1)
        {
            AddKey(f, ship, quantity - 1);
        }

        var denial = Assert.IsType<MissionGateLockException>(
            Assert.Throws<InvalidDataException>(() => Pay(f, mission, gate)).InnerException
        );
        var request = IncomingMachoPacket.Read(PilotServicesTests.Request("keeper", "ActivateAccelerationGate", [gate.Id]));
        var packet = request.UserError(MissionGateHandler.Locked(denial));
        var error = BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 3);
        var bytes = BlueRead.Bytes(Assert.Single(BlueRead.Tuple(error[2], 1)));
        var values = new Dictionary<string, object?> { ["key"] = GateKeyType };
        if (quantity > 1)
        {
            values["quantity"] = quantity;
        }
        Assert.Equal(BlueMarshal.Encode(new BlueConstructor("exceptions.UserError", [name, values])), bytes);
        Assert.Equal(quantity - 1, Quantity(f, ship));
    }

    [Fact]
    public void KeyChecksIgnoreOtherOwnersStationsContainersAndSpecializedHolds()
    {
        using MissionFixture f = new(4, MissionRules.SecurityDivision);
        var mission = Scarlet(f);
        var gate = f.Missions.Sites(mission.SystemId).SelectMany(s => s.Gates).Single(g => g.Access.Key is not null);
        long ship = f.Context.Pilot.ShipId;
        AddKey(f, MissionFixture.StationId, 1);
        AddKey(f, ship, 1, flag: InventoryFlag.FleetHangar);
        AddKey(f, ship, 1, flag: InventoryFlag.GeneralMiningHold);
        AddKey(f, ship, 1, owner: 90000002);
        Assert.Throws<InvalidDataException>(() => Pay(f, mission, gate));
        Assert.Equal(4, Quantity(f, location: null));
        AddKey(f, ship, 1);
        Assert.Empty(Pay(f, mission, gate).Items);
        Assert.Empty(Pay(f, mission, gate).Items);
        Assert.Equal(5, Quantity(f, location: null));
    }

    [Fact]
    public void Version124UpgradeAddsEmptyKeyStateAndPreservesExistingMissionEnemiesAndQuote()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var mission = f.Accept(f.Request());
        f.Missions.Arrive(mission.SystemId, mission.Position);
        using (WorldDbContext world = new(f.Db.Path))
        {
            f.Kill(world.Set<SavedMissionMember>().First().NpcId);
            world.Database.ExecuteSqlRaw(
                """
                DROP TABLE WorldMissionGateUnlock;
                ALTER TABLE WorldMissionMember DROP COLUMN LootTypeId;
                ALTER TABLE WorldMissionMember DROP COLUMN LootQuantity;
                PRAGMA user_version=124;
                """
            );
        }
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        WorldInitialization.Initialize(new(f.Db.Path), f.Clock);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Empty(saved.Set<SavedMissionGateUnlock>());
        Assert.Equal(9, saved.Set<SavedMissionMember>().Count());
        Assert.All(
            saved.Set<SavedMissionMember>(),
            m =>
            {
                Assert.Equal(0, m.LootTypeId);
                Assert.Equal(0, m.LootQuantity);
            }
        );
        Assert.Equal(mission.Rewards.IskCents, saved.Set<SavedMission>().Find(mission.Id)!.IskCents);
        Assert.Equal(WorldMigration.CurrentVersion, saved.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CatalogGateListsAndRacesRejectProhibitedHullsAndOfflineFittedEquipment(bool offline)
    {
        const int prohibitedType = 520;
        const long catalogGate = 53016;
        using MissionFixture f = new(division: MissionRules.SecurityDivision, configure: Configure);
        var mission = Gated(f);
        var gate = Assert.Single(f.Missions.Sites(mission.SystemId).SelectMany(s => s.Gates));
        Move(f, mission.SystemId, gate.Position);
        Assert.Equal(gate, f.Missions.Gate(MissionFixture.PilotId, gate.Id));
        var monitor = new CombatAnomalyHandler(f.Services.GetRequiredService<ICombatAnomalies>(), f.Missions, f.Clock);
        monitor.Advance(f.Context);
        var gateSlim = Assert.Single(
            f.Context.Flight.Updates.Select(update => update.Command)
                .OfType<DestinyCommand.AddBalls>()
                .SelectMany(addition => addition.Addition.Slims)
                .OfType<StaticSlimItem>(),
            slim => slim.Body.Id == gate.Id
        );
        var slimFields = BlueRead.Fields(Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(gateSlim))).State);
        Assert.Equal(catalogGate, gate.DungeonObjectId);
        Assert.NotEqual(gate.Id, gate.DungeonObjectId);
        Assert.Equal(gate.Id, Assert.IsType<long>(slimFields["itemID"]));
        Assert.Equal(gate.DungeonObjectId, Assert.IsType<long>(slimFields["dunObjectID"]));

        int originalType = f.Context.Pilot.ShipTypeId;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Ships.Find(f.Context.Pilot.ShipId)!.TypeId = FleetDefinitions.CapsuleType;
            world.SaveChanges();
        }
        var shipError = Assert.IsType<PilotCallResult.NamedFailure>(f.Call("keeper", "ActivateAccelerationGate", [gate.Id]));
        Assert.Equal("DunShipCannotWarp", shipError.Name);
        Assert.Empty(BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(shipError.Values))));
        Assert.DoesNotContain(f.Context.Flight.Updates, update => update.Command is DestinyCommand.WarpTo);

        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Ships.Find(f.Context.Pilot.ShipId)!.TypeId = originalType;
            world.Add(
                new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = MissionFixture.PilotId,
                    LocationId = f.Context.Pilot.ShipId,
                    FlagId = (int)InventoryFlag.LowSlot0,
                    TypeId = prohibitedType,
                    Quantity = 1,
                    Online = !offline,
                }
            );
            world.SaveChanges();
        }
        var equipmentError = Assert.IsType<PilotCallResult.NamedFailure>(f.Call("keeper", "ActivateAccelerationGate", [gate.Id]));
        Assert.Equal("DunGateInterferingModule", equipmentError.Name);
        var equipment = Assert.Single(BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(equipmentError.Values))));
        Assert.Equal("typeID", equipment.Key);
        Assert.Equal((long)prohibitedType, Assert.IsType<long>(equipment.Value));
        Assert.False(f.Context.Flight.InWarp);
        Assert.DoesNotContain(f.Context.Flight.Updates, u => u.Command is DestinyCommand.WarpTo);

        static void Configure(CatalogDbContext catalog)
        {
            string raw = catalog
                .Database.SqlQueryRaw<string>("SELECT Data AS Value FROM SourceRecord WHERE Dataset='client/dungeons' AND Key='213'")
                .Single();
            var dungeon = JsonNode.Parse(raw)!;
            dungeon["connections"]![0]!["allowedShipsList"] = 459;
            dungeon["connections"]![0]!["allowedShipRaces"] = new JsonArray(1);
            dungeon["connections"]![0]!["disallowedFittedTypesList"] = 900001;
            string updated = dungeon.ToJsonString();
            catalog.Database.ExecuteSql($"UPDATE SourceRecord SET Data={updated} WHERE Dataset='client/dungeons' AND Key='213'");
            string list = "{\"includedTypeIDs\":[520]}";
            catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/typelist','900001',{list})");
        }
    }

    [Fact]
    public void NativeGateReportsDefaultShipBlacklistWithoutStartingWarp()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var mission = Gated(f);
        var gate = Assert.Single(f.Missions.Sites(mission.SystemId).SelectMany(site => site.Gates));
        Assert.Null(gate.Access.AllowedShips);
        Assert.Empty(gate.Access.AllowedRaces);
        Move(f, mission.SystemId, gate.Position);
        f.Handler<CombatAnomalyHandler>().Advance(f.Context);
        var live = f.Services.GetRequiredService<LiveWorld>();
        using (var action = live.Economy.Begin(new(pilots: [MissionFixture.PilotId])))
        {
            action.Pilots.Find(MissionFixture.PilotId)!.ActiveShip.TypeId = FleetDefinitions.CapsuleType;
            action.Commit();
        }

        var denial = Assert.IsType<PilotCallResult.NamedFailure>(f.Call("keeper", "ActivateAccelerationGate", [gate.Id]));
        Assert.Equal("DunBlacklistCannotWarp", denial.Name);
        Assert.Empty(BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(denial.Values))));
        Assert.False(f.Context.Flight.InWarp);
        Assert.DoesNotContain(f.Context.Flight.Updates, update => update.Command is DestinyCommand.WarpTo);
    }

    [Theory]
    [InlineData(25, 1, true)]
    [InlineData(25, 2, false)]
    [InlineData(25, 0, true)]
    [InlineData(29, 1, false)]
    [InlineData(5120, 1, false)]
    public void TypedAccessUsesCatalogListRaceAndDefaultCommandCarrierRestriction(int group, int race, bool allowed)
    {
        InventoryItem ship = new(1, 601, 2, 3, 0, 1, group, (int)InventoryCategory.Ship, 1);
        var access = new MissionGateAccess(null, new HashSet<long> { 1 }, null, null);
        if (group is 29 or 5120)
        {
            access = MissionGateAccess.Default;
        }
        if (allowed)
        {
            MissionGateAccessRules.ValidateShip(access, ship, race, []);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => MissionGateAccessRules.ValidateShip(access, ship, race, []));
        }
    }

    [Fact]
    public void ExplicitTypeInclusionOverridesGroupExclusionAndCanAdmitDefaultRestrictedHull()
    {
        InventoryItem ship = new(1, 670, 2, 3, 0, 1, 29, (int)InventoryCategory.Ship, 1);
        InventoryTypeList list = new(
            new HashSet<long> { 6 },
            new HashSet<long>(),
            new HashSet<long> { 670 },
            new HashSet<long>(),
            new HashSet<long> { 29 },
            new HashSet<long>()
        );
        var access = new MissionGateAccess(list, new HashSet<long>(), null, null);
        MissionGateAccessRules.ValidateShip(access, ship, 0, []);
        Assert.Throws<InvalidDataException>(() => MissionGateAccessRules.ValidateShip(access, ship with { TypeId = 671 }, 0, []));
        Assert.False(MissionGateAccessRules.RequiresKey(new(GateKeyType, Consume: true), true));
        Assert.True(MissionGateAccessRules.RequiresKey(new(GateKeyType), true));
    }

    private static void AssertMissingKey(PilotCallResult result)
    {
        var failure = Assert.IsType<PilotCallResult.NamedFailure>(result);
        Assert.Equal("DunGateLocked_ZeroKey", failure.Name);
        var fields = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(failure.Values)));
        var key = Assert.Single(fields);
        Assert.Equal("key", key.Key);
        Assert.Equal((long)GateKeyType, Assert.IsType<long>(key.Value));
    }

    private static MissionOffer Scarlet(MissionFixture f, int missionId = ScarletMission)
    {
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Add(
                new SavedNpcStanding
                {
                    PilotId = MissionFixture.PilotId,
                    SourceId = 1000044,
                    Value = 8,
                }
            );
            world.SaveChanges();
        }
        return Find(f, missionId);
    }

    private static MissionOffer Gated(MissionFixture f) => Find(f, 875);

    private static MissionOffer Find(MissionFixture f, int id)
    {
        for (int i = 0; i < 10; i++)
        {
            var offer = f.Accept(f.Request());
            if (offer.MissionId == id)
            {
                return offer;
            }
            f.Missions.Act(MissionFixture.PilotId, MissionFixture.AgentId, MissionAction.Quit, offer.Id);
        }
        throw new InvalidOperationException("Missing mission.");
    }

    private static MissionGateActivation Pay(
        MissionFixture f,
        MissionOffer mission,
        MissionGate gate,
        bool commit = true,
        long pilotId = MissionFixture.PilotId
    )
    {
        long shipId = f.Context.Pilot.ShipId;
        using WorldActionScope transaction = new(new(f.Db.Path), new(pilots: [pilotId], ships: [shipId]));
        var world = transaction.World;
        if (pilotId != MissionFixture.PilotId)
        {
            shipId = world.Pilots.Find(pilotId)!.ActiveShipId;
        }
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath);
        var result = MissionGatePayment.Apply(world, catalog, pilotId, shipId, mission.Id, gate, f.Clock.Now);
        if (commit)
        {
            transaction.Commit();
        }
        return result;
    }

    private static long AddKey(
        MissionFixture f,
        long location,
        int quantity,
        InventoryFlag flag = InventoryFlag.Cargo,
        long owner = MissionFixture.PilotId
    )
    {
        using WorldDbContext world = new(f.Db.Path);
        var item = world
            .Add(
                new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = owner,
                    LocationId = location,
                    FlagId = (int)flag,
                    TypeId = GateKeyType,
                    Quantity = quantity,
                }
            )
            .Entity;
        world.SaveChanges();
        return item.Id;
    }

    private static int Quantity(MissionFixture f, long? location)
    {
        using WorldDbContext world = new(f.Db.Path);
        return world
            .Set<OwnedItem>()
            .Where(i => i.TypeId == GateKeyType && (location == null || i.LocationId == location))
            .Sum(i => i.Quantity);
    }

    private static void Move(MissionFixture f, int system, SpacePosition position)
    {
        f.Db.Store.SetPosition(f.Context.Pilot.ShipId, position, system);
        f.Context.ChangeShip(f.Db.Store.FindPilot(1000001)!);
        f.Context.Flight.Snapshot();
    }
}
