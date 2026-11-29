using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Corporations;

[Injectable]
internal sealed class CorporationGoalStore(WorldDatabase database, TimeProvider clock) : ICorporationGoals
{
    private const string Table = "WorldCorporationGoal";
    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Corporation goals require a running world.");

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public IReadOnlyList<CorporationGoal> List(CorporationGoalOwner owner, bool includeInactive, uint? state) =>
        Economy.Inspect(world =>
        {
            SavedCorporation corporation = ReadCorporation(world, owner);
            long now = Now;
            return world
                .Filter<SavedCorporationGoal>(goal => goal.CorporationId == corporation.Id)
                .AsEnumerable()
                .Select(row => EffectiveState(row.Snapshot(), now))
                .Where(goal => includeInactive || goal.State == CorporationGoalState.Active)
                .Where(goal => state is null || (uint)goal.State == state)
                .OrderByDescending(goal => goal.CreatedAt)
                .ThenBy(goal => goal.Id)
                .ToArray();
        });

    public CorporationGoal Read(CorporationGoalOwner owner, Guid goalId) =>
        Economy.Inspect(world =>
        {
            SavedCorporation corporation = ReadCorporation(world, owner);
            var row = world
                .Filter<SavedCorporationGoal>(goal => goal.CorporationId == corporation.Id)
                .AsEnumerable()
                .FirstOrDefault(goal => goal.Snapshot().Id == goalId);
            return row is null ? throw new KeyNotFoundException("Corporation goal not found.") : EffectiveState(row.Snapshot(), Now);
        });

    public CorporationGoal Create(CorporationGoalOwner owner, CorporationGoalDraft draft)
    {
        draft = CorporationGoalRules.Validate(draft);
        using var world = Economy.Begin(TransactionParticipants.None);
        SavedCorporation corporation = RequireManager(world, owner);
        long now = Now;
        if (
            draft.ExpiresAt is long expiresAt
            && (
                expiresAt < DateTime.FromFileTimeUtc(now).AddMinutes(1).ToFileTimeUtc()
                || expiresAt > DateTime.FromFileTimeUtc(now).AddYears(2).ToFileTimeUtc()
            )
        )
        {
            throw new InvalidDataException("Choose a goal expiry between one minute and two years from now.");
        }

        var goals = world
            .Filter<SavedCorporationGoal>(goal => goal.CorporationId == corporation.Id)
            .AsEnumerable()
            .Select(row => EffectiveState(row.Snapshot(), now));
        if (goals.Count(goal => goal.State == CorporationGoalState.Active) >= CorporationGoalRules.MaxActiveGoals)
        {
            throw new InvalidDataException($"A corporation can have up to {CorporationGoalRules.MaxActiveGoals} active goals.");
        }

        var goal = new CorporationGoal(
            Guid.NewGuid(),
            corporation.Id,
            owner.PilotId,
            now,
            draft.Name,
            draft.Description,
            draft.DesiredProgress,
            draft.InitialProgress,
            draft.ContributionConfiguration,
            draft.Career,
            draft.ExpiresAt,
            draft.ParticipationLimit,
            draft.ContributionLimit,
            draft.Multiplier,
            draft.InitialProgress >= draft.DesiredProgress ? CorporationGoalState.Completed : CorporationGoalState.Active,
            draft.InitialProgress >= draft.DesiredProgress ? now : null
        );
        var row = world.Add(new SavedCorporationGoal { Id = world.Next(Table), CorporationId = corporation.Id });
        row.Entity.Write(goal);
        world.Commit();
        return goal;
    }

    public CorporationGoal? SetCurrentProgress(CorporationGoalOwner owner, Guid goalId, ulong expected, ulong current)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        SavedCorporation corporation = RequireManager(world, owner);
        SavedCorporationGoal row = Find(world, corporation.Id, goalId);
        CorporationGoal before = EffectiveState(row.Snapshot(), Now);
        if (before.State != CorporationGoalState.Active)
        {
            throw new InvalidDataException("Only active corporation goals can change progress.");
        }
        if (before.CurrentProgress != expected)
        {
            throw new InvalidOperationException("Corporation goal progress changed; refresh and try again.");
        }
        if (current > before.DesiredProgress)
        {
            throw new InvalidDataException("Corporation goal progress cannot exceed its target.");
        }
        if (current == expected)
        {
            return null;
        }
        long now = Now;
        CorporationGoal updated = before with
        {
            CurrentProgress = current,
            State = current == before.DesiredProgress ? CorporationGoalState.Completed : CorporationGoalState.Active,
            FinishedAt = current == before.DesiredProgress ? now : null,
        };
        row.Write(updated);
        world.Commit();
        return updated;
    }

    public void Close(CorporationGoalOwner owner, Guid goalId)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        SavedCorporation corporation = RequireManager(world, owner);
        SavedCorporationGoal row = Find(world, corporation.Id, goalId);
        CorporationGoal goal = EffectiveState(row.Snapshot(), Now);
        if (goal.State != CorporationGoalState.Active)
        {
            throw new InvalidDataException("Only active corporation goals can be closed.");
        }
        row.Write(goal with { State = CorporationGoalState.Closed, FinishedAt = Now });
        world.Commit();
    }

    public void Delete(CorporationGoalOwner owner, Guid goalId)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        SavedCorporation corporation = RequireManager(world, owner);
        SavedCorporationGoal row = Find(world, corporation.Id, goalId);
        world.Remove(row);
        world.Commit();
    }

    public int ActiveCount(CorporationGoalOwner owner) => List(owner, includeInactive: false, state: null).Count;

    private static SavedCorporation RequireManager(WorldAction world, CorporationGoalOwner owner)
    {
        SavedCorporation corporation = ReadCorporation(world, owner);
        if (!CorporationRoleStore.Effective(world, owner.PilotId, corporation).Roles.Has(CorporationRole.ProjectManager))
        {
            throw new UnauthorizedAccessException("Corporation goal management requires the Project Manager role.");
        }
        return corporation;
    }

    private static SavedCorporation ReadCorporation(WorldAction world, CorporationGoalOwner owner)
    {
        if (
            owner.AccountId <= 0
            || owner.PilotId <= 0
            || world.Pilots.Find(owner.PilotId)?.AccountId != owner.AccountId
            || world.Set<SavedCharacterDeletion>().Find(owner.PilotId)?.DeletedAt is not null
        )
        {
            throw new UnauthorizedAccessException("This account does not own the selected pilot.");
        }
        SavedCorporation corporation = CorporationRoleStore.Current(world, owner.PilotId);
        return corporation.ClosedAt is null ? corporation : throw new InvalidDataException("The corporation is closed.");
    }

    private static SavedCorporationGoal Find(WorldAction world, int corporationId, Guid goalId) =>
        world
            .Filter<SavedCorporationGoal>(goal => goal.CorporationId == corporationId)
            .AsEnumerable()
            .FirstOrDefault(goal => goal.Snapshot().Id == goalId)
        ?? throw new KeyNotFoundException("Corporation goal not found.");

    private static CorporationGoal EffectiveState(CorporationGoal goal, long now) =>
        goal.State == CorporationGoalState.Active && goal.ExpiresAt is long expiresAt && expiresAt <= now
            ? goal with
            {
                State = CorporationGoalState.Expired,
                FinishedAt = expiresAt,
            }
            : goal;
}
