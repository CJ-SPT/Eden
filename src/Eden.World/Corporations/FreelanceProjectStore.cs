using Eden.Data.World.AccessGroups;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Registration;
using Eden.World.AccessGroups;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Corporations;

[Injectable]
internal sealed partial class FreelanceProjectStore(WorldDatabase database, TimeProvider clock) : IFreelanceProjects
{
    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Freelance projects require a running world.");

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public FreelanceProject Create(CorporationGoalOwner owner, FreelanceProjectDraft draft)
    {
        using var world = Economy.Begin(new(pilots: [owner.PilotId]));
        var actor = Actor(world, owner);
        var corporation = RequireManager(world, actor);
        long now = Now;
        var duration = draft.Deadline - now;
        if (
            draft.Name.Trim().Length is < 3 or > 100
            || draft.Description.Length > 4000
            || draft.Career is < 0 or > 4
            || duration < FreelanceProjectRules.MinimumDuration.Ticks
            || duration > FreelanceProjectRules.MaxDurationDays * TimeSpan.TicksPerDay
            || draft.Target is 0 or > long.MaxValue
            || draft.PayoutCents < 0
            || draft.ParticipantLimit is < 1 or > FreelanceProjectRules.MaxParticipants
            || draft.ProgressPerParticipant is 0
            || draft.ProgressPerContribution is 0
            || draft.Multiplier is < 0.1m or > FreelanceProjectRules.MaxMultiplier
            || draft.MinAge is < 0 or > FreelanceProjectRules.MaxAgeDays
            || draft.MaxAge is < 0 or > FreelanceProjectRules.MaxAgeDays
            || draft.MinAge > draft.MaxAge
            || draft.BroadcastSystems.Count > FreelanceProjectRules.MaxBroadcastLocations
        )
        {
            throw new InvalidDataException("Invalid freelance job settings.");
        }
        if (
            draft.AccessListId is long acl
            && (world.Set<SavedAccessGroup>().Find(acl) is null || !AccessGroupRules.CanManage(AccessGroupStore.Role(world, actor.Id, acl)))
        )
        {
            throw new FreelanceProjectException(FreelanceFailure.AccessList);
        }

        if (
            world.Filter<SavedFreelanceProject>(row => row.CorporationId == corporation.Id && row.Deadline > now).Count()
            >= FreelanceProjectRules.MaxActivePerCorporation
        )
        {
            throw new FreelanceProjectException(FreelanceFailure.Capacity);
        }
        var offices = world
            .Filter<SavedCorporationOffice>(office => office.CorporationId == corporation.Id)
            .AsEnumerable()
            .Where(office => UpwellOfficeBillingStore.IsActive(world, office, now))
            .ToArray();
        int[] invalidSystems = draft.BroadcastSystems.Where(system => !offices.Any(office => office.SystemId == system)).ToArray();
        if (invalidSystems.Length != 0)
        {
            throw new FreelanceProjectException(FreelanceFailure.BroadcastLocation, invalidSystems);
        }
        ValidateBroadcastCapacity(world, draft.BroadcastSystems, now);
        if (
            draft.Kind == ProjectContributionKind.DeliverItem
            && draft
                .Filters.SelectMany(filter => filter.Options)
                .Where(option => option.Kind == FreelanceMatchKind.DeliveryLocation)
                .Any(option => !offices.Any(office => office.StationId == option.Id) || !FullPower(world, option.Id, now))
        )
        {
            throw new FreelanceProjectException(FreelanceFailure.DeliveryLocation);
        }
        FreelanceProjectCost cost = FreelanceProjectRules.Cost(now, draft);
        if (draft.ExpectedCost != cost)
        {
            throw new FreelanceProjectException(FreelanceFailure.StaleCost);
        }
        int wallet = CorporationWalletStore.SelectedKey(world, actor.Id, corporation);
        if (!CorporationWalletRules.CanTake(CorporationRoleStore.Effective(world, actor.Id, corporation).Roles, wallet))
        {
            throw new UnauthorizedAccessException("Freelance jobs require access to the selected corporation wallet.");
        }
        var row = world.Add(new SavedFreelanceProject { Id = world.Next(FreelanceProjectSchema.Projects) }).Entity;
        var created = new FreelanceProject(Guid.NewGuid(), corporation.Id, actor.Id, now, wallet, draft with { Name = draft.Name.Trim() });
        row.Write(created);
        PayCorporation(world, row, created, WalletEntryType.FreelanceCreationBaseFee, -cost.BaseFee, now);
        PayCorporation(world, row, created, WalletEntryType.FreelanceCreationBroadcastingFee, -cost.BroadcastFee, now);
        PayCorporation(world, row, created, WalletEntryType.FreelanceCreationRewardsDeposit, -cost.Deposit, now);
        Publish(world, row, created, FreelanceProjectChangeKind.Created, now);
        world.Commit();
        return created;
    }

