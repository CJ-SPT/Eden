using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Propulsion;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Sovereignty;

internal static class SkyhookRaids
{
    private static readonly CatalogDefinition<SiloProfile> s_silo = new("sovereignty-skyhook-silo", Load);

    private sealed record SiloProfile(InventoryTypeList Ships, SpacePosition Offset, HullDefense Defense);

    internal static SavedSovereigntySkyhook? Find(WorldAction world, long id) =>
        world.Filter<SavedSovereigntySkyhook>(row => row.SiloId == id).SingleOrDefault();

    internal static bool Available(SavedSovereigntySkyhook hook, SavedStructure parent, long now) =>
        hook.SiloId.HasValue
        && hook.Active
        && hook.OnlineAt <= now
        && parent.State is not (StructureState.Destroyed or StructureState.Unanchored)
        && hook.TheftStartsAt is long starts
        && SkyhookRaidRules.IsOpen(starts, now);

    internal static SovereigntyTheftWindow? Window(SavedSovereigntySkyhook hook, SavedStructure parent, long now) =>
        hook.SiloId.HasValue && hook.Active && parent.State != StructureState.Destroyed && hook.TheftStartsAt is long starts
            ? new(starts, checked(starts + SkyhookRaidRules.WindowDuration), Available(hook, parent, now))
            : null;

    internal static SpacePosition SiloPosition(CatalogDbContext catalog, SavedStructure parent) =>
        StructureCombatTargets.Position(parent) + catalog.Definition(s_silo, SkyhookRaidRules.SiloTypeId).Offset.RotateYaw(parent.Yaw);

    internal static StaticSpaceObject? Contact(WorldAction world, CatalogDbContext catalog, SavedStructure parent, long now)
    {
        if (world.Set<SavedSovereigntySkyhook>().Find(parent.Id) is not { SiloId: long id } hook || hook.OnlineAt > now)
        {
            return null;
        }
        var type = catalog.RequireItem(SkyhookRaidRules.SiloTypeId);
        return new(id, type.Id, type.GroupId, type.CategoryId, hook.CorporationId, SiloPosition(catalog, parent), (float)(type.Radius ?? 0))
        {
            Name = type.Name,
            IsGlobal = false,
            SkyhookSilo = new(parent.Id, hook.LinkedShipId, hook.OnlineAt, hook.LinkEndsAt > 0 ? hook.LinkEndsAt : null)
            {
                Vulnerable = Available(hook, parent, now),
                DamageFractions = new(hook.SiloShield ?? 1, 1, 1),
            },
        };
    }

