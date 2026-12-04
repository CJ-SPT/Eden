using Eden.Data.World.Combat;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.World.Runtime.Economy;

namespace Eden.World.Sovereignty;

internal static class SkyhookAutomaticTackle
{
    // Pinned build 3662168 autoWarpScrambler on types 81080 and 81933.
    private const long Duration = 20 * TimeSpan.TicksPerSecond;
    private const double Strength = 100;

    internal static TackleEffect[] Incoming(WorldAction world, long ship, long now)
    {
        if (world is not EconomyTransaction || world.Positions.Find(ship) is not { } position || world.Ships.Find(ship) is not { } hull)
        {
            return [];
        }
        return world
            .Filter<SavedPilotHostility>(row => row.SourceShipId == ship && row.LastAttackAt > now - Duration && row.LastAttackAt <= now)
            .AsEnumerable()
            .Select(row => Contact(world, row, hull.OwnerId, position.SystemId))
            .OfType<TackleEffect>()
            .OrderBy(row => row.Module.ItemId)
            .ToArray();
    }

    private static TackleEffect? Contact(WorldAction world, SavedPilotHostility aggression, long owner, int? system)
    {
        long target = aggression.TargetShipId;
        var hook = world.Set<SavedSovereigntySkyhook>().Find(target) ?? SkyhookRaids.Find(world, target);
        if (
            hook is null
            || system.HasValue && hook.SystemId != system
            || world.Set<SavedStructure>().Find(hook.Id) is not { State: not (StructureState.Destroyed or StructureState.Unanchored) }
            || target == hook.SiloId && !hook.Active
        )
        {
            return null;
        }
        int type = hook.Id == target ? SovereigntyResourceRules.SkyhookTypeId : SkyhookRaidRules.SiloTypeId;
        return new(
            owner,
            target,
            new(target, type, DogmaEffect.AutomaticStructureWarpScramble, Duration / TimeSpan.TicksPerMillisecond, 0, 0, Strength, 0, 0, 0),
            new(aggression.SourceShipId, TackleTargetKind.Ship),
            aggression.LastAttackAt,
            checked(aggression.LastAttackAt + Duration)
        );
    }

    internal static double WarpStrength(WorldAction world, long ship, long now) =>
        Incoming(world, ship, now).Sum(row => row.Module.Strength);
}
