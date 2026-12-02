using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Drones;
using Eden.World.FactionWarfare;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Combat;

internal sealed partial class AreaWeaponStore
{
    internal static void StageGuidedImpact(WorldAction world, WorldMissile missile, MissilePayload payload, long now)
    {
        var module = new AreaWeaponProfile(
            missile.ModuleId,
            missile.LauncherTypeId,
            AreaWeaponKind.GuidedBombImpact,
            DogmaEffect.UseMissiles,
            0,
            0,
            0,
            0,
            payload.BlastRadius,
            0,
            0,
            0,
            0,
            new(),
            GuidedWarhead: payload.Warhead
        );
        SavedAreaWeapon row = new()
        {
            Id = world.Next("SavedAreaWeapon", AreaWeaponRules.FirstFlightId),
            PilotId = missile.PilotId,
            SourceShipId = missile.SourceShipId,
            ModuleId = missile.ModuleId,
            SystemId = missile.SystemId,
        };
        var center = payload.Flight.Position;
        row.Save(new(module, null, center, SpacePosition.Zero, center, now, now, Attacker: payload.Source));
        world.Add(row);
    }

    private bool SettleGuidedBomb(
        WorldAction world,
        CatalogDbContext catalog,
        SavedAreaWeapon row,
        AreaWeaponFlight flight,
        long now,
        List<PilotDamage> notifications
    )
    {
        if (
            world.Pilots.Find(row.PilotId) is not { } gunner
            || world.Set<SavedStructure>().Find(row.SourceShipId) is not { } source
            || flight.Module.GuidedWarhead is not { } warhead
        )
        {
            return false;
        }
        bool destroyed = false;
        var targets = Targets(
            world,
            catalog,
            row.SystemId,
            now,
            (position, radius) => position.DistanceTo(flight.Point) <= flight.Module.Radius + radius
        );
        foreach (var target in targets)
        {
            if (
                !CanAffectFromStructure(world, catalog, source, target, now)
                || target.Npc is { } npc && !MilitiaObjectiveStore.CanAttack(world, npc, gunner)
            )
            {
                continue;
            }
            double signature = target.Attributes.GetValueOrDefault(DogmaAttributeId.SignatureRadius);
            if (!double.IsFinite(signature) || signature <= 0)
            {
                continue;
            }
            double speed = target switch
            {
                { Npc: { } npcTarget } => NpcMotion.Velocity(npcTarget).Length,
                { Drone: { } drone } => new SpacePosition(drone.VelocityX, drone.VelocityY, drone.VelocityZ).Length,
                _ => presence.FindArea(row.SystemId, target.Id)?.Velocity.Length ?? 0,
            };
            var damage = warhead.Damage.Scale(MissileRules.Application(warhead, signature, speed));
            destroyed |= ApplyStandupDamage(world, catalog, row, flight, gunner, source, target, damage, now, notifications);
        }
        return destroyed;
    }

    private bool SettleArcingVorton(
        WorldAction world,
        CatalogDbContext catalog,
        SavedAreaWeapon row,
        AreaWeaponFlight flight,
        long now,
        List<PilotDamage> notifications
    )
    {
        if (
            world.Pilots.Find(row.PilotId) is not { } gunner
            || world.Set<SavedStructure>().Find(row.SourceShipId) is not { } source
            || !StructureTargetingRules.Active(source.HasCore, source.State)
            || world.Set<OwnedItem>().Find(row.ModuleId) is not { Online: true } item
            || item.LocationId != source.Id
            || flight.Module.Arcing is not { } arcing
        )
        {
            return false;
        }
        // Bounding the candidate volume avoids fitting calculations on ships that cannot join the chain.
        double reach = arcing.ArcRange * arcing.MaximumTargets + NpcEncounterDefinitions.VisibilityRange;
        var targets = Targets(world, catalog, row.SystemId, now, (position, radius) => position.DistanceTo(flight.Point) <= reach + radius);
        var primary = targets.SingleOrDefault(target => target.Id == flight.TargetId);
        if (primary is null || !CanHit(primary))
        {
            return false;
        }
        var candidates = targets.Where(target => target.Id != primary.Id && CanHit(target)).ToList();
        var previous = primary;
        List<Target> chain = [primary];
        while (chain.Count < arcing.MaximumTargets)
        {
            var next = candidates
                .Select(target => (Target: target, Distance: previous.Position.DistanceTo(target.Position)))
                .Where(entry => entry.Distance <= arcing.ArcRange)
                .OrderBy(entry => entry.Distance)
                .ThenBy(entry => entry.Target.Id)
                .FirstOrDefault();
            if (next.Target is null)
            {
                break;
            }
            previous = next.Target;
            candidates.Remove(previous);
            chain.Add(previous);
        }
        bool destroyed = false;
        for (int index = 0; index < chain.Count; index++)
        {
            var target = chain[index];
            var damage = arcing.Damage.Scale(Math.Pow(arcing.RetainedDamage, index));
            if (damage.Total == 0)
            {
                break;
            }
            destroyed |= ApplyStandupDamage(world, catalog, row, flight, gunner, source, target, damage, now, notifications);
        }
        return destroyed;

        bool CanHit(Target target) =>
            (target.Npc is not { } npc || MilitiaObjectiveStore.CanAttack(world, npc, gunner))
            && CanAffectFromStructure(world, catalog, source, target, now);
    }

    private bool ApplyStandupDamage(
        WorldAction world,
        CatalogDbContext catalog,
        SavedAreaWeapon row,
        AreaWeaponFlight flight,
        Pilot gunner,
        SavedStructure source,
        Target target,
        DamageVector damage,
        long now,
        List<PilotDamage> notifications
    )
    {
        var victim = target.Pilot ?? (target.Drone is { } companion ? world.Pilots.Find(companion.PilotId) : null);
        int weapon = flight.Module.TypeId;
        PilotDroneStore.StandupAggression(world, catalog, gunner, source, target.Id, victim, target.Npc, now, now);
        if (target.Npc is { } npc)
        {
            return NpcDamagePersistence
                .Apply(world, catalog, npc, gunner, source.Id, target.Attributes, damage, now, weapon, sourceParty: flight.Attacker)
                .Destroyed;
        }
        if (target.Drone is { } drone)
        {
            _ = SmartbombStore.DamageDrone(world, drone, PilotDroneStore.Contact(world, catalog, drone, now), damage, now);
        }
        else if (victim is not null)
        {
            HitPilot(world, catalog, row, gunner, target, victim, weapon, damage, now, notifications, flight.Attacker);
        }
        return false;
    }
}
