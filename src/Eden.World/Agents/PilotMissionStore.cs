using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.FactionWarfare;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Agents;

internal sealed record MissionTrackingView(IReadOnlyList<MissionTrackingEntry> Entries, long ExpiresAt);

[Injectable(InjectionType.Singleton)]
internal sealed partial class PilotMissionStore(
    WorldDatabase database,
    INpcDirectory directory,
    TimeProvider clock,
    PilotTrainingStore training,
    ICooperativeFleets fleets,
    PilotLossSettlement losses,
    SqliteWorld lookup,
    IPilotDamageEvents damageEvents
) : IPilotMissions, IPilotMissionContainers, IPilotResearch, IMissionReinforcements, IResearchInvitationTicks, IMissionExpiryTicks
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private CatalogAgent Agent(long id) => directory.Agent(id) ?? throw new InvalidDataException("Choose an active NPC agent.");

    private static Pilot Pilot(WorldDbContext world, long id) =>
        world.Pilots.Include(p => p.Account).Include(p => p.ActiveShip).ThenInclude(s => s.Position).SingleOrDefault(p => p.Id == id)
        ?? throw new InvalidDataException("Unknown mission pilot.");

    private static int Skill(WorldDbContext world, CatalogDbContext catalog, Pilot pilot, MissionSocialSkill skill) =>
        Skill(world, catalog, pilot, (int)skill);

    private static int Skill(WorldDbContext world, CatalogDbContext catalog, Pilot pilot, int skill) =>
        Skill(new SqlWorldAction(world), catalog, pilot, skill);

    private static int Skill(WorldAction world, CatalogDbContext catalog, Pilot pilot, MissionSocialSkill skill) =>
        Skill(world, catalog, pilot, (int)skill);

    private static int Skill(WorldAction world, CatalogDbContext catalog, Pilot pilot, int skill)
    {
        int level = PilotSkillReader.Level(world, catalog, pilot.Id, skill);
        if (pilot.Account.CloneGrade == AccountCloneGrade.Alpha)
        {
            var alpha = catalog.Read(
                CatalogData.Client.Clonegrades,
                pilot.RaceId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            int maximum = checked((int)(alpha?.Skills?.FirstOrDefault(s => s.TypeID == skill)?.Level ?? 0));
            level = Math.Min(level, maximum);
        }
        return level;
    }

    public AgentAccess Access(long pilotId, long agentId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return AccessOwned(pilotId, agentId);
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Inspect(world => Access(world, catalog, ResidentPilot(world, pilotId), Agent(agentId), Now));
    }

    private AgentAccess AccessOwned(long pilotId, long agentId)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldDbContext world = new(database.Path);
            using CatalogDbContext catalog = new(database.CatalogPath);
            return Access(world, catalog, Pilot(world, pilotId), Agent(agentId));
        }
    }

    public AgentServiceInformation Information(long pilotId, long agentId)
    {
        return LiveWorld.Execute(database.Path, () => InformationOwned(pilotId, agentId), nameof(Information));
    }

    private AgentServiceInformation InformationOwned(long pilotId, long agentId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var pilot = ResidentPilot(world, pilotId);
                var agent = Agent(agentId);
                long now = Now;
                var access = Access(world, catalog, pilot, agent, now);
                // Show Info observes saved deadlines without expiring or creating offers.
                var active = world
                    .Filter<SavedMission>(m =>
                        m.PilotId == pilotId
                        && m.AgentId == agentId
                        && m.ClosedAt == null
                        && m.ExpiresAt > now
                        && (m.State == MissionState.Offered || m.State == MissionState.Accepted)
                    )
                    .SingleOrDefault();
                if (agent.Type == AgentType.Heraldry)
                {
                    return new AgentServiceInformation(
                        agent,
                        ParagonMissionCatalog.IsAgent(agent),
                        access.Allowed && active is null,
                        access.Reason
                    )
                    {
                        ReplayAt = ParagonReplayAt(world, catalog, pilotId, now),
                    };
                }
                if (agent.Type == AgentType.Career)
                {
                    return new(
                        agent,
                        CareerMissionCatalog.ForAgent(catalog, agent).Count != 0,
                        access.Allowed && active is null,
                        access.Reason
                    );
                }
                if (agent.Type == AgentType.EpicArc)
                {
                    return new AgentServiceInformation(
                        agent,
                        EpicArcCatalog.ForAgent(catalog, agent.Id).Any(),
                        access.Allowed && active is null,
                        access.Reason
                    )
                    {
                        ReplayAt = EpicArcReplayAt(world, catalog, pilotId, agentId, now),
                    };
                }
                bool content =
                    agent.Type is AgentType.Basic or AgentType.Event or AgentType.FactionalWarfare
                    && access.Allowed
                    && ProfilesForAgent(catalog, agent, agent.Level, false).Any();
                bool fixedService = agent.Type == AgentType.Event && MissionCatalog.ForFixedAgent(catalog, agent.Id).Any();
                var information = AgentInformationRules.Describe(
                    agent,
                    access,
                    content,
                    active is not null,
                    active?.Storyline == true,
                    fixedService
                );
                if (agent.Type != AgentType.Research)
                {
                    return information;
                }
                var project = world.Filter<SavedResearchProject>(p => p.PilotId == pilotId && p.AgentId == agentId).SingleOrDefault();
                return information with
                {
                    ResearchFields = ResearchFields(catalog, agentId),
                    Research = project is null
                        ? null
                        : new(
                            project.Id,
                            agent,
                            project.SkillId,
                            ResearchRules.Accrue(project.Points, project.PointsPerDay, project.SettledAt, now),
                            project.PointsPerDay
                        ),
                };
            }
        );
    }

    private static AgentAccess Access(WorldDbContext world, CatalogDbContext catalog, Pilot pilot, CatalogAgent agent) =>
        Access(new SqlWorldAction(world), catalog, pilot, agent);

    private static AgentAccess Access(WorldAction world, CatalogDbContext catalog, Pilot pilot, CatalogAgent agent, long now = 0)
    {
        if (agent.Type == AgentType.Heraldry)
        {
            return ParagonAccess(world, catalog, pilot, agent, now);
        }
        if (agent.Type == AgentType.Career)
        {
            return CareerAccess(world, catalog, pilot, agent, now);
        }
        bool fixedAgent = agent.Type == AgentType.Event && MissionCatalog.ForFixedAgent(catalog, agent.Id).Any();
        if (
            (agent.Type is not (AgentType.Basic or AgentType.Research or AgentType.FactionalWarfare or AgentType.EpicArc) && !fixedAgent)
            || agent.Level is < 1 or > MissionRules.MaximumAgentLevel
        )
        {
            return new(false, "This special agent's mission service is not implemented.", 0, 0, 0, 0);
        }
        if (
            fixedAgent
            && (
                world is not EconomyTransaction
                || agent.Space is null
                || world
                    .Filter<SavedMission>(m => m.PilotId == pilot.Id && m.AgentId == agent.Id && (m.ClosedAt != null || m.ExpiresAt <= now))
                    .Any()
            )
        )
        {
            return new(false, "This one-time agent assignment is unavailable or has already ended.", 0, 0, 0, 0);
        }
        if (
            agent.Type == AgentType.FactionalWarfare
            && (world is not EconomyTransaction || (int?)MilitiaEnlistmentStore.Effective(world, pilot) != agent.FactionId)
        )
        {
            return new(false, "Enlist in this agent's militia to request missions.", 0, 0, 0, 0);
        }
        // Pinned standingUtil.GetStandingBonusSkillTypeID and appConst.factionsPirates.
        var factionKind = (AgentStandingFaction?)agent.FactionId;
        bool pirate =
            factionKind
            is AgentStandingFaction.Guristas
                or AgentStandingFaction.AngelCartel
                or AgentStandingFaction.BloodRaiders
                or AgentStandingFaction.Sansha
                or AgentStandingFaction.Serpentis
                or AgentStandingFaction.Deathless;
        bool bonuses =
            factionKind
            is not (
                AgentStandingFaction.Drifters
                or AgentStandingFaction.RogueDrones
                or AgentStandingFaction.Triglavian
                or AgentStandingFaction.Edencom
            );
        int connections = Skill(world, catalog, pilot, MissionSocialSkill.Connections);
        int diplomacy = Skill(world, catalog, pilot, MissionSocialSkill.Diplomacy);
        int criminal = Skill(world, catalog, pilot, MissionSocialSkill.CriminalConnections);
        double Effective(long source) =>
            MissionRules.EffectiveStanding(
                world.Set<SavedNpcStanding>().Find(pilot.Id, source)?.Value ?? 0,
                connections,
                diplomacy,
                criminal,
                pirate,
                bonuses
            );
        if (agent.Type == AgentType.EpicArc)
        {
            var entry = MissionRules.Access(
                agent.Level,
                Effective(agent.Id),
                Effective(agent.CorporationId),
                agent.FactionId is int epicFaction ? Effective(epicFaction) : 0,
                pilot.Account.CloneGrade == AccountCloneGrade.Omega
            );
            return EpicArcAccess(world, catalog, pilot, agent, entry, now);
        }
        if (fixedAgent)
        {
            return FixedAgentRules.Access(
                agent.Level,
                Effective(agent.Id),
                Effective(agent.CorporationId),
                agent.FactionId is int fixedFaction ? Effective(fixedFaction) : 0,
                pilot.Account.CloneGrade == AccountCloneGrade.Omega
            );
        }
        return agent.Type == AgentType.Research
            ? ResearchRules.Access(
                agent.Level,
                Effective(agent.Id),
                Effective(agent.CorporationId),
                agent.FactionId is int researchFaction ? Effective(researchFaction) : 0,
                pilot.Account.CloneGrade == AccountCloneGrade.Omega
            )
            : MissionRules.Access(
                agent.Level,
                Effective(agent.Id),
                Effective(agent.CorporationId),
                agent.FactionId is int faction ? Effective(faction) : 0,
                pilot.Account.CloneGrade == AccountCloneGrade.Omega
            );
    }

    public IReadOnlyList<MissionTrackingEntry> Tracking(long pilotId) =>
        LiveWorld.Execute(database.Path, () => TrackingOwned(pilotId), nameof(Tracking));

    private IReadOnlyList<MissionTrackingEntry> TrackingOwned(long pilotId)
    {
        var reads = LiveReadModels.Find(database.Path);
        return (reads?.MissionTracking(pilotId, Now, () => LoadTracking(pilotId)) ?? LoadTracking(pilotId)).Entries;
    }

    private sealed record MissionTrackingTargetRow(long MissionId, int TypeId, long Id, double HomeX, double HomeY, double HomeZ);

    private MissionTrackingView LoadTracking(long pilotId)
    {
        using WorldActionScope action = new(database, new(pilots: [pilotId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = ResidentPilot(world, pilotId);
        long now = Now;
        var rows = world
            .Filter<SavedMission>(mission => mission.PilotId == pilotId && mission.ClosedAt == null)
            .OrderBy(mission => mission.Id)
            .ToArray();
        var active = rows.Where(mission => !Expire(world, catalog, mission, now)).ToArray();
        long expires = active.Select(mission => mission.ExpiresAt).DefaultIfEmpty(long.MaxValue).Min();
        var offers = active
            .Where(mission => mission.State == MissionState.Accepted)
            .Select(mission => Snapshot(world, catalog, pilot, mission))
            .ToArray();
        var entries = TrackingEntries(world, catalog, offers);
        action.Commit();
        return new(entries, expires);
    }

    private static IReadOnlyList<MissionTrackingEntry> TrackingEntries(
        WorldAction world,
        CatalogDbContext catalog,
        IReadOnlyList<MissionOffer> offers
    )
    {
        if (offers.Count == 0)
        {
            return [];
        }
        var npcs = world.Set<WorldNpc>();
        var targets = offers
            .SelectMany(offer =>
            {
                long mission = offer.Id;
                var members = world
                    .Filter<SavedMissionMember>(member =>
                        member.MissionId == mission && (member.CompletesMission || offer.MiningCombatRequired && member.Required)
                    )
                    .Select(member => member.NpcId)
                    .ToArray();
                var structures = world
                    .Filter<SavedMissionStructure>(structure =>
                        structure.MissionId == mission
                        && (structure.Required || structure.CompletesMission)
                        && structure.DestroyedAt == null
                    )
                    .Select(structure => structure.NpcId)
                    .ToArray();
                return members
                    .Concat(structures)
                    .Select(id => npcs.Find(id))
                    .OfType<WorldNpc>()
                    .Where(npc => npc is { DestroyedAt: null, RetiredAt: null })
                    .Select(npc => new MissionTrackingTargetRow(
                        mission,
                        npc.TypeId,
                        npc.Id,
                        npc.HomeX ?? npc.X,
                        npc.HomeY ?? npc.Y,
                        npc.HomeZ ?? npc.Z
                    ));
            })
            .ToLookup(target => target.MissionId);
        return Array.AsReadOnly(
            offers
                .Select(offer => new MissionTrackingEntry(
                    offer,
                    Array.AsReadOnly(
                        MissionCatalog.Find(catalog, offer.MissionId).Rooms.Select(room => offer.Position + room.Position).ToArray()
                    )
                )
                {
                    Targets = Array.AsReadOnly(
                        targets[offer.Id]
                            .OrderBy(target => target.Id)
                            .Select(target => new MissionTrackingTarget(
                                target.TypeId,
                                target.Id,
                                new(target.HomeX, target.HomeY, target.HomeZ)
                            ))
                            .ToArray()
                    ),
                })
                .ToArray()
        );
    }

    public IReadOnlyList<MissionOffer> Journal(long pilotId, long? agentId = null)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return JournalOwned(pilotId, agentId);
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Read(
            world =>
            {
                var pilot = ResidentPilot(world, pilotId);
                var rows = world
                    .Filter<SavedMission>(m => m.PilotId == pilotId && m.ClosedAt == null && (agentId == null || m.AgentId == agentId))
                    .OrderBy(m => m.Id)
                    .ToArray();
                long now = Now;
                return rows.Where(m => !Expire(world, catalog, m, now)).Select(m => Snapshot(world, catalog, pilot, m)).ToArray();
            },
            new(pilots: [pilotId])
        );
    }

    private IReadOnlyList<MissionOffer> JournalOwned(long pilotId, long? agentId = null)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldDbContext world = new(database.Path);
            using CatalogDbContext catalog = new(database.CatalogPath);
            using var transaction = world.Database.BeginTransaction();
            var pilot = Pilot(world, pilotId);
            var rows = world
                .Set<SavedMission>()
                .Where(m => m.PilotId == pilotId && m.ClosedAt == null && (agentId == null || m.AgentId == agentId))
                .OrderBy(m => m.Id)
                .ToArray();
            foreach (var row in rows)
            {
                Expire(world, row, Now);
            }
            world.SaveChanges();
            transaction.Commit();
            return rows.Where(m => m.ClosedAt is null).Select(m => Snapshot(world, catalog, pilot, m)).ToArray();
        }
    }

    public MissionOffer? Current(long pilotId, long agentId, int? missionId = null)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return CurrentOwned(pilotId, agentId, missionId);
        }
        _ = Agent(agentId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Read(
            world =>
            {
                var row = world
                    .Filter<SavedMission>(m =>
                        m.PilotId == pilotId && m.AgentId == agentId && (missionId == null || m.MissionId == missionId)
                    )
                    .OrderByDescending(m => m.Id)
                    .FirstOrDefault();
                if (row is null)
                {
                    return null;
                }
                Expire(world, catalog, row, Now);
                return Snapshot(world, catalog, ResidentPilot(world, pilotId), row);
            },
            new(pilots: [pilotId])
        );
    }

    public MissionOffer? SharedMission(long viewerId, long ownerId, long agentId)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Fleet mission reads require the resident world.");
        return live.Economy.Inspect(world =>
        {
            if (!fleets.MembersInFleet(viewerId, [ownerId]).Contains(ownerId))
            {
                throw new InvalidDataException("Read only your own missions or those of your current fleet members.");
            }
            long now = Now;
            var row = world
                .Filter<SavedMission>(mission => mission.PilotId == ownerId && mission.AgentId == agentId && mission.ClosedAt == null)
                .SingleOrDefault();
            if (
                row is not { State: MissionState.Offered or MissionState.Accepted }
                || row.ExpiresAt <= now
                || world.Pilots.Find(ownerId) is not { } owner
            )
            {
                return null;
            }
            using CatalogDbContext catalog = new(database.CatalogPath);
            return Snapshot(world, catalog, owner, row);
        });
    }

    private MissionOffer? CurrentOwned(long pilotId, long agentId, int? missionId)
    {
        _ = Agent(agentId);
        _ = Journal(pilotId, agentId);
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            using WorldDbContext world = new(database.Path);
            using CatalogDbContext catalog = new(database.CatalogPath);
            var pilot = Pilot(world, pilotId);
            var row = world
                .Set<SavedMission>()
                .Where(m => m.PilotId == pilotId && m.AgentId == agentId && (missionId == null || m.MissionId == missionId))
                .OrderByDescending(m => m.Id)
                .FirstOrDefault();
            return row is null ? null : Snapshot(world, catalog, pilot, row);
        }
    }

    public MissionUpdate Act(long pilotId, long agentId, MissionAction action, long? offerId = null) =>
        ActForPilot(pilotId, agentId, action, offerId, requireQuitLocation: false);

    public MissionUpdate QuitAtAgent(long pilotId, long agentId, long offerId) =>
        ActForPilot(pilotId, agentId, MissionAction.Quit, offerId, requireQuitLocation: true);

    private MissionUpdate ActForPilot(long pilotId, long agentId, MissionAction action, long? offerId, bool requireQuitLocation) =>
        LiveWorld.Find(database.Path) is { } live
            ? ActResident(live, pilotId, agentId, action, offerId, requireQuitLocation: requireQuitLocation)
            : ActOwned(pilotId, agentId, action, offerId, requireQuitLocation);

    private MissionUpdate ActOwned(long pilotId, long agentId, MissionAction action, long? offerId, bool requireQuitLocation)
    {
        using var ownership = LiveWorld.Find(database.Path)?.Enter();
        using (database.EnterMovement())
        {
            var agent = Agent(agentId);
            using WorldDbContext world = new(database.Path);
            using CatalogDbContext catalog = new(database.CatalogPath);
            using var transaction = world.Database.BeginTransaction();
            long now = Now;
            training.Advance(world, pilotId, now);
            var pilot = Pilot(world, pilotId);
            var result = Act(
                new SqlWorldAction(world),
                catalog,
                pilot,
                agent,
                action,
                offerId,
                now,
                [],
                requireQuitLocation: requireQuitLocation
            );
            transaction.Commit();
            return result;
        }
    }

    private MissionUpdate Act(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        CatalogAgent agent,
        MissionAction action,
        long? offerId,
        long now,
        IReadOnlyList<long> sharers,
        int? epicChoice = null,
        bool requireQuitLocation = false,
        long? completedReplayOfferId = null
    )
    {
        long pilotId = pilot.Id;
        long agentId = agent.Id;
        if (
            world is not EconomyTransaction
            && (
                agent.Type is AgentType.FactionalWarfare or AgentType.Heraldry or AgentType.Career or AgentType.EpicArc
                || MissionCatalog.FixedAgentIds.Contains(agentId)
            )
        )
        {
            throw new InvalidDataException("This agent's mission actions require the resident world.");
        }
        var researchProject = agent.Type == AgentType.Research ? RequireResearchMissionProject(world, pilot, agent) : null;
        var row = world.Set<SavedMission>().SingleOrDefault(m => m.PilotId == pilotId && m.AgentId == agentId && m.ClosedAt == null);
        if (offerId.HasValue && (row is null || row.Id != offerId))
        {
            throw new InvalidDataException("This mission action is stale. Reopen the agent conversation.");
        }
        List<MissionStandingChange> standings = [];
        if (row is not null && Expire(world, catalog, row, now, standings))
        {
            world.SaveChanges();
            return new(Snapshot(world, catalog, pilot, row), "failed", [], standings) { Expired = true };
        }
        List<InventoryChange> changes = [];
        string eventName = "";
        MissionPayment? payment = null;
        double? researchPoints = null;
        SavedMission? continuation = null;
        long? storylineAgentId = null;
        IReadOnlyList<long> retiredAgentIds = [];
        switch (action)
        {
            case MissionAction.Request:
                if (completedReplayOfferId.HasValue && row is not null)
                {
                    throw new InvalidDataException("This epic arc replay confirmation is stale.");
                }
                if (row is null)
                {
                    RequireAgentAccess(world, catalog, pilot, agent, now);
                    MissionProfile? epicOffer = null;
                    EpicArcReplay? replay = null;
                    bool remoteRequest = false;
                    if (agent.Type == AgentType.EpicArc)
                    {
                        var next =
                            FindEpicArcOffer(world, catalog, pilotId, agentId, now)
                            ?? throw new InvalidDataException("This agent has no epic arc assignment for you.");
                        epicOffer = MissionCatalog.Find(catalog, next.Stage.Id);
                        replay = next.Replay;
                        remoteRequest = next.StartsArc || epicOffer.RemoteAccept;
                    }
                    if (completedReplayOfferId is long completed && replay?.CompletedOfferId != completed)
                    {
                        throw new InvalidDataException("This epic arc replay confirmation is stale.");
                    }
                    if (!remoteRequest)
                    {
                        RequireAgentLocation(pilot, agent);
                    }
                    if (replay is not null && !completedReplayOfferId.HasValue)
                    {
                        return new(null, "", [], []) { ReplayConfirmation = replay };
                    }
                    row = Offer(world, catalog, pilot, agent, agent.Level, false, now, epicOffer);
                    if (researchProject is not null)
                    {
                        researchProject.InvitationDueAt = ResearchMissionNextAt(row);
                    }
                    eventName = "offered";
                }
                break;
            case MissionAction.Accept:
            case MissionAction.AcceptRemotely:
                RequireState(row, MissionState.Offered);
                if (!row!.Storyline)
                {
                    RequireAgentAccess(world, catalog, pilot, agent, now);
                }
                if (action == MissionAction.Accept)
                {
                    RequireAgentLocation(pilot, agent);
                }
                var profile = MissionCatalog.Find(catalog, row.MissionId);
                if (action == MissionAction.AcceptRemotely && !profile.RemoteAccept)
                {
                    throw new InvalidDataException("Visit the issuing agent to accept this mission.");
                }
                AcceptOffer(world, catalog, pilot, agent, row, profile, now, changes);
                if (researchProject is not null)
                {
                    researchProject.InvitationDueAt = ResearchMissionNextAt(row);
                }
                eventName = "accepted";
                break;
            case MissionAction.Complete:
            case MissionAction.CompleteRemotely:
                RequireState(row, MissionState.Accepted);
                bool remoteTurnIn = action == MissionAction.CompleteRemotely;
                var mission = MissionCatalog.Find(catalog, row!.MissionId);
                if (mission.Kind == MissionKind.Choice)
                {
                    if (!IsEpicArcSuccessor(catalog, mission, epicChoice))
                    {
                        throw new InvalidDataException("Choose one of the offered epic arc branches.");
                    }
                }
                else if (epicChoice is not null)
                {
                    throw new InvalidDataException("This epic arc choice is stale.");
                }
                RequireChainAcceptance(world, catalog, agent, row, mission);
                RequireFixedAssignment(world, catalog, row, mission);
                RequireResidentReward(world, row, mission);
                if (remoteTurnIn)
                {
                    if (!mission.RemoteComplete)
                    {
                        throw new InvalidDataException("Visit the mission's required location to complete it.");
                    }
                }
                else
                {
                    RequireTurnInLocation(world, catalog, pilot, agent, row, mission);
                }
                if (mission.Kind is MissionKind.Combat or MissionKind.Mining && !row.ObjectiveComplete)
                {
                    throw new InvalidDataException(
                        mission.RequiresContainerLoot && !mission.Definition.Scripted
                            ? "Retrieve the required cargo from the mission warehouse first."
                        : mission.MiningCombatRequired ? "Clear the mission's required hostiles and mine the required deposits first."
                        : mission.Kind == MissionKind.Mining ? "Mine the required deposits in your mission pocket first."
                        : "The mission's combat objective is not complete."
                    );
                }
                if (mission.CargoType > 0)
                {
                    if (!mission.Definition.PreserveObjectiveCargo)
                    {
                        ConsumeCargo(world, catalog, pilot, row, mission, changes, remoteTurnIn);
                    }
                    else if (Cargo(world, pilot, row, mission, remoteTurnIn).Sum(item => (long)item.Quantity) < mission.CargoQuantity)
                    {
                        throw new InvalidDataException("Bring the required mission cargo to complete this assignment.");
                    }
                }
                if (mission.Paragon)
                {
                    RequireAgentAccess(world, catalog, pilot, agent, now);
                    payment = PayParagon(world, pilot, row);
                    retiredAgentIds = RetireParagonOffers(world, catalog, row, now);
                }
                else if (researchProject is not null)
                {
                    researchPoints = PayResearchMission(world, catalog, pilot, agent, researchProject, row, now, standings);
                }
                else
                {
                    payment = Pay(world, catalog, pilot, agent, row, mission.NameId, now, standings, sharers);
                }
                if (
                    (
                        mission.Definition.EpicArcId.HasValue
                            ? GrantEpicArcReward(world, catalog, pilot, row, agent)
                            : GrantItemReward(world, catalog, row, agent.StationId)
                    ) is
                    { } rewardChange
                )
                {
                    changes.Add(rewardChange);
                }
                var bonusLocation = mission.Definition.EpicArcId.HasValue
                    ? EpicArcGiftLocation(pilot, agent)
                    : (agent.StationId.GetValueOrDefault(), (int)InventoryFlag.Hangar);
                if (
                    mission.Definition.Scripted
                    && CareerBonus(world, catalog, row, mission, bonusLocation.Item1, bonusLocation.Item2, now) is { } bonusItem
                )
                {
                    changes.Add(bonusItem);
                }
                Close(world, row, MissionState.Completed, now);
                if (
                    !row.Storyline
                    && agent.Type is not (AgentType.FactionalWarfare or AgentType.Heraldry or AgentType.Career)
                    && (agent.Type != AgentType.EpicArc || EpicArcCatalog.CountsForStoryline(row.MissionId))
                )
                {
                    storylineAgentId = Progress(world, catalog, pilot, agent, row.Level, now);
                }
                continuation = mission.Definition.EpicArcId is int arc
                    ? ContinueEpicArc(world, catalog, pilot, row, arc, epicChoice, now, changes)
                    : ContinueChain(world, catalog, pilot, agent, row, mission, now);
                eventName = "completed";
                break;
            case MissionAction.Decline:
                RequireState(row, MissionState.Offered);
                DeclineStanding(world, catalog, agent, row!, now, standings);
                Close(world, row!, MissionState.Declined, now);
                eventName = "offer_declined";
                break;
            case MissionAction.Quit:
                RequireState(row, MissionState.Accepted);
                if (requireQuitLocation && !AtAgentLocation(pilot, agent))
                {
                    throw new InvalidDataException("Return to the issuing agent to quit this mission.");
                }
                ApplyMissionPenalty(world, catalog, agent, row!, StandingEvent.AgentMissionFailed, now, standings);
                Close(world, row!, MissionState.Quit, now);
                eventName = "quit";
                break;
            case MissionAction.View:
            case MissionAction.Defer:
                break;
            default:
                throw new InvalidDataException("Unknown mission action.");
        }
        world.SaveChanges();
        // Generated inventory IDs and mission IDs must be visible in the reply.
        var snapshot = row is null ? null : Snapshot(world, catalog, pilot, row);
        if (snapshot is not null && researchPoints is not null)
        {
            snapshot = snapshot with { ResearchPoints = researchPoints };
        }
        return new(snapshot, eventName, changes, standings, payment?.BalanceCents, payment?.PointsBefore ?? 0, payment?.PointsAfter ?? 0)
        {
            Continuation = continuation is null ? null : Snapshot(world, catalog, pilot, continuation),
            StorylineAgentId = storylineAgentId,
            RetiredAgentIds = retiredAgentIds,
            CorporationPointsAfter = payment?.CorporationPointsAfter,
        };
    }

    private static void AcceptOffer(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        CatalogAgent agent,
        SavedMission row,
        MissionProfile profile,
        long now,
        List<InventoryChange> changes
    )
    {
        if (!profile.AvailableTo(agent) || !profile.Definition.EpicArcId.HasValue && profile.AttacksFaction(agent.FactionId))
        {
            throw new InvalidDataException("This mission is unavailable to this agent's corporation or faction.");
        }
        if (profile.MiningCombatRequired && world is not EconomyTransaction)
        {
            throw new InvalidDataException("Mining missions with required hostiles require the resident world.");
        }
        RequireChainAcceptance(world, catalog, agent, row, profile);
        RequireFixedAssignment(world, catalog, row, profile);
        RequireResidentReward(world, row, profile);
        row.State = MissionState.Accepted;
        row.AcceptedAt = now;
        row.ExpiresAt = Deadline(profile, now);
        var giftLocation = profile.Definition.EpicArcId.HasValue
            ? EpicArcGiftLocation(pilot, agent)
            : (agent.StationId.GetValueOrDefault(), (int)InventoryFlag.Hangar);
        if (profile.CareerGift is not null)
        {
            changes.Add(CareerGift(world, catalog, row, profile, giftLocation.Item1, giftLocation.Item2));
        }
        foreach (var gift in profile.Definition.AdditionalGifts)
        {
            changes.Add(
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    pilot.Id,
                    giftLocation.Item1,
                    giftLocation.Item2,
                    gift.TypeId,
                    gift.Quantity
                )
            );
        }
        if (profile.Kind == MissionKind.Courier && (!profile.Definition.EpicArcId.HasValue || profile.ArcSuppliesCourierCargo))
        {
            changes.Add(CreateCourierCargo(world, catalog, pilot.Id, CourierPickupStation(row, profile, agent), profile));
        }
        if (!profile.Deposits.IsEmpty)
        {
            SeedMiningDeposits(world, row, profile);
        }
        SeedContainers(world, catalog, row, profile);
        SeedStructures(world, catalog, row, profile, now);
        SeedCareerSalvage(world, catalog, pilot, row, profile, now);
    }

    private static void RequireState(SavedMission? mission, MissionState state)
    {
        if (mission?.State != state)
        {
            throw new InvalidDataException("The mission is not in the required state.");
        }
    }

    private static void RequireAgentAccess(WorldDbContext world, CatalogDbContext catalog, Pilot pilot, CatalogAgent agent) =>
        RequireAgentAccess(new SqlWorldAction(world), catalog, pilot, agent);

    private static void RequireAgentAccess(WorldAction world, CatalogDbContext catalog, Pilot pilot, CatalogAgent agent, long now = 0)
    {
        var access = Access(world, catalog, pilot, agent, now);
        if (!access.Allowed)
        {
            throw new InvalidDataException(access.Reason);
        }
    }

    private CatalogAgent? TurnInAgent(CatalogDbContext catalog, MissionProfile mission, CatalogAgent issuingAgent) =>
        mission.Kind switch
        {
            MissionKind.Courier when !mission.Definition.DeliverToAgent => null,
            MissionKind.AgentHandoff => EpicArcHandoff(catalog, mission, issuingAgent),
            _ => issuingAgent,
        };

    private void RequireTurnInLocation(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        CatalogAgent agent,
        SavedMission row,
        MissionProfile mission
    )
    {
        var contact = TurnInAgent(catalog, mission, agent);
        if (contact is null)
        {
            RequireStation(pilot, row.DestinationStation);
        }
        else if (agent.Type == AgentType.FactionalWarfare && mission.Kind is not (MissionKind.Courier or MissionKind.AgentHandoff))
        {
            if ((int?)MilitiaEnlistmentStore.Effective(world, pilot) != agent.FactionId || pilot.ActiveShip.Position is not null)
            {
                throw new InvalidDataException("Dock while enlisted in the issuing militia to complete the mission.");
            }
        }
        else
        {
            RequireAgentLocation(pilot, contact);
        }
    }

    private static bool DockedAt(Pilot pilot, int? station) =>
        station is not null && pilot.ActiveShip.Position is null && pilot.ActiveShip.DockedLocationId == station;

    private static bool AtAgentLocation(Pilot pilot, CatalogAgent agent) =>
        agent.Space is { } space
            ? pilot.ActiveShip.Position is { } position
                && FixedAgentRules.InRange(space, position.SystemId ?? 0, new(position.X, position.Y, position.Z))
            : DockedAt(pilot, agent.StationId);

    private static void RequireStation(Pilot pilot, int? station)
    {
        if (!DockedAt(pilot, station))
        {
            throw new InvalidDataException("Dock at the mission's required station to perform this action.");
        }
    }

    private static void RequireAgentLocation(Pilot pilot, CatalogAgent agent)
    {
        if (agent.Space is null)
        {
            RequireStation(pilot, agent.StationId);
            return;
        }
        if (!AtAgentLocation(pilot, agent))
        {
            throw new InvalidDataException("Approach this agent in its solar system to exchange mission cargo.");
        }
    }

    private MissionOffer Snapshot(WorldDbContext world, CatalogDbContext catalog, Pilot pilot, SavedMission row) =>
        Snapshot(new SqlWorldAction(world), catalog, pilot, row);

    private MissionOffer Snapshot(WorldAction world, CatalogDbContext catalog, Pilot pilot, SavedMission row)
    {
        var profile = MissionCatalog.Find(catalog, row.MissionId);
        var agent = Agent(row.AgentId);
        var handoff = profile.Kind == MissionKind.AgentHandoff ? EpicArcHandoff(catalog, profile, agent) : null;
        var pickupStation = profile.Kind == MissionKind.Courier ? catalog.RequireStation(CourierPickupStation(row, profile, agent)) : null;
        bool toSpaceAgent = profile.Definition.DeliverToAgent && agent.Space is not null;
        var deliveryStation = profile.Kind == MissionKind.Courier && !toSpaceAgent ? catalog.RequireStation(row.DestinationStation) : null;
        MissionCargo? cargo = pickupStation is not null
            ? new(
                profile.CargoType,
                profile.CargoQuantity,
                profile.CargoVolume,
                pickupStation.Id,
                toSpaceAgent ? checked((int)agent.Id) : row.DestinationStation
            )
            {
                PickupTypeId = pickupStation.TypeId,
                DestinationTypeId = deliveryStation?.TypeId ?? agent.Space!.TypeId,
                PickupSystemId = pickupStation.SolarSystemId,
            }
            : null;
        bool atAgent = AtAgentLocation(pilot, agent);
        bool hasCargo =
            profile.CargoType > 0
            && Cargo(world, pilot, row, profile, requireLocalHangar: profile.RemoteComplete && !atAgent).Sum(i => (long)i.Quantity)
                >= profile.CargoQuantity;
        bool complete =
            row.State == MissionState.Completed
            || (
                profile.Kind is MissionKind.Courier or MissionKind.Trade
                    ? hasCargo
                    : handoff is not null && AtAgentLocation(pilot, handoff)
                        || row.ObjectiveComplete && (profile.CargoType == 0 || hasCargo)
            );
        long? declineCooldownEndsAt = null;
        if (row.State == MissionState.Offered && HasDeclineWindow(catalog, agent.Type, row.MissionId))
        {
            var decline = world.Set<SavedAgentDecline>().Find(row.PilotId, row.AgentId);
            declineCooldownEndsAt = DeclineWindowEnds(LastFreeDeclineAt(world, agent.Type, row, decline, Now));
        }
        return new(
            row.Id,
            row.MissionId,
            profile.Name,
            profile.Briefing,
            agent,
            row.Level,
            profile.Kind,
            row.State,
            row.OfferedAt,
            row.AcceptedAt,
            row.ExpiresAt,
            new(row.IskCents, row.LoyaltyPoints, row.CorporationFraction, row.FactionFraction),
            row.Storyline,
            profile.DungeonId,
            deliveryStation?.SolarSystemId ?? row.SystemId,
            deliveryStation is null ? new(row.X, row.Y, row.Z) : new(deliveryStation.X, deliveryStation.Y, deliveryStation.Z),
            complete,
            cargo
        )
        {
            NameId = profile.NameId,
            BriefingId = profile.BriefingId,
            Dialogue = profile.Dialogue,
            PilotId = row.PilotId,
            CombatComplete =
                row.ObjectiveComplete
                || profile.MiningCombatRequired && row.State == MissionState.Accepted && EnemiesComplete(world, row, profile),
            MiningCombatRequired = profile.MiningCombatRequired,
            Bonus = Bonus(row, profile.CareerBonusItem is not null),
            DeclineCooldownEndsAt = declineCooldownEndsAt,
            EnemyFactionId = profile.EnemyFaction,
            HasShipRestrictions = profile
                .Rooms.SelectMany(r => r.Gates)
                .Any(g => g.Access.AllowedShips is not null || g.Access.AllowedRaces.Count > 0),
            ItemReward = row.ItemRewardTypeId > 0 && row.ItemRewardQuantity > 0 ? new(row.ItemRewardTypeId, row.ItemRewardQuantity) : null,
            CareerGift = profile.CareerGift,
            AdditionalGifts = profile.Definition.AdditionalGifts,
            RequiresScanner = profile.Definition.Scan is not null,
            CareerBonusItem = profile.CareerBonusItem,
            EpicArcId = profile.Definition.EpicArcId,
            WarnOnArcAbandonment = EpicArcCatalog.IsPirateArc(profile.Definition.EpicArcId),
            RemoteAccept = profile.RemoteAccept,
            RemoteComplete = profile.RemoteComplete,
            AtAgentLocation = atAgent,
            EpicArcTargetAgentId = handoff?.Id,
            EpicArcTargetStation = handoff?.Space is null ? handoff?.StationId : null,
            EpicArcTargetSystem = handoff?.Space?.SystemId ?? handoff?.SystemId,
            EpicArcTargetTypeId =
                handoff?.Space?.TypeId ?? (handoff?.StationId is int targetStation ? catalog.RequireStation(targetStation).TypeId : null),
            EpicArcTargetPosition = handoff?.Space?.Position,
            EpicArcStandingFactionId = profile.ArcStandings is { Count: 1 }
                ? int.Parse(profile.ArcStandings.Keys.Single(), System.Globalization.CultureInfo.InvariantCulture)
                : null,
            ResearchPoints = ResearchMissionPoints(world, catalog, pilot, agent, row),
            Retrieval =
                profile.Kind != MissionKind.Courier && profile.CargoType > 0
                    ? new(
                        profile.CargoType,
                        profile.CargoQuantity,
                        profile.CargoVolume,
                        hasCargo && (!profile.RequiresContainerLoot || profile.Definition.Scripted || row.ObjectiveComplete)
                            || row.State == MissionState.Completed,
                        agent.Space?.TypeId ?? catalog.RequireStation(agent.StationId!.Value).TypeId
                    )
                    : null,
        };
    }

    private static MissionBonus? Bonus(SavedMission row, bool hasItem = false) =>
        (row.BonusIskCents > 0 || hasItem) && row.BonusWindowTicks > 0
            ? new(
                row.BonusIskCents,
                row.BonusWindowTicks,
                row.AcceptedAt is long accepted ? checked(accepted + row.BonusWindowTicks) : null
            )
            : null;

    private static OwnedItem[] Cargo(
        WorldAction world,
        Pilot pilot,
        SavedMission row,
        MissionProfile profile,
        bool requireLocalHangar = false
    )
    {
        bool useDestinationHangar = !requireLocalHangar || DockedAt(pilot, row.DestinationStation);
        return world
            .Set<OwnedItem>()
            .Where(i =>
                i.OwnerId == pilot.Id
                && i.TypeId == profile.CargoType
                && i.Singleton == profile.CargoSingleton
                && i.Quantity > 0
                && (!i.Singleton || i.Quantity == 1)
                && (
                    useDestinationHangar && i.LocationId == row.DestinationStation && i.FlagId == (int)InventoryFlag.Hangar
                    || i.LocationId == pilot.ActiveShipId && i.FlagId == (int)InventoryFlag.Cargo
                    || profile.Definition.Mining
                        && i.LocationId == pilot.ActiveShipId
                        && (
                            i.FlagId == (int)InventoryFlag.GeneralMiningHold
                            || i.FlagId == (int)InventoryFlag.GasHold
                            || i.FlagId == (int)InventoryFlag.IceHold
                        )
                )
            )
            .OrderBy(i => i.Id)
            .ToArray();
    }

    private static void ConsumeCargo(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        SavedMission row,
        MissionProfile profile,
        List<InventoryChange> changes,
        bool requireLocalHangar
    )
    {
        var items = Cargo(world, pilot, row, profile, requireLocalHangar);
        if (items.Sum(i => (long)i.Quantity) < profile.CargoQuantity)
        {
            throw new InvalidDataException("Deliver the required mission cargo in your ship or personal destination hangar.");
        }
        int remaining = profile.CargoQuantity;
        foreach (var item in items)
        {
            if (remaining == 0)
            {
                break;
            }
            var previous = PilotInventoryStore.Read(catalog, item);
            int amount = Math.Min(item.Quantity, remaining);
            item.Quantity -= amount;
            remaining -= amount;
            changes.Add(new(previous with { Quantity = item.Quantity }, previous));
            if (item.Quantity == 0)
            {
                world.Remove(item);
            }
        }
    }
}