    public FreelanceProject Close(CorporationGoalOwner owner, Guid id)
    {
        using var world = Economy.Begin(new(pilots: [owner.PilotId]));
        var actor = Actor(world, owner);
        var row = Find(world, id);
        _ = RequireManager(world, actor, row.CorporationId);
        var project = RequireActive(row, Now);
        var closed = Finish(world, row, project, FreelanceProjectState.Closed, Now, actor.Id);
        world.Commit();
        return closed;
    }

    private static void ValidateBroadcastCapacity(WorldAction world, IReadOnlyList<int> systems, long now)
    {
        if (systems.Count == 0)
        {
            return;
        }
        var counts = world
            .Filter<SavedFreelanceProject>(row => row.Deadline > now)
            .AsEnumerable()
            .SelectMany(row => row.Snapshot().Draft.BroadcastSystems)
            .Where(systems.Contains)
            .GroupBy(system => system)
            .ToDictionary(group => group.Key, group => group.Count());
        int[] full = systems.Where(system => counts.GetValueOrDefault(system) >= FreelanceProjectRules.MaxBroadcastPerSystem).ToArray();
        if (full.Length > 0)
        {
            throw new FreelanceProjectException(FreelanceFailure.BroadcastCapacity, full);
        }
    }

    public FreelanceProjectView Read(CorporationGoalOwner owner, Guid id, bool manager = false) =>
        Economy.Inspect(world =>
        {
            var actor = Actor(world, owner);
            var row = Find(world, id);
            var project = Effective(row.Snapshot(), Now);
            var participant = Participant(world, row, actor.Id)?.Snapshot();
            if (manager)
            {
                _ = RequireManager(world, actor, project.CorporationId);
            }
            else if (participant is null && !Visible(world, actor, project))
            {
                throw new KeyNotFoundException("Freelance project not found.");
            }
            return new FreelanceProjectView(project, participant);
        });

    public IReadOnlyList<FreelanceProject> Managed(CorporationGoalOwner owner, bool active, long? from = null, long? until = null) =>
        Economy.Inspect(world =>
        {
            var corporation = RequireManager(world, Actor(world, owner));
            long now = Now;
            return world
                .Filter<SavedFreelanceProject>(row => row.CorporationId == corporation.Id)
                .AsEnumerable()
                .Select(row => Effective(row.Snapshot(), now))
                .Where(project => (project.State == FreelanceProjectState.Active) == active)
                .Where(project => (from is null || project.FinishedAt >= from) && (until is null || project.FinishedAt < until))
                .OrderByDescending(project => project.CreatedAt)
                .ThenBy(project => project.Id)
                .ToArray();
        });

    public IReadOnlyList<FreelanceProject> Corporation(CorporationGoalOwner owner, int corporationId) =>
        Economy.Inspect(world =>
        {
            var actor = Actor(world, owner);
            long now = Now;
            return world
                .Filter<SavedFreelanceProject>(row => row.CorporationId == corporationId && row.Deadline > now)
                .AsEnumerable()
                .Select(row => row.Snapshot())
                .Where(project => Visible(world, actor, project))
                .OrderByDescending(project => project.CreatedAt)
                .ThenBy(project => project.Id)
                .ToArray();
        });