    internal static void Advance(WorldAction world, CatalogDbContext catalog, SavedSovereigntySkyhook hook, long now)
    {
        var parent = world.Set<SavedStructure>().Find(hook.Id);
        if (!hook.Active || parent is null || parent.State is StructureState.Destroyed or StructureState.Unanchored)
        {
            Cancel(hook);
            return;
        }
        if (hook.NeedsOnlineNotice && now >= hook.OnlineAt)
        {
            hook.NeedsOnlineNotice = false;
            NotifyOwners(world, catalog, hook, InboxNotificationType.SkyhookOnline, hook.OnlineAt);
        }
        if (hook.SiloId is null)
        {
            var planet = SovereigntyResourceCatalog.System(catalog, hook.SystemId).Planets.Single(row => row.PlanetId == hook.PlanetId);
            if (planet.Reagent is null || catalog.FittingType(SkyhookRaidRules.SiloTypeId) is null)
            {
                return;
            }
            hook.SiloId = InventoryPersistence.NextId(world);
            hook.TheftStartsAt = SkyhookRaidRules.NextWindow(hook.Id, Math.Max(now, hook.OnlineAt), parent.ReinforceHour);
        }

        if (hook.TheftStartsAt is not long start)
        {
            start = SkyhookRaidRules.NextWindow(hook.Id, Math.Max(now, hook.OnlineAt), parent.ReinforceHour);
            hook.TheftStartsAt = start;
        }
        if (hook.LinkedPilotId is long pilotId && hook.LinkStartedAt <= now)
        {
            long windowEnd = checked(start + SkyhookRaidRules.WindowDuration);
            bool ended = hook.LinkEndsAt <= now && hook.LinkEndsAt < windowEnd;
            if (
                now >= windowEnd && !ended
                || world.Pilots.Find(pilotId) is not { } pilot
                || pilot.ActiveShipId != hook.LinkedShipId
                || !CanHoldLink(world, catalog, hook, parent, pilot, ended ? hook.LinkEndsAt : now)
            )
            {
                Cancel(hook);
            }
            else if (ended)
            {
                long completed = hook.LinkEndsAt;
                PublishDueWaves(world, catalog, hook, pilotId, hook.LinkEndsAt);
                SovereigntyResourcePersistence.Harvest(world, catalog, hook, hook.LinkEndsAt);
                DropReagents(world, catalog, hook, parent, pilotId, pilot.CorporationId, hook.Surplus, hook.LinkEndsAt);
                hook.Surplus = 0;
                start = SkyhookRaidRules.NextWindow(hook.Id, hook.LinkEndsAt, parent.ReinforceHour);
                hook.TheftStartsAt = start;
                Cancel(hook);
                hook.LinkEndsAt = completed;
                hook.SiloShield = null;
            }
            else
            {
                PublishDueWaves(world, catalog, hook, pilotId, now);
            }
        }
        if (now >= start + SkyhookRaidRules.WindowDuration)
        {
            do
            {
                start = SkyhookRaidRules.NextWindow(hook.Id, checked(start + SkyhookRaidRules.WindowDuration), parent.ReinforceHour);
            } while (now >= start + SkyhookRaidRules.WindowDuration);
            hook.TheftStartsAt = start;
            hook.SiloShield = null;
        }
        if (SkyhookRaidRules.IsOpen(start, now) && hook.WindowAlertAt != start)
        {
            if (hook.LinkedShipId is null)
            {
                hook.LinkEndsAt = 0;
            }
            hook.WindowAlertAt = start;
            NotifyOwners(world, catalog, hook, InboxNotificationType.SkyhookTheftVulnerabilityStarted, start);
        }
    }

    internal static long Deadline(SavedSovereigntySkyhook hook, long now)
    {
        long start = hook.TheftStartsAt ?? long.MaxValue;
        long boundary = start > now ? start : start + SkyhookRaidRules.WindowDuration;
        long wave = hook.LinkedShipId is null ? long.MaxValue : NextWave(hook);
        long completion = hook.LinkEndsAt > now ? hook.LinkEndsAt : long.MaxValue;
        return Math.Min(boundary, Math.Min(wave > now ? wave : long.MaxValue, completion));
    }

    internal static void Cancel(SavedSovereigntySkyhook hook)
    {
        hook.LinkedPilotId = null;
        hook.LinkedShipId = null;
        hook.LinkStartedAt = 0;
        hook.LinkEndsAt = 0;
        hook.LinkAlertWave = 0;
    }

