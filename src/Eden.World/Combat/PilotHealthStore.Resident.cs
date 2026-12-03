using Eden.Data.World.Combat;
using Eden.Data.World.Docking;
using Eden.Data.World.Fittings;
using Eden.Data.World.Repair;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Fittings;
using Eden.World.Repair;
using Eden.World.Runtime;
using Eden.World.Runtime.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

internal sealed partial class PilotHealthStore
{
    internal static ShipHealth Read(WorldAction world, long shipId, HullDefense defense, long now)
    {
        var saved = world.Set<ShipHealthState>().Find(shipId);
        ShipHealth current = new(
            shipId,
            defense,
            saved is null
                ? defense.Undamaged
                : new(
                    ChargedResource.Recharged(
                        saved.ShieldCharge,
                        defense.Shield,
                        defense.ShieldRechargeMilliseconds,
                        Math.Max(0, (now - saved.UpdatedAt) / (double)TimeSpan.TicksPerMillisecond)
                    ),
                    Math.Max(0, defense.Armor - saved.ArmorDamage),
                    Math.Max(0, defense.Structure - saved.StructureDamage)
                )
        );
        var repairs = world.Set<PendingLocalRepair>().Where(r => r.ShipId == shipId && r.CompletesAt <= now).ToArray();
        if (repairs.Length > 0)
        {
            foreach (var repair in repairs)
            {
                current = LocalRepairRules.Apply(current, repair.Amount, repair.Layer);
            }
            if (saved is not null && !current.Remaining.Destroyed)
            {
                if (repairs.Any(r => r.Layer == RepairLayer.Armor))
                {
                    saved.ArmorDamage = Math.Max(0, defense.Armor - current.Remaining.Armor);
                }
                if (repairs.Any(r => r.Layer == RepairLayer.Hull))
                {
                    saved.StructureDamage = Math.Max(0, defense.Structure - current.Remaining.Structure);
                }
            }
            world.RemoveRange(repairs);
            // Every caller owns a world transaction. Settle the single paid
            // completion before combat, fitting or a resource snapshot uses it.
            world.SaveChanges();
        }
        return current;
    }

    internal static DamageResult Apply(
        WorldAction world,
        long shipId,
        HullDefense defense,
        DamageVector damage,
        long now,
        bool bypassResistances = false
    )
    {
        var current = Read(world, shipId, defense, now);
        if (
            world.TetherProtected(shipId, now)
            || TacticalRecloneProtection.Active(world, shipId, now)
            || LiveWorld.StarbaseProtected(world, shipId)
        )
        {
            return new(current.Remaining, 0);
        }
        var appliedDefense = bypassResistances ? CombatDamage.WithoutResistances(defense) : defense;
        if (
            !bypassResistances
            && world is EconomyTransaction
            && world.Set<FlightPosition>().Find(shipId)?.SystemId is int system
            && ProvingGroundsStore.InStalemate(world, system, now)
        )
        {
            appliedDefense = ProvingRules.StalemateDefense(appliedDefense);
        }
        var reactive = (world as EconomyTransaction)?.ActiveReactiveHardener(shipId, now);
        var result = reactive is null
            ? CombatDamage.Apply(current.Remaining, appliedDefense, damage, shipId, now)
            : ApplyReactive(reactive);
        var saved = world.Set<ShipHealthState>().Find(shipId) ?? world.Set<ShipHealthState>().Add(new() { ShipId = shipId }).Entity;
        saved.ShieldCharge = result.Remaining.Shield;
        saved.ArmorDamage = defense.Armor - result.Remaining.Armor;
        saved.StructureDamage = defense.Structure - result.Remaining.Structure;
        saved.UpdatedAt = Math.Max(now, saved.UpdatedAt);
        return result;

        DamageResult ApplyReactive(ActiveFittedModule module)
        {
            var hit = CombatDamage.ApplyWithArmorDamage(current.Remaining, appliedDefense, damage, shipId, now, out var absorbed);
            if (absorbed.Total > 0 && module.Reactive is { } state)
            {
                var received = state.Received;
                module.Reactive = state with
                {
                    Received = new(
                        received.Em + absorbed.Em,
                        received.Explosive + absorbed.Explosive,
                        received.Kinetic + absorbed.Kinetic,
                        received.Thermal + absorbed.Thermal
                    ),
                };
            }
            return hit;
        }
    }
}