    public IReadOnlyDictionary<int, IReadOnlyList<Guid>> Broadcasted(CorporationGoalOwner owner, int[] systems) =>
        Economy.Inspect(world =>
        {
            var actor = Actor(world, owner);
            long now = Now;
            var catalog = database.Catalog;
            var ship = world.Ships.Find(actor.ActiveShipId);
            int origin =
                ship?.Position?.SystemId
                ?? (
                    ship?.StructureId is long structure
                        ? world.StructureSystemId(structure)
                        : catalog.Stations.GetValueOrDefault(ship?.StationId ?? 0)?.SolarSystemId ?? 0
                );
            if (origin == 0)
            {
                return new Dictionary<int, IReadOnlyList<Guid>>();
            }
            var requested = systems
                .Where(system => catalog.StargateDistance(origin, system) is >= 0 and <= FreelanceProjectRules.BroadcastRangeJumps)
                .ToHashSet();
            return world
                .Filter<SavedFreelanceProject>(row => row.Deadline > now)
                .AsEnumerable()
                .Select(row => row.Snapshot())
                .Where(project => Visible(world, actor, project))
                .OrderByDescending(project => project.CreatedAt)
                .SelectMany(project => project.Draft.BroadcastSystems.Where(requested.Contains).Select(system => (system, project.Id)))
                .GroupBy(result => result.system)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<Guid>)group.Select(entry => entry.Id).ToArray());
        });

    public IReadOnlyList<Guid> Commitments(CorporationGoalOwner owner, bool rewards) =>
        Economy.Inspect(world =>
        {
            var actor = Actor(world, owner);
            long now = Now;
            return world
                .Filter<SavedFreelanceParticipation>(row => row.PilotId == actor.Id)
                .AsEnumerable()
                .Where(row => rewards ? row.Progress > row.Redeemed : row.State == FreelanceParticipationState.Committed)
                .Select(row => world.Set<SavedFreelanceProject>().Find(row.ProjectId)?.Snapshot())
                .OfType<FreelanceProject>()
                .Where(project => rewards || Effective(project, now).State == FreelanceProjectState.Active)
                .OrderByDescending(project => project.CreatedAt)
                .ThenBy(project => project.Id)
                .Select(project => project.Id)
                .ToArray();
        });

    public int CommitLimit(CorporationGoalOwner owner) => Economy.Inspect(world => CommitLimit(world, Actor(world, owner).Id));

    public IReadOnlyList<FreelanceParticipant> Participants(CorporationGoalOwner owner, Guid id) =>
        Economy.Inspect(world =>
        {
            var row = Find(world, id);
            _ = RequireManager(world, Actor(world, owner), row.CorporationId);
            return world
                .Filter<SavedFreelanceParticipation>(participant => participant.ProjectId == row.Id)
                .AsEnumerable()
                .OrderByDescending(participant => participant.Progress)
                .ThenBy(participant => participant.PilotId)
                .Select(participant => participant.Snapshot())
                .ToArray();
        });

    public FreelanceProjectView Commit(CorporationGoalOwner owner, Guid id)
    {
        using var world = Economy.Begin(new(pilots: [owner.PilotId]));
        var actor = Actor(world, owner);
        var row = Find(world, id);
        long now = Now;
        var project = RequireActive(row, now);
        if (!Visible(world, actor, project) || project.Draft.AccessListId is long acl && world.Set<SavedAccessGroup>().Find(acl) is null)
        {
            throw new FreelanceProjectException(FreelanceFailure.Restricted);
        }
        long age = Math.Max(0, now - actor.CreatedAt) / TimeSpan.TicksPerDay;
        if (age < project.Draft.MinAge || age > project.Draft.MaxAge)
        {
            throw new FreelanceProjectException(FreelanceFailure.Age, minAge: project.Draft.MinAge, maxAge: project.Draft.MaxAge);
        }
        var participant = Participant(world, row, actor.Id);
        if (participant?.State is FreelanceParticipationState.Committed or FreelanceParticipationState.Kicked)
        {
            throw new FreelanceProjectException(FreelanceFailure.ParticipationState);
        }
        if (project.Committed >= project.Draft.ParticipantLimit)
        {
            throw new FreelanceProjectException(FreelanceFailure.ParticipantLimit);
        }
        int commitments = world
            .Filter<SavedFreelanceParticipation>(candidate => candidate.PilotId == actor.Id)
            .AsEnumerable()
            .Count(candidate =>
                candidate.State == FreelanceParticipationState.Committed
                && world.Set<SavedFreelanceProject>().Find(candidate.ProjectId)?.Deadline > now
            );
        if (commitments >= CommitLimit(world, actor.Id))
        {
            throw new FreelanceProjectException(FreelanceFailure.CommitmentLimit);
        }
        if (participant is null)
        {
            participant = world
                .Add(
                    new SavedFreelanceParticipation
                    {
                        Id = world.Next(FreelanceProjectSchema.Participants),
                        ProjectId = row.Id,
                        PilotId = actor.Id,
                    }
                )
                .Entity;
            project = project with { Participants = project.Participants + 1 };
        }
        participant.State = FreelanceParticipationState.Committed;
        participant.ContributionPilotId = actor.Id;
        project = project with { Committed = project.Committed + 1 };
        row.Write(project);
        Publish(world, row, project, FreelanceProjectChangeKind.ParticipantAdded, now, participant.Snapshot());
        world.Commit();
        return new(project, participant.Snapshot());
    }

    public FreelanceProjectView Leave(CorporationGoalOwner owner, Guid id, long? kicked)
    {
        using var world = Economy.Begin(new(pilots: [owner.PilotId]));
        var actor = Actor(world, owner);
        var row = Find(world, id);
        if (kicked is not null)
        {
            _ = RequireManager(world, actor, row.CorporationId);
        }
        var project = RequireActive(row, Now);
        var participant = Participant(world, row, kicked ?? actor.Id);
        if (participant?.State != FreelanceParticipationState.Committed)
        {
            throw new FreelanceProjectException(FreelanceFailure.ParticipationState);
        }
        participant.State = kicked is null ? FreelanceParticipationState.Resigned : FreelanceParticipationState.Kicked;
        participant.ContributionPilotId = 0;
        project = project with { Committed = project.Committed - 1 };
        row.Write(project);
        Publish(world, row, project, FreelanceProjectChangeKind.ParticipantRemoved, Now, participant.Snapshot(), actor.Id);
        if (kicked is not null)
        {
            Publish(world, row, project, FreelanceProjectChangeKind.ParticipantKicked, Now, participant.Snapshot(), actor.Id);
        }
        world.Commit();
        return new(project, participant.Snapshot());
    }

    public FreelanceProjectView Redeem(CorporationGoalOwner owner, Guid id)
    {
        using var world = Economy.Begin(new(pilots: [owner.PilotId]));
        var actor = Actor(world, owner);
        var row = Find(world, id);
        var project = Effective(row.Snapshot(), Now);
        var participant = Participant(world, row, actor.Id) ?? throw new KeyNotFoundException("Freelance reward not found.");
        long amount = checked((long)(participant.Progress - participant.Redeemed) * project.Draft.PayoutCents);
        if (amount > 0)
        {
            var wallet = world.Set<PilotWallet>().Find(actor.Id) ?? world.Add(new PilotWallet { PilotId = actor.Id }).Entity;
            wallet.Cents = checked(wallet.Cents + amount);
            CorporationWalletStore.AddEntry(
                world,
                actor.Id,
                CorporationWalletRules.MasterKey,
                Now,
                project.CorporationId,
                amount,
                wallet.Cents,
                WalletEntryType.FreelanceContributionRewards,
                row.Id,
                project.Draft.Name
            );
            participant.Redeemed = participant.Progress;
            Publish(world, row, project, FreelanceProjectChangeKind.RewardRedeemed, Now, participant.Snapshot());
            world.Commit();
        }
        return new(project, participant.Snapshot());
    }

    public void SettleExpired()
    {
        long now = Now;
        using var world = Economy.Begin(TransactionParticipants.None);
        foreach (var row in world.Filter<SavedFreelanceProject>(row => row.Deadline <= now).AsEnumerable())
        {
            var project = row.Snapshot();
            _ = Finish(world, row, project, FreelanceProjectState.Expired, project.Draft.Deadline);
        }
        world.Commit();
    }

    internal static void CloseCorporation(WorldAction world, int corporationId, long now)
    {
        foreach (
            var row in world.Filter<SavedFreelanceProject>(row => row.CorporationId == corporationId && row.Deadline != null).AsEnumerable()
        )
        {
            var project = row.Snapshot();
            if (project.Draft.Deadline <= now)
            {
                _ = Finish(world, row, project, FreelanceProjectState.Expired, project.Draft.Deadline);
            }
            else
            {
                _ = Finish(world, row, project, FreelanceProjectState.Closed, now);
            }
        }
    }

    private int CommitLimit(WorldAction world, long pilot)
    {
        int type = FreelanceProjectRules.FreelancingSkillType;
        int level = new TrainedSkill(type, world.SkillPoints(pilot, type) ?? 0, 2).Level;
        return FreelanceProjectRules.CommitLimit(level);
    }

    private static bool Visible(WorldAction world, Pilot actor, FreelanceProject project) =>
        project.Draft.AccessListId is not long acl
        || project.CreatorId == actor.Id
        || CanManage(world, actor, project.CorporationId)
        || world.Set<SavedAccessGroup>().Find(acl) is not null
            && AccessGroupStore.Match(world, acl, actor.Id, actor.CorporationId, AccessGroupStore.Alliance(world, actor.CorporationId)).Role
                is AccessGroupRole.Member
                    or AccessGroupRole.Manager
                    or AccessGroupRole.Admin;

    private static Pilot Actor(WorldAction world, CorporationGoalOwner owner) =>
        world.Pilots.Find(owner.PilotId) is { } actor
        && owner.AccountId > 0
        && actor.AccountId == owner.AccountId
        && world.Set<SavedCharacterDeletion>().Find(owner.PilotId)?.DeletedAt is null
            ? actor
            : throw new UnauthorizedAccessException("This account does not own the selected pilot.");

    private static SavedCorporation RequireManager(WorldAction world, Pilot actor, int? corporationId = null) =>
        CanManage(world, actor, corporationId ?? actor.CorporationId)
            ? world.Set<SavedCorporation>().Find(actor.CorporationId)!
            : throw new UnauthorizedAccessException("Freelance jobs require the Project Manager role.");

    private static bool CanManage(WorldAction world, Pilot actor, int corporationId) =>
        actor.CorporationId == corporationId
        && world.Set<SavedCorporation>().Find(corporationId) is { ClosedAt: null } corporation
        && CorporationRoleStore.Effective(world, actor.Id, corporation).Roles.Has(CorporationRole.ProjectManager);

    private static SavedFreelanceProject Find(WorldAction world, Guid id)
    {
        string token = id.ToString("N");
        return world.Filter<SavedFreelanceProject>(row => row.Token == token).SingleOrDefault()
            ?? throw new KeyNotFoundException("Freelance project not found.");
    }

    private static SavedFreelanceParticipation? Participant(WorldAction world, SavedFreelanceProject row, long pilotId) =>
        world
            .Filter<SavedFreelanceParticipation>(candidate => candidate.ProjectId == row.Id && candidate.PilotId == pilotId)
            .SingleOrDefault();

    private static FreelanceProject RequireActive(SavedFreelanceProject row, long now)
    {
        var project = Effective(row.Snapshot(), now);
        return project.State == FreelanceProjectState.Active ? project : throw new FreelanceProjectException(FreelanceFailure.ProjectState);
    }

    private static FreelanceProject Effective(FreelanceProject project, long now) =>
        project.State == FreelanceProjectState.Active && project.Draft.Deadline <= now
            ? project with
            {
                State = FreelanceProjectState.Expired,
                FinishedAt = project.Draft.Deadline,
            }
            : project;

    private static FreelanceProject Finish(
        WorldAction world,
        SavedFreelanceProject row,
        FreelanceProject project,
        FreelanceProjectState state,
        long now,
        long actor = 0
    )
    {
        long remaining = checked((long)(project.Draft.Target - project.Progress) * project.Draft.PayoutCents);
        PayCorporation(world, row, project, WalletEntryType.FreelanceClosingRefunds, remaining, now);
        var finished = project with { State = state, FinishedAt = now };
        row.Write(finished);
        foreach (var participant in world.Filter<SavedFreelanceParticipation>(p => p.ProjectId == row.Id).AsEnumerable())
        {
            participant.ContributionPilotId = 0;
        }
        var kind = state switch
        {
            FreelanceProjectState.Closed => FreelanceProjectChangeKind.Closed,
            FreelanceProjectState.Completed => FreelanceProjectChangeKind.Completed,
            _ => FreelanceProjectChangeKind.Expired,
        };
        Publish(world, row, finished, kind, now, actor: actor);
        return finished;
    }

    private static void PayCorporation(
        WorldAction world,
        SavedFreelanceProject row,
        FreelanceProject project,
        WalletEntryType type,
        long amount,
        long now
    )
    {
        if (amount != 0)
        {
            CorporationWalletStore.Pay(world, project.CorporationId, project.CreatorId, row.Id, type, amount, now, project.WalletKey);
        }
    }
}