    internal static void Start(
        WorldAction world,
        CatalogDbContext catalog,
        SavedSovereigntySkyhook hook,
        Pilot pilot,
        bool friendly,
        long now
    )
    {
        var parent = world.Set<SavedStructure>().Find(hook.Id);
        if (
            parent is null
            || !Available(hook, parent, now)
            || hook.Surplus == 0
            || (hook.SiloShield ?? 1) > SkyhookRaidRules.LinkShieldFraction
        )
        {
            throw new InvalidDataException("The silo needs available surplus, an open theft window and at most 10% shields.");
        }
        long ship = pilot.ActiveShipId;
        if (
            hook.LinkedShipId.HasValue
            || SkyhookRaidNavigation.Restricts(world, ship, now)
            || PilotCapitalTravelStore.AnalysisLinkActive(world, ship, now)
        )
        {
            throw new InvalidDataException("The silo or your active ship already has a link.");
        }
        var account = world.Set<Account>().Find(pilot.AccountId);
        var type = catalog.RequireItem(pilot.ActiveShip.TypeId);
        if (
            account is null
            || account.CloneGrade != AccountCloneGrade.Omega && account.OmegaExpiresAt <= now
            || !catalog.Definition(s_silo, SkyhookRaidRules.SiloTypeId).Ships.Contains(type.Id, type.GroupId, type.CategoryId)
        )
        {
            throw new InvalidDataException("Link from an eligible ship with an active Omega clone.");
        }
        if (
            !CanHoldLink(world, catalog, hook, parent, pilot, now)
            || world.TetherProtected(ship, now)
            || LiveWorld.StarbaseProtected(world, ship)
        )
        {
            throw new InvalidDataException("Approach within 30 km with an uncloaked, untethered ship.");
        }
        long end = checked(now + (friendly ? SkyhookRaidRules.AuthorizedLinkDuration : SkyhookRaidRules.LinkDuration));
        if (end >= hook.TheftStartsAt!.Value + SkyhookRaidRules.WindowDuration)
        {
            throw new InvalidDataException("There is insufficient time to complete the link in this theft window.");
        }
        hook.LinkedPilotId = pilot.Id;
        hook.LinkedShipId = ship;
        hook.LinkStartedAt = now;
        hook.LinkEndsAt = end;
        StructureCombatTargets.MarkPvp(world, pilot.Id, hook.SystemId, now, now);
        PublishDueWaves(world, catalog, hook, pilot.Id, now);
    }

    internal static void OnParentHit(
        WorldAction world,
        CatalogDbContext catalog,
        SavedSovereigntySkyhook hook,
        SavedStructure parent,
        StructureState original,
        StructureHit hit,
        CombatParty attacker,
        long now
    )
    {
        if (hit.Applied <= 0)
        {
            return;
        }
        if (hit.Battle.State == StructureState.Destroyed)
        {
            parent.State = original;
            SovereigntyResourcePersistence.Advance(world, catalog, now);
            parent.State = StructureState.Destroyed;
            if (hook.Secured + hook.Surplus > 0 && new ShipLootRoll().Survives())
            {
                DropReagents(world, catalog, hook, parent, hook.CorporationId, hook.CorporationId, hook.Secured + hook.Surplus, now);
            }
            Cancel(hook);
            hook.Active = false;
            hook.Secured = 0;
            hook.Surplus = 0;
            hook.CollectionAccessGroupId = null;
            StructureLootStore.DestroyContents(world, parent.Id);
            SovereigntyResourcePersistence.Refresh(world, catalog, now);
        }
        var type = hit.Battle.State switch
        {
            StructureState.Destroyed => InboxNotificationType.SkyhookDestroyed,
            StructureState.ArmorReinforced when original != hit.Battle.State => InboxNotificationType.SkyhookLostShields,
            StructureState.ShieldVulnerable when hit.Battle.StartedAt == now => InboxNotificationType.SkyhookUnderAttack,
            _ => (InboxNotificationType?)null,
        };
        if (type is { } typeId)
        {
            var fractions = hit.Battle.Health.Fractions(StructureBattlePersistence.Profile(world, catalog, parent).Defense);
            NotifyOwners(world, catalog, hook, typeId, now, attacker, fractions, hit.Battle.EndsAt);
        }
    }

