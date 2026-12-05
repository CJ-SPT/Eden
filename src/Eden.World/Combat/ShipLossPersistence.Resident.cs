using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Maps;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat.Npcs;
using Eden.World.Docking;
using Eden.World.Drones;
using Eden.World.FactionWarfare;
using Eden.World.Flight;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Maps;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

internal static partial class ShipLossPersistence
{
    internal static InsurancePayout? Apply(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long? npcId,
        long shipId,
        int system,
        FlightPosition position,
        long now,
        IShipLootRoll lootRoll,
        CombatParty? playerAttacker = null,
        bool suppressWreck = false
    )
    {
        long pilotId = pilot.Id;
        Eden.World.Agents.PilotMissionStore.CareerNpcShipLoss(world, catalog, pilot, npcId);
        PilotDroneStore.Release(world, pilotId, shipId);
        var old = pilot.ActiveShip;
        if (PilotTacticalStanceStore.HiddenModifier(world, old) is { } stance)
        {
            world.Remove(stance);
        }
        bool concordLoss = npcId is long sourceNpc && world.Set<WorldNpc>().Find(sourceNpc)?.Role == NpcRole.Concord;
        var moduleIds = world.Set<OwnedItem>().Where(i => i.LocationId == shipId && i.OwnerId == pilotId).Select(i => i.Id).ToArray();
        var items = world
            .Set<OwnedItem>()
            .Where(i => i.OwnerId == pilotId && (i.LocationId == shipId || Enumerable.Contains(moduleIds, i.LocationId)))
            .OrderBy(i => i.Id)
            .ToArray();
        var storedShips = world.Ships.Where(s => s.StoredInId == shipId).OrderBy(s => s.Id).ToArray();
        var escape = concordLoss ? null : LaunchEscapeFrigate(world, catalog, old, storedShips, system, position, now);
        if (escape is not null)
        {
            storedShips = storedShips.Where(s => s.Id != escape.Id).ToArray();
        }
        var storedManifests = IncludeEscapeHull(storedShips.Select(s => ShipStoragePersistence.Manifest(world, s)), escape);
        string storedManifest = JsonSerializer.Serialize(storedManifests);
        string manifest = JsonSerializer.Serialize(items);
        var chance = world.Settings.Capsuleers.Freight.WreckSurvivalPercent;
        HashSet<long>? freight = null;
        if (chance != 50 && world.Set<SavedCapsuleerAgent>().Find(pilotId) is not null)
        {
            var work =
                LiveWorld.Find(world.WorldPath)?.HaulerCheckpoints.GetValueOrDefault(pilotId)?.Work
                ?? HaulerCheckpoint.Read(world.Filter<SavedCapsuleerHauler>(h => h.PilotId == pilotId).SingleOrDefault()?.Progress);
            if (work?.ShipId == shipId)
            {
                freight = work.Freight?.Stacks.Select(stack => stack.ItemId).ToHashSet();
                if (work.CorporationSupply?.FactorySupply?.Refinery?.Cargo is { } refineryCargo)
                {
                    (freight ??= []).Add(refineryCargo.ItemId);
                }
            }
        }
        HashSet<long> survivors = [];
        if (!suppressWreck)
        {
            survivors.UnionWith(
                items
                    .Where(i =>
                        !InventoryDefinitions.IsRigSlot(i.FlagId)
                        && (freight?.Contains(i.Id) == true ? lootRoll.Survives(chance) : lootRoll.Survives())
                    )
                    .Select(i => i.Id)
            );
            foreach (var stored in storedShips)
            {
                if (lootRoll.Survives())
                {
                    survivors.Add(stored.Id);
                }
            }
        }
        Eden.World.Agents.PilotMissionStore.EpicArcCargoDestroyed(world, catalog, pilotId, items, survivors, now);
        var replacement = escape ?? CreateCapsule(world, catalog, old, system, position);
        world
            .Set<ShipLoss>()
            .Add(
                new()
                {
                    ShipId = shipId,
                    PilotId = pilotId,
                    NpcId = npcId,
                    AttackerPilotId = playerAttacker?.CharacterId,
                    CapsuleId = replacement.Id,
                    TypeId = old.TypeId,
                    SystemId = system,
                    Time = now,
                    Name = old.Name,
                    ItemsJson = manifest,
                    StoredShipsJson = storedManifest,
                    DroppedItemIdsJson = JsonSerializer.Serialize(survivors.Order()),
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                }
            );
        CapsuleerIndustry.RecordFleetLoss(world, catalog, pilot, shipId, now, playerAttacker is not null);
        CapsuleerIndustry.RecordEarnedPvpLoss(world, pilot, shipId);
        var attacker = playerAttacker ?? (npcId is long npc ? PilotInteractionHistoryStore.Npc(world.Set<WorldNpc>().Find(npc)!) : null);
        if (attacker is not null)
        {
            // Snapshot locations and fitted flags before survivors move to loose cargo.
            var reportItems = PilotInteractionHistoryStore.LostShipItems(shipId, items, storedManifests, survivors);
            if (playerAttacker is not null)
            {
                ShipKillMarkStore.Award(world, catalog, pilot, old, playerAttacker);
                DynamicBountyStore.RecordLoss(world, catalog, pilot, old, playerAttacker, system, now);
                MilitiaPlayerKills.Settle(
                    world,
                    catalog,
                    pilot,
                    old,
                    playerAttacker,
                    system,
                    new(position.X, position.Y, position.Z),
                    reportItems,
                    now
                );
            }
            PilotInteractionHistoryStore.Destroyed(
                world,
                pilotId,
                $"ship:{shipId}",
                now,
                system,
                PilotInteractionHistoryStore.Player(world, pilot, shipId),
                attacker,
                reportItems,
                shareWithAttackers: true,
                catalog: catalog
            );
        }
        else
        {
            PilotInteractionHistoryStore.ForgetDamage(world, shipId);
        }
        if (suppressWreck)
        {
            WreckStore.DestroyPlayerLoadout(world, catalog, old.Id, now, items);
        }
        var wreck = suppressWreck ? null : WreckStore.CreatePlayer(world, catalog, old, pilot, system, now, items, survivors);
        RegionalConflictStore.Loss(
            world,
            catalog,
            pilotId,
            shipId,
            system,
            new(position.X, position.Y, position.Z),
            playerAttacker?.CharacterId
        );
        foreach (var stored in storedShips)
        {
            if (wreck is not null && survivors.Contains(stored.Id))
            {
                if (stored.OwnerId != pilotId)
                {
                    foreach (var item in ShipStoragePersistence.Contents(world, stored.OwnerId, stored.Id))
                    {
                        item.OwnerId = pilotId;
                    }
                    stored.OwnerId = pilotId;
                    PilotInsuranceStore.VoidRemovedHull(world, stored.Id);
                }
                stored.StoredInId = wreck.Id;
                stored.StorageFlagId = (int)InventoryFlag.Cargo;
            }
            else
            {
                ShipStoragePersistence.Destroy(world, stored);
            }
        }
        PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.ShipLost);
        InsurancePayout? insurance = null;
        if (concordLoss)
        {
            PilotInsuranceStore.VoidRemovedHull(world, shipId);
        }
        else
        {
            insurance = PilotInsuranceStore.SettleLoss(world, catalog, old, now);
        }
        if (world.Set<SavedConcordResponse>().Find(shipId) is { CompletedAt: null } response)
        {
            ConcordPersistence.Complete(world, response, now);
        }
        pilot.ActiveShip = replacement;
        pilot.ActiveShipId = replacement.Id;
        if (world.Set<SavedLogoff>().Find(pilotId) is { } logoff)
        {
            logoff.ShipId = replacement.Id;
        }
        // Satisfy the active-ship FK before deleting the old hull. Both saves
        // belong to this transaction and roll back the replacement together with the loss.
        world.SaveChanges();
        world.Remove(old);
        var kind =
            catalog.RequireItem(old.TypeId).GroupId == FleetDefinitions.CapsuleGroup ? MapActivityKind.CapsuleLoss
            : MilitiaEnlistmentStore.Effective(world, pilot).HasValue ? MapActivityKind.MilitiaShipLoss
            : MapActivityKind.ShipLoss;
        MapStatisticsStore.Record(world, system, now, kind);
        if (
            kind != MapActivityKind.CapsuleLoss
            && pilot.AccountId == CapsuleerCommunityStore.MinerAccountId
            && world is EconomyTransaction { BotReplayOwner: { } replay }
        )
        {
            world.AfterCommit(replay.CountCapsuleerHullLoss);
            if (playerAttacker?.CharacterId is long killer && world.Set<SavedCapsuleerAgent>().Find(killer) is not null)
            {
                world.AfterCommit(replay.CountCapsuleerBotHullKill);
            }
        }
        return insurance;
    }

    internal static IEnumerable<long> LossNpcParticipants(WorldAction world, string path, long ship)
    {
        var rows = world.Set<NpcAggression>();
        var aggressors = rows is EconomySet<NpcAggression, EconomyNpcAggression> resident
            ? resident
                .IndexedSnapshots(nameof(NpcAggression.TargetShipId), ship)
                .Where(row => row.TargetShipId == ship)
                .Select(row => row.NpcId)
            : rows.Where(row => row.TargetShipId == ship).Select(row => row.NpcId);
        var physical = LiveWorld.Find(path)?.CombatForShip(ship)?.Aggressors(ship) ?? [];
        return aggressors.Concat(physical).Concat(ConcordResponders(world, ship));
    }

    private static IEnumerable<long> ConcordResponders(WorldAction world, long shipId)
    {
        if (world.Set<SavedConcordResponse>().Find(shipId) is { CompletedAt: null, CommanderId: long commander } response)
        {
            yield return commander;
            yield return response.FirstCaptainId!.Value;
            yield return response.SecondCaptainId!.Value;
        }
    }
}
