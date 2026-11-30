using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Mail;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.FactionWarfare;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Corporations;

[Injectable]
internal sealed partial class CorporationMembershipStore(WorldDatabase database, TimeProvider clock) : ICorporationMembership
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public IReadOnlyList<CorporationApplication> Applications(
        long pilotId,
        bool forCorporation,
        CorporationApplicationView view = CorporationApplicationView.All
    )
    {
        long cutoff = clock.GetUtcNow().UtcDateTime.AddMonths(-CorporationMembershipRules.RecentApplicationMonths).ToFileTimeUtc();
        return WorldActionScope.Inspect<IReadOnlyList<CorporationApplication>>(
            database,
            world =>
            {
                var pilot = Pilot(world, pilotId);
                var corporation = world.Set<SavedCorporation>().Find(pilot.CorporationId);
                if (
                    forCorporation
                    && (corporation is null || !CorporationRoleStore.Has(world, pilotId, corporation, CorporationRole.PersonnelManager))
                )
                {
                    throw new InvalidDataException("Personnel management is required to review corporation applications.");
                }
                return world
                    .Set<SavedCorporationApplication>()
                    .Where(a => forCorporation ? a.CorporationId == pilot.CorporationId : a.PilotId == pilotId)
                    .OrderByDescending(a => a.Id)
                    .AsEnumerable()
                    .Where(a =>
                        view == CorporationApplicationView.All
                        || (view == CorporationApplicationView.Older)
                            == (a.UpdatedAt < cutoff && CorporationMembershipRules.Closed(a.Status))
                    )
                    .Select(a => a.Snapshot())
                    .ToArray();
            }
        );
    }

    public CorporationApplication Apply(long pilotId, int corporationId, string text)
    {
        CorporationMembershipRules.CheckText(text);
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        var world = transaction.World;
        var pilot = Pilot(world, pilotId);
        var corporation = Corporation(world, corporationId);
        long now = Now;
        var application = SubmitApplication(world, pilot, corporation, text, now);
        var submitted = application.Snapshot();
        OfferToPlayer(world, corporation, pilot, application, now);
        transaction.Commit();
        return submitted;
    }

    internal static SavedCorporationApplication SubmitApplication(
        WorldAction world,
        Pilot pilot,
        SavedCorporation corporation,
        string text,
        long now
    )
    {
        CheckJoin(world, pilot, corporation, now);
        if (!corporation.Snapshot(0).Details.ApplicationsEnabled)
        {
            throw new InvalidDataException("This corporation is not accepting applications.");
        }
        if (
            world
                .Set<SavedCorporationApplication>()
                .Where(a => a.PilotId == pilot.Id && a.CorporationId == corporation.Id)
                .AsEnumerable()
                .Any(a => !CorporationMembershipRules.Closed(a.Status))
        )
        {
            throw new InvalidDataException("You already have an active application to this corporation.");
        }
        var application = world
            .Add(
                new SavedCorporationApplication
                {
                    PilotId = pilot.Id,
                    CorporationId = corporation.Id,
                    Text = text,
                    Status = CorporationApplicationStatus.Applied,
                    AppliedAt = now,
                    UpdatedAt = now,
                }
            )
            .Entity;
        world.SaveChanges();
        NotifyApplication(world, application);
        return application;
    }

    public CorporationApplication Invite(long actorId, long pilotId)
    {
        var resident =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation invitations require an active resident world.");
        using var world = resident.Economy.Begin(TransactionParticipants.None);
        var actor = Pilot(world, actorId);
        var corporation = Corporation(world, actor.CorporationId);
        if (!CorporationRoleStore.Has(world, actorId, corporation, CorporationRole.PersonnelManager))
        {
            throw new InvalidDataException("Personnel management is required to invite corporation members.");
        }
        var pilot = Pilot(world, pilotId);
        var application = SubmitInvitation(world, pilot, corporation, actor.Id, Now);
        world.Commit();
        return application.Snapshot();
    }

    internal static SavedCorporationApplication SubmitInvitation(
        WorldAction world,
        Pilot pilot,
        SavedCorporation corporation,
        long inviter,
        long now
    )
    {
        CheckJoin(world, pilot, corporation, now);
        var application = world
            .Filter<SavedCorporationApplication>(a => a.PilotId == pilot.Id)
            .SingleOrDefault(a => a.CorporationId == corporation.Id && !CorporationMembershipRules.Closed(a.Status));
        if (application?.Status is CorporationApplicationStatus.Invited or CorporationApplicationStatus.Offered)
        {
            return application;
        }
        if (application is null)
        {
            application = world
                .Add(
                    new SavedCorporationApplication
                    {
                        PilotId = pilot.Id,
                        CorporationId = corporation.Id,
                        Status = CorporationApplicationStatus.Invited,
                        AppliedAt = now,
                        UpdatedAt = now,
                    }
                )
                .Entity;
        }
        else
        {
            CorporationMembershipRules.CheckTransition(application.Status, CorporationApplicationStatus.Offered, false, true);
            application.Status = CorporationApplicationStatus.Offered;
            application.UpdatedAt = now;
        }
        world.SaveChanges();
        NotifyApplication(world, application, inviter);
        return application;
    }

    public CorporationApplication Update(long actorId, CorporationApplicationUpdate update)
    {
        CorporationMembershipRules.CheckText(update.Text);
        CorporationMembershipRules.CheckText(update.Response);
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        var world = transaction.World;
        var actor = Pilot(world, actorId);
        var application =
            world.Set<SavedCorporationApplication>().Find(update.Id) ?? throw new InvalidDataException("Unknown corporation application.");
        if (
            application.PilotId != update.PilotId
            || application.CorporationId != update.CorporationId
            || update.AppliedAt.HasValue && update.AppliedAt != application.AppliedAt
        )
        {
            throw new InvalidDataException("The corporation application identifiers changed.");
        }
        var corporation = Corporation(world, application.CorporationId);
        bool applicant = actorId == application.PilotId;
        var pilot = Pilot(world, application.PilotId);
        if (applicant)
        {
            application.Text = update.Text;
        }
        long now = Now;
        ChangeApplication(world, applicant ? pilot.Id : actor.Id, pilot, corporation, application, update.Status, update.Response, now);
        OfferToPlayer(world, corporation, pilot, application, now);
        transaction.Commit();
        if (update.Status == CorporationApplicationStatus.Joined)
        {
            database.NotifyAccessGroupsChanged();
        }
        return application.Snapshot();
    }

    internal static void ChangeApplication(
        WorldAction world,
        long actor,
        Pilot pilot,
        SavedCorporation corporation,
        SavedCorporationApplication application,
        CorporationApplicationStatus status,
        string response,
        long now
    )
    {
        CorporationMembershipRules.CheckTransition(
            application.Status,
            status,
            actor == pilot.Id,
            CorporationRoleStore.Has(world, actor, corporation, CorporationRole.PersonnelManager)
        );
        if (status is CorporationApplicationStatus.Joined or CorporationApplicationStatus.Offered)
        {
            CheckJoin(world, pilot, corporation, now);
        }
        if (status == CorporationApplicationStatus.Joined)
        {
            if (
                world.Set<SavedCorporation>().Find(pilot.CorporationId) is { ClosedAt: null }
                && Permission(world, pilot.Id, pilot.Id, now) is { Allowed: false } departure
            )
            {
                throw new InvalidDataException(departure.Reason);
            }
            Move(world, pilot, corporation.Id, now);
            DeliverWelcomeMail(world, pilot.Id, corporation, now);
        }
        application.Status = status;
        application.UpdatedAt = now;
        application.Response = response;
        NotifyApplication(world, application);
        if (status == CorporationApplicationStatus.Joined)
        {
            WithdrawOtherApplications(world, pilot.Id, application.Id, now);
        }
        world.SaveChanges();
        if (status == CorporationApplicationStatus.Joined)
        {
            Eden.World.Bookmarks.PilotBookmarksStore.PruneUnavailableConnections(world, pilot.Id);
            world.SaveChanges();
        }
    }

    public CorporationLeavePermission CanRemove(long actorId, long pilotId)
    {
        return Resident.Economy.Inspect(world => Permission(world, actorId, pilotId, Now));
    }

    public void Remove(long actorId, long pilotId)
    {
        using var world = Resident.Economy.Begin(TransactionParticipants.None);
        var permission = Permission(world, actorId, pilotId, Now);
        if (!permission.Allowed)
        {
            throw new InvalidDataException(permission.Reason);
        }
        var pilot = Pilot(world, pilotId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        bool departed;
        if (Eden.Gameplay.FactionWarfare.MilitiaRules.CorporationFaction(pilot.CorporationId) is not null)
        {
            Eden.World.FactionWarfare.MilitiaEnlistmentStore.LeaveNpcMilitia(world, catalog, pilot, Now);
            departed = true;
        }
        else
        {
            departed = RequestRemoval(world, catalog, actorId, pilot, Now);
        }
        world.Commit();
        if (departed)
        {
            database.NotifyAccessGroupsChanged();
        }
    }

    internal static int OriginalCorporation(WorldAction world, CatalogDbContext catalog, long pilotId)
    {
        var history = world
            .Set<SavedCorporationEmployment>()
            .Where(e => e.PilotId == pilotId)
            .OrderBy(e => e.Id)
            .Select(e => e.CorporationId)
            .ToArray();
        int destination = history.FirstOrDefault(id => catalog.NpcCorporationName(id) is not null);
        if (destination == 0)
        {
            throw new InvalidDataException("No original NPC corporation is recorded for this pilot.");
        }
        return destination;
    }

    internal static CorporationLeavePermission Permission(WorldAction world, long actorId, long pilotId, long now)
    {
        var actor = Pilot(world, actorId);
        var pilot = Pilot(world, pilotId);
        if (Eden.Gameplay.FactionWarfare.MilitiaRules.CorporationFaction(pilot.CorporationId) is not null)
        {
            return actorId == pilotId ? new(true, "") : new(false, "Only the enrolled pilot may retire from this militia.");
        }
        var corporation = world.Set<SavedCorporation>().Find(pilot.CorporationId);
        if (
            corporation is null
            || actor.CorporationId != pilot.CorporationId
            || actorId != pilotId && !CorporationRoleStore.Has(world, actorId, corporation, CorporationRole.PersonnelManager)
        )
        {
            return new(false, "Only members may leave, and personnel management is required to remove another member.");
        }
        if (corporation.CeoId == pilotId)
        {
            return new(false, "The CEO must transfer ownership before leaving.");
        }
        if (actorId != pilotId && ProtectedShareholder(world, corporation.Id, pilotId))
        {
            return new(false, "This shareholder can only be expelled by a successful corporation vote.");
        }
        var access = CorporationRoleStore.Effective(world, pilotId, corporation);
        if (access.Roles.HasAuthority)
        {
            return new(false, "Remove corporation roles and titles before leaving or removing this member.", "CrpCantQuitNotInStasis");
        }
        if (access.RolesRemovedAt is long removed && now < removed + CorporationRoleRules.RemovalDelay.Ticks)
        {
            return new(false, "Wait 24 hours after the last corporation role was removed.");
        }
        return new(true, "");
    }

    internal static void Move(WorldAction world, Pilot pilot, int corporationId, long now)
    {
        MilitiaOrganizationStore.RequireCorporateAdmission(world, pilot, corporationId);
        MilitiaOrganizationStore.ClearMemberWarning(world, pilot.Id);
        if (world.Set<SavedCorporationWalletSelection>().Find(pilot.Id) is { } selection)
        {
            world.Remove(selection);
        }
        if (world.Set<SavedCorporationMemberAccess>().Find(pilot.Id) is { } access)
        {
            world.Remove(access);
        }
        int previous = pilot.CorporationId;
        var (oldCount, newCount, recipients) = world.MembershipChangeAudience(previous, corporationId);
        if (!world.Set<SavedCorporationEmployment>().Any(e => e.PilotId == pilot.Id))
        {
            world.Add(
                new SavedCorporationEmployment
                {
                    PilotId = pilot.Id,
                    CorporationId = previous,
                    StartedAt = pilot.CreatedAt,
                }
            );
        }
        pilot.CorporationId = corporationId;
        long age = now - pilot.CreatedAt;
        if (
            previous != corporationId
            && age is >= 0 and < HomeStationRules.NewPilotRemoteResetTicks
            && world.Set<SavedHomeStation>().Find(pilot.Id) is { NextRemoteChange: not null } home
        )
        {
            home.NextRemoteChange = null;
        }
        world.Add(
            new SavedCorporationEmployment
            {
                PilotId = pilot.Id,
                CorporationId = corporationId,
                StartedAt = now,
            }
        );
        if (recipients.Count != 0)
        {
            var change = new CorporationMemberChange(pilot.Id, previous, corporationId, oldCount - 1, newCount + 1, now);
            string json = JsonSerializer.Serialize(change);
            foreach (long recipient in recipients)
            {
                world.Add(new SavedCorporationChange { PilotId = recipient, MembershipJson = json });
            }
        }
    }

    internal static bool ProtectedShareholder(WorldAction world, int corporationId, long pilotId)
    {
        long shares = world.Set<SavedCorporationShareHolding>().Find(corporationId, pilotId)?.Shares ?? 0;
        long issued = world.Set<SavedCorporationShareIssue>().Find(corporationId)?.Shares ?? 0;
        int holders = world.Set<SavedCorporationShareHolding>().Count(row => row.CorporationId == corporationId && row.Shares > 0);
        return CorporationVotingRules.RequiresExpulsionVote(shares, issued, holders);
    }

    private static void DeliverWelcomeMail(WorldAction world, long pilotId, SavedCorporation joined, long now)
    {
        var welcome = joined.Snapshot(0).Details.Communications?.WelcomeMail;
        string body = welcome?.Body ?? "";
        long sender = welcome?.EditorId is long editor && world.PilotExists(editor) ? editor : joined.CeoId;
        if (string.IsNullOrWhiteSpace(body))
        {
            body = $"Welcome to {joined.Name}.";
        }
        PilotMailStore.Deliver(
            world,
            new(sender, sender, new MailDraft([pilotId], $"Welcome to {joined.Name}", body, null, null), [pilotId], now, Automated: true),
            Guid.Empty
        );
    }

    internal static void WithdrawOtherApplications(WorldAction world, long pilotId, long? keepId, long now)
    {
        foreach (
            var other in world
                .Set<SavedCorporationApplication>()
                .Where(a => a.PilotId == pilotId && (keepId == null || a.Id != keepId))
                .AsEnumerable()
                .Where(a => !CorporationMembershipRules.Closed(a.Status))
        )
        {
            other.Status = CorporationApplicationStatus.Withdrawn;
            other.UpdatedAt = now;
            NotifyApplication(world, other);
        }
    }

    private static void CheckJoin(WorldAction world, Pilot pilot, SavedCorporation corporation, long now)
    {
        CorporationMembershipRules.CheckJoin(
            pilot.CorporationId == corporation.Id,
            world.Set<SavedCorporation>().Any(c => c.CeoId == pilot.Id && c.ClosedAt == null),
            world.Pilots.Count(p => p.CorporationId == corporation.Id),
            corporation.MemberLimit
        );
        if (CorporationWarStore.PreventsRejoining(world, pilot.Id, corporation.Id, now))
        {
            throw new InvalidDataException("Wait seven days after leaving the corporation or until its war ends before rejoining.");
        }
        MilitiaOrganizationStore.RequireCorporateAdmission(world, pilot, corporation.Id);
    }

    private static Pilot Pilot(WorldAction world, long id) => world.Pilots.Find(id) ?? throw new InvalidDataException("Unknown pilot.");

    private static SavedCorporation Corporation(WorldAction world, int id) =>
        world.Set<SavedCorporation>().Find(id) is { ClosedAt: null } corporation
            ? corporation
            : throw new InvalidDataException("Unknown or closed player corporation.");

    internal static void NotifyApplication(WorldAction world, SavedCorporationApplication application, long? inviter = null)
    {
        var corporation = Corporation(world, application.CorporationId);
        string json = JsonSerializer.Serialize(application.Snapshot());
        var recruiters = world
            .Pilots.Where(p => p.CorporationId == corporation.Id)
            .Select(p => p.Id)
            .ToArray()
            .Where(id => CorporationRoleStore.Has(world, id, corporation, CorporationRole.PersonnelManager))
            .ToArray();
        foreach (long recipient in recruiters.Append(application.PilotId).Distinct())
        {
            world.Add(new SavedCorporationChange { PilotId = recipient, ApplicationJson = json });
        }
        PublishRecruitmentInbox(world, application, recruiters, inviter);
    }

    public long Head(long pilotId)
    {
        return WorldActionScope.Inspect<long>(
            database,
            world =>
            {
                return world.Set<SavedCorporationChange>().Where(c => c.PilotId == pilotId).Max(c => (long?)c.Id) ?? 0;
            }
        );
    }

    public IReadOnlyList<CorporationChange> Changes(long pilotId, long after)
    {
        if (LiveReadModels.Find(database.Path) is { } resident && !resident.HasCorporationChanges(pilotId, after))
        {
            return [];
        }
        return WorldActionScope.Inspect<IReadOnlyList<CorporationChange>>(
            database,
            world =>
            {
                return world
                    .Set<SavedCorporationChange>()
                    .Where(c => c.PilotId == pilotId && c.Id > after)
                    .OrderBy(c => c.Id)
                    .Take(CorporationMembershipRules.ChangePageSize)
                    .AsEnumerable()
                    .Select(c => c.Snapshot())
                    .ToArray();
            }
        );
    }
}