    internal static void NotifyOwners(
        WorldAction world,
        CatalogDbContext catalog,
        SavedSovereigntySkyhook hook,
        InboxNotificationType type,
        long now,
        CombatParty? attacker = null,
        HullDamage? fractions = null,
        long? reinforcedUntil = null
    )
    {
        var owner = world.Set<SavedCorporation>().Find(hook.CorporationId);
        if (owner is null)
        {
            return;
        }
        var planet = catalog.CelestialsInSystem(hook.SystemId).FirstOrDefault(row => row.Id == hook.PlanetId);
        var content = new SkyhookNotificationContent(hook.Id, hook.SystemId, hook.PlanetId, planet?.TypeId ?? 0)
        {
            OwnerCorporationId = owner.Id,
            OwnerCorporationName = owner.Name,
            OnlineAt = hook.OnlineAt,
            ReinforcedUntil = reinforcedUntil,
            VulnerableDuration = StructureRules.RepairDuration,
            Attack =
                attacker?.CharacterId is long id && fractions is { } damage
                    ? new(
                        id,
                        attacker.CorporationId,
                        world.Set<SavedCorporation>().Find(attacker.CorporationId)?.Name ?? "",
                        attacker.AllianceId,
                        attacker.AllianceId is int alliance ? world.Set<SavedAlliance>().Find(alliance)?.Name : null,
                        damage,
                        hook.Active
                    )
                    : null,
        };
        foreach (long recipient in world.MembershipChangeAudience(owner.Id, owner.Id).Recipients)
        {
            PilotInboxStore.AddSkyhookNotice(world, owner.Id, recipient, now, type, content);
        }
        PilotInboxStore.PublishResident(world);
    }

    private static void PublishDueWaves(WorldAction world, CatalogDbContext catalog, SavedSovereigntySkyhook hook, long pilot, long now)
    {
        bool friendly = hook.LinkEndsAt - hook.LinkStartedAt == SkyhookRaidRules.AuthorizedLinkDuration;
        for (long at = NextWave(hook); at <= now; at = NextWave(hook))
        {
            int wave = hook.LinkAlertWave;
            HashSet<int> systems = [hook.SystemId];
            int jumps = friendly ? 2 : wave;
            for (int distance = 0; distance < jumps; distance++)
            {
                systems.UnionWith(
                    systems.SelectMany(system => catalog.GatesInSystem(system)).Select(gate => gate.DestinationSystemId).ToArray()
                );
            }
            int duration = checked((int)((hook.LinkEndsAt - at) / TimeSpan.TicksPerMinute));
            var selected = LiveWorld.Find(world.WorldPath)?.CapsuleerActivity.Read().Pilots ?? [];
            foreach (
                var recipient in selected
                    .Where(row => row.PilotId != pilot && systems.Contains(row.SystemId))
                    .DistinctBy(row => row.PilotId)
            )
            {
                PilotInboxStore.AddSkyhookRaidNotice(
                    world,
                    recipient.PilotId,
                    at,
                    new(hook.PlanetId, pilot, hook.LinkStartedAt, wave, duration)
                );
            }
            hook.LinkAlertWave++;
            PilotInboxStore.PublishResident(world);
        }
    }

    private static long NextWave(SavedSovereigntySkyhook hook) =>
        hook.LinkAlertWave switch
        {
            0 => hook.LinkStartedAt,
            1 when hook.LinkEndsAt - hook.LinkStartedAt == SkyhookRaidRules.LinkDuration => hook.LinkStartedAt
                + 2 * TimeSpan.TicksPerMinute,
            2 => hook.LinkStartedAt + 5 * TimeSpan.TicksPerMinute,
            _ => long.MaxValue,
        };

    internal static CombatDamageSettlement Damage(
        CatalogDbContext catalog,
        SavedSovereigntySkyhook hook,
        SavedStructure parent,
        DamageVector damage,
        long now
    )
    {
        var defense = catalog.Definition(s_silo, SkyhookRaidRules.SiloTypeId).Defense;
        double shield = (hook.SiloShield ?? 1) * defense.Shield;
        double applied = Available(hook, parent, now) ? Math.Clamp(damage.Against(defense.ShieldResonance), 0, shield) : 0;
        shield -= applied;
        if (applied > 0)
        {
            hook.SiloShield = shield / defense.Shield;
        }
        return new(new(hook.SiloId!.Value, defense, new(shield, defense.Armor, defense.Structure)), applied, false, null);
    }

