using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class AbyssalStore
{
    private static readonly CatalogDefinition<AbyssalRepairPulse[]> s_remoteRepair = new("abyssal-npc-remote-repair", RemoteRepair);

    private static AbyssalRepairPulse[] RemoteRepair(CatalogDbContext catalog, int type)
    {
        var profile = s_npcProfiles.Read(catalog, type);
        var effects = FittingCatalog.Effects(catalog, type);
        List<AbyssalRepairPulse> cycles = [];
        Add(
            DogmaEffect.BehaviorArmorRepair,
            false,
            DogmaAttributeId.ArmorRepairAmount,
            DogmaAttributeId.BehaviorArmorRepairDuration,
            DogmaAttributeId.BehaviorArmorRepairRange,
            DogmaAttributeId.BehaviorArmorRepairFalloff
        );
        Add(
            DogmaEffect.BehaviorShieldRepair,
            true,
            DogmaAttributeId.ShieldBonus,
            DogmaAttributeId.BehaviorShieldRepairDuration,
            DogmaAttributeId.BehaviorShieldRepairRange,
            DogmaAttributeId.BehaviorShieldRepairFalloff
        );
        return [.. cycles];

        void Add(
            DogmaEffect effect,
            bool shield,
            DogmaAttributeId amount,
            DogmaAttributeId duration,
            DogmaAttributeId range,
            DogmaAttributeId falloff
        )
        {
            if (effects.Contains(effect) && Value(amount) > 0 && Value(duration) > 0)
            {
                cycles.Add(
                    new(
                        shield,
                        Value(amount),
                        checked((long)(Value(duration) * TimeSpan.TicksPerMillisecond)),
                        Value(range),
                        Value(falloff)
                    )
                );
            }
        }

        double Value(DogmaAttributeId attribute) => profile.Attributes.GetValueOrDefault(attribute);
    }

    private static void RepairAllies(WorldAction world, CatalogDbContext catalog, SavedAbyssalRun run, long previous, long now)
    {
        long start = run.ExpiresAt - AbyssalRules.Duration;
        var hostiles = world
            .Filter<WorldNpc>(npc =>
                npc.AnchorKind == NpcAnchorKind.Abyssal
                && npc.EncounterId == run.Id
                && npc.Role == NpcRole.Pirate
                && npc.DestroyedAt == null
                && npc.RetiredAt == null
            )
            .ToArray();
        foreach (var source in hostiles)
        {
            foreach (var pulse in catalog.Definition(s_remoteRepair, source.TypeId).Where(cycle => cycle.Due(previous, now, start)))
            {
                int room = source.SpawnSlot / AbyssalRules.ObjectsPerRun;
                var target = hostiles
                    .Where(ally =>
                        ally.Id != source.Id && ally.SpawnSlot / AbyssalRules.ObjectsPerRun == room && ally.FactionId == source.FactionId
                    )
                    .Select(ally => RepairTarget(ally, pulse, pulse.AmountAt(Point(source).DistanceTo(Point(ally)))))
                    .Where(candidate => candidate.Repair > 0)
                    .OrderByDescending(candidate => candidate.Repair)
                    .ThenBy(candidate => candidate.Npc.Id)
                    .FirstOrDefault();

                if (target.Repair <= 0)
                {
                    continue;
                }
                if (pulse.Shield)
                {
                    target.Npc.ShieldCharge = target.Shield + target.Repair;
                    target.Npc.UpdatedAt = now;
                }
                else
                {
                    target.Npc.ArmorDamage -= target.Repair;
                }
                target.Npc.RepairRevision++;
            }
        }

        (WorldNpc Npc, double Repair, double Shield) RepairTarget(WorldNpc ally, AbyssalRepairPulse pulse, double amount)
        {
            if (amount <= 0 || !pulse.Shield)
            {
                return (ally, Math.Min(amount, ally.ArmorDamage), 0);
            }
            var defense = ShipHealth.DefenseFrom(
                AbyssalEnvironmentRules.Apply(
                    s_npcProfiles.Read(catalog, ally.TypeId).Attributes,
                    AbyssalEnvironmentStore.At(run, Point(ally))
                )
            );
            double shield = ChargedResource.Recharged(
                ally.ShieldCharge,
                defense.Shield,
                defense.ShieldRechargeMilliseconds,
                Math.Max(0, (now - ally.UpdatedAt) / (double)TimeSpan.TicksPerMillisecond)
            );
            return (ally, Math.Min(amount, Math.Max(0, defense.Shield - shield)), shield);
        }

        static SpacePosition Point(WorldNpc npc) => new(npc.X, npc.Y, npc.Z);
    }
}
