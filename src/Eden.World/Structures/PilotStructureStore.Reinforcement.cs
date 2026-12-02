using System.Text.Json;
using Eden.Data.World.Mail;
using Eden.Data.World.Structures;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureStore : IStructureReinforcementSchedules
{
    // CCP's deployment rules apply player edits after 30 days of wall-clock time.
    private const long ReinforcementChangeDelay = 30 * TimeSpan.TicksPerDay;

    public void Update(long pilotId, IReadOnlyList<StructureReinforcementTarget> targets, int weekday, int hour)
    {
        if (targets.Count == 0 || weekday is not (>= 0 and <= 6 or StructureRules.NoReinforcementWeekday) || hour is < 0 or > 23)
        {
            throw new InvalidDataException("Select structures and a valid reinforcement day and UTC hour.");
        }
        if (LiveWorld.Find(database.Path) is null)
        {
            throw new InvalidDataException("Reinforcement schedule changes require a running world.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        using WorldActionScope scope = new(
            database,
            select: world => new(systems: targets.Select(target => Require(world, target.StructureId).SystemId), pilots: [pilotId])
        );
        var world = scope.World;
        long now = Now;
        foreach (int system in targets.Select(target => Require(world, target.StructureId).SystemId).Distinct())
        {
            Advance(world, catalog, now, system);
        }
        var selected = targets
            .Select(target =>
            {
                var structure = Require(world, target.StructureId);
                Manage(world, structure, pilotId);
                if (
                    target.SystemId != structure.SystemId
                    || target.TypeId != structure.TypeId
                    || structure.State == StructureState.Unanchored
                )
                {
                    throw new InvalidDataException("The selected structure no longer matches its directory entry.");
                }
                return structure;
            })
            .DistinctBy(structure => structure.Id)
            .OrderBy(structure => structure.Id)
            .ToArray();

        long applyAt = checked(now + ReinforcementChangeDelay);
        List<StructureReinforcementNoticeEntry> changed = [];
        foreach (var structure in selected)
        {
            if (structure.ReinforceWeekday == weekday && structure.ReinforceHour == hour)
            {
                ClearPendingReinforcement(structure);
            }
            else if (structure.NextReinforceWeekday != weekday || structure.NextReinforceHour != hour)
            {
                structure.NextReinforceWeekday = weekday;
                structure.NextReinforceHour = hour;
                structure.NextReinforceApply = applyAt;
                changed.Add(new(structure.Id, structure.Name, structure.TypeId));
            }
        }
        if (changed.Count > 0)
        {
            int corporation = selected[0].CorporationId;
            string message = JsonSerializer.Serialize(new StructureReinforcementNotice(changed.ToArray(), weekday, hour, applyAt));
            foreach (long receiver in world.MembershipChangeAudience(corporation, corporation).Recipients)
            {
                world.Add(
                    new SavedInboxNotification
                    {
                        Type = InboxNotificationType.StructureReinforcementChanged,
                        SenderId = corporation,
                        ReceiverId = receiver,
                        Created = now,
                        Message = message,
                    }
                );
            }
            PilotInboxStore.PublishResident(world);
        }
        scope.Commit();
    }

    private static StructureReinforcementSchedule? ReadPendingReinforcement(SavedStructure structure) =>
        structure is { NextReinforceWeekday: int weekday, NextReinforceHour: int hour, NextReinforceApply: long applyAt }
            ? new(weekday, hour, applyAt)
            : null;

    private static void ClearPendingReinforcement(SavedStructure structure)
    {
        structure.NextReinforceWeekday = null;
        structure.NextReinforceHour = null;
        structure.NextReinforceApply = null;
    }

    internal static bool ApplyReinforcementSchedule(WorldAction world, SavedStructure structure, long now, StructureBattle? settled = null)
    {
        if (
            ReadPendingReinforcement(structure) is not { } pending
            || pending.AppliesAt > now
            || (settled?.State ?? structure.State)
                is not (StructureState.ShieldVulnerable or StructureState.OnlineDeprecated or StructureState.FobInvulnerable)
            || (
                settled is null
                    ? structure.StateEndsAt.HasValue || world.Set<SavedStructureBattle>().Find(structure.Id)?.RepairAt is not null
                    : settled.EndsAt.HasValue || settled.RepairAt.HasValue
            )
        )
        {
            return false;
        }
        structure.ReinforceWeekday = pending.Weekday;
        structure.ReinforceHour = pending.Hour;
        ClearPendingReinforcement(structure);
        return true;
    }
}