    private static bool CanHoldLink(
        WorldAction world,
        CatalogDbContext catalog,
        SavedSovereigntySkyhook hook,
        SavedStructure parent,
        Pilot pilot,
        long now
    )
    {
        var ship = pilot.ActiveShip;
        if (
            ship.Position is not { } point
            || point.SystemId != hook.SystemId
            || world.Set<ShipLoss>().Find(ship.Id) is not null
            || world.Set<SavedLogoff>().Find(pilot.Id)?.ExpiresAt <= now
            || world.Set<Account>().Find(pilot.AccountId) is not { } account
            || account.CloneGrade != AccountCloneGrade.Omega && account.OmegaExpiresAt <= now
            || world.Set<SpatialNavigationState>().Find(ship.Id) is { CloakModuleId: not 0 } or { JumpModuleId: not 0 }
        )
        {
            return false;
        }
        var presence = LiveWorld.Find(world.WorldPath)?.CombatPresence;
        var position = presence is null ? new(point.X, point.Y, point.Z) : presence.FindOnline(hook.SystemId, ship.Id)?.Position;
        if (position is null)
        {
            return false;
        }
        return position.DistanceTo(SiloPosition(catalog, parent))
            <= SkyhookRaidRules.LinkRange
                + (catalog.RequireItem(ship.TypeId).Radius ?? 0)
                + (catalog.RequireItem(SkyhookRaidRules.SiloTypeId).Radius ?? 0);
    }

    private static void DropReagents(
        WorldAction world,
        CatalogDbContext catalog,
        SavedSovereigntySkyhook hook,
        SavedStructure parent,
        long owner,
        int corporation,
        long quantity,
        long at
    )
    {
        var reagent = SovereigntyResourceCatalog
            .System(catalog, hook.SystemId)
            .Planets.Single(row => row.PlanetId == hook.PlanetId)
            .Reagent;
        if (reagent is null || quantity == 0)
        {
            return;
        }
        long id = world.Next("WorldStructureLoot", AssetSafetyRules.FirstLootContainerId - 1);
        if (id >= AssetSafetyRules.LootContainerLimit)
        {
            throw new InvalidDataException("No cargo container identities remain.");
        }
        var center = StructureCombatTargets.Position(parent);
        var side = (hook.SiloId.HasValue ? SiloPosition(catalog, parent) - center : SpacePosition.Zero).Unit;
        if (side == SpacePosition.Zero)
        {
            side = new(1, 0, 0);
        }
        double clearance = JetcanRules
            .LaunchPosition(center, catalog.RequireItem(parent.TypeId).Radius ?? 0, catalog.RequireItem(JetcanRules.TypeId).Radius ?? 0)
            .DistanceTo(center);
        var position = center + side * clearance;
        world.Add(
            new SavedStructureLoot
            {
                Id = id,
                OwnerId = owner,
                CorporationId = corporation,
                StructureId = parent.Id,
                SystemId = hook.SystemId,
                Name = "Orbital Skyhook Reagents",
                X = position.X,
                Y = position.Y,
                Z = position.Z,
                ExpiresAt = checked(at + JetcanRules.Lifetime),
                TypeId = JetcanRules.TypeId,
                Abandoned = true,
            }
        );
        InventoryPersistence.MergeOutput(world, catalog, owner, id, (int)InventoryFlag.Cargo, reagent.TypeId, checked((int)quantity));
    }

    private static SiloProfile Load(CatalogDbContext catalog, int typeId)
    {
        var skyhook = catalog.Require(CatalogData.Client.Types, (long)SovereigntyResourceRules.SkyhookTypeId);
        var graphic = skyhook.GraphicID is long graphicId ? catalog.Read(CatalogData.Client.Graphicids, graphicId) : null;
        var locations = graphic?.GraphicLocationID is long id ? catalog.Read(CatalogData.Client.Graphiclocations, id) : null;
        var locator = (locations?.DirectionalLocators ?? []).FirstOrDefault(row => row.Name == "siloPlacement")?.Position;
        var offset = locator is { X: double x, Y: double y, Z: double z }
            ? new SpacePosition(x, y, z)
            : new((catalog.RequireItem(SovereigntyResourceRules.SkyhookTypeId).Radius ?? 0) + 100, 0, 0);
        return new(
            CatalogTypeLists.Read(catalog, SkyhookRaidRules.EligibleShipList),
            offset,
            StructureBattlePersistence.Profile(catalog, typeId).Defense
        );
    }
}
