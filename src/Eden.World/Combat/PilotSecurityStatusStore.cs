using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Combat;

[Injectable(InjectionType.Singleton)]
internal sealed class SecurityStatusSignal
{
    private long _revision;
    public long Revision => Interlocked.Read(ref _revision);

    public void Publish() => Interlocked.Increment(ref _revision);
}

[Injectable]
internal sealed partial class PilotSecurityStatusStore(WorldDatabase database, TimeProvider clock, SecurityStatusSignal signal)
    : IPilotSecurityStatus
{
    public long Revision => signal.Revision + (Runtime.LiveWorld.Find(database.Path)?.SecurityPenaltyRevision ?? 0);

    public SecurityStatusView Read(long pilotId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        if (!world.PilotExists(pilotId))
        {
            throw new InvalidDataException("Unknown character security status.");
        }
        bool changed = Settle(world, pilotId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        double value = world.Set<SavedSecurityStatus>().Find(pilotId)?.Value ?? 0;
        SecurityStatusRules.Check(value);
        long? due = world.Set<PendingSecurityReward>().Find(pilotId)?.Due;
        if (changed)
        {
            world.AfterCommit(signal.Publish);
        }
        transaction.Commit();
        return new(value, due);
    }

    public IReadOnlyList<SecurityStatusTransaction> History(long pilotId)
    {
        Read(pilotId);
        return WorldActionScope.Inspect(
            database,
            world =>
                world
                    .Filter<SavedSecurityTransaction>(t => t.PilotId == pilotId)
                    .OrderByDescending(t => t.Time)
                    .ThenByDescending(t => t.Id)
                    .AsEnumerable()
                    .Select(t => t.Snapshot())
                    .ToArray()
        );
    }

    internal static void RecordKill(
        WorldDbContext world,
        CatalogDbContext catalog,
        Pilot pilot,
        WorldNpc npc,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        long now
    )
    {
        if (!NpcPopulationRules.RewardsPirateKill(npc.Role))
        {
            return;
        }

        double bonus = attributes.GetValueOrDefault(DogmaAttributeId.EntitySecurityStatusKillBonus);
        if (bonus == 0)
        {
            return;
        }
        Settle(world, pilot.Id, now);
        double current = world.Set<SavedSecurityStatus>().Find(pilot.Id)?.Value ?? 0;
        int level = PilotSkillReader.Level(world, catalog, pilot.Id, (int)SecuritySkill.FastTalk);
        if (level > 0)
        {
            var account = world.Set<Account>().Find(pilot.AccountId)!;
            if (account.GradeAt(now) == AccountCloneGrade.Alpha)
            {
                var alpha = catalog.Require(CatalogData.Client.Clonegrades, pilot.RaceId.ToString(CultureInfo.InvariantCulture));
                int cap = checked((int)(alpha.Skills?.SingleOrDefault(s => s.TypeID == (int)SecuritySkill.FastTalk)?.Level ?? 0));
                level = Math.Min(level, cap);
            }
        }
        double mutator =
            level == 0 ? 0 : catalog.FittingAttributes((int)SecuritySkill.FastTalk).GetValueOrDefault(DogmaAttributeId.FastTalkMutator, 0);
        var reward = SecurityStatusRules.Reward(
            bonus,
            attributes.GetValueOrDefault(DogmaAttributeId.EntitySecurityMaxGain),
            level,
            mutator
        );
        var ship = pilot.ActiveShip ?? world.Ships.Find(pilot.ActiveShipId);
        reward = WithHullBonus(catalog, ship?.TypeId, reward);
        double gain = SecurityStatusRules.Apply(current, reward).After - current;
        if (gain <= 0)
        {
            return;
        }
        var pending = world.Set<PendingSecurityReward>().Find(pilot.Id);
        if (pending is not null && SecurityStatusRules.Apply(current, new(pending.Fraction, pending.Maximum)).After - current >= gain)
        {
            return;
        }
        if (pending is null)
        {
            pending = world
                .Add(new PendingSecurityReward { PilotId = pilot.Id, Due = checked(now + SecurityStatusRules.RewardWindow.Ticks) })
                .Entity;
        }
        pending.NpcId = npc.Id;
        pending.TypeId = npc.TypeId;
        pending.SystemId = npc.SystemId;
        pending.CorporationId = npc.CorporationId;
        pending.Fraction = reward.Fraction;
        pending.Maximum = reward.Maximum;
    }

    private static SecurityReward WithHullBonus(CatalogDbContext catalog, int? hullType, SecurityReward reward)
    {
        // Pinned effect 6868 multiplies the character's Fast Talk percentage by the active hull's CONCORD role bonus.
        double bonus = hullType is int type
            ? catalog.FittingAttributes(type).GetValueOrDefault(DogmaAttributeId.ConcordSecurityGainPercent)
            : 0;
        return reward with { Fraction = reward.Fraction * (1 + bonus / SecurityStatusRules.Percent) };
    }

    private static bool Settle(WorldDbContext world, long pilotId, long now)
    {
        var pending = world.Set<PendingSecurityReward>().Find(pilotId);
        if (pending is null || pending.Due > now)
        {
            return false;
        }
        var state = world.Set<SavedSecurityStatus>().Find(pilotId) ?? world.Add(new SavedSecurityStatus { PilotId = pilotId }).Entity;
        var change = SecurityStatusRules.Apply(state.Value, new(pending.Fraction, pending.Maximum));
        state.Value = change.After;
        if (change.Modification > 0)
        {
            world.Add(
                new SavedSecurityTransaction
                {
                    PilotId = pilotId,
                    Time = pending.Due,
                    NpcId = pending.NpcId,
                    TypeId = pending.TypeId,
                    SystemId = pending.SystemId,
                    CorporationId = pending.CorporationId,
                    Modification = change.Modification,
                    NewValue = change.After,
                }
            );
        }
        world.Remove(pending);
        // A kill at the exact boundary must be able to open a fresh pending row
        // with the same pilot key in this transaction before it commits.
        world.SaveChanges();
        return true;
    }
}
