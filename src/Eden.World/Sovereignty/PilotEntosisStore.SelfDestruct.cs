using System.Text.Json;
using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Mail;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Mail;
using Eden.World.Runtime.Economy;

namespace Eden.World.Sovereignty;

internal sealed partial class PilotEntosisStore
{
    private sealed record HubCountdown(int SystemId, long HubId, long ExpiresAt);

    public void Start(long pilotId, long shipId, int systemId, long hubId) => ConfigureCountdown(pilotId, shipId, systemId, hubId, false);

    public void Abort(long pilotId, long shipId, int systemId, long hubId) => ConfigureCountdown(pilotId, shipId, systemId, hubId, true);

    private void ConfigureCountdown(long pilotId, long shipId, int system, long hubId, bool abort)
    {
        using var world = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId], systems: [system]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Find(pilotId);
        var target = world.Set<SavedStructure>().Find(hubId);
        var claim = world.Set<SavedSovereigntyClaim>().Find(system);
        if (
            pilot?.ActiveShipId != shipId
            || pilot.ActiveShip.Position is not { } position
            || position.SystemId != system
            || world.Set<ShipLoss>().Find(shipId) is not null
            || target
                is not {
                    TypeId: EntosisRules.HubTypeId,
                    State: not (StructureState.Destroyed or StructureState.Unanchored),
                    UnanchorAt: null
                }
            || target.SystemId != system
            || claim?.HubId != hubId
        )
        {
            throw new InvalidDataException("Choose a claimed sovereignty hub in your current system.");
        }
        if (
            pilot.CorporationId != claim.CorporationId
            || target.CorporationId != claim.CorporationId
            || world.Set<SavedCorporation>().Find(claim.CorporationId) is not { ClosedAt: null } corporation
            || !CorporationRoleStore.Has(world, pilotId, corporation, CorporationRole.Director)
        )
        {
            throw new InvalidDataException("Only a director of the hub's owning corporation can configure self-destruct.");
        }
        double surfaceDistance =
            new SpacePosition(position.X, position.Y, position.Z).DistanceTo(new(target.X, target.Y, target.Z))
            - (catalog.FittingType(pilot.ActiveShip.TypeId)?.Radius ?? 0)
            - (catalog.FittingType(target.TypeId)?.Radius ?? 0);
        if (!double.IsFinite(surfaceDistance) || surfaceDistance >= SovereigntyHubSelfDestructRules.ConfigurationRange)
        {
            throw new InvalidDataException("Move within configuration range of the hub.");
        }
        long now = Now;
        if (claim.SelfDestructAt <= now)
        {
            throw new InvalidDataException("The hub's self-destruct countdown has expired.");
        }
        bool running = claim.SelfDestructAt.HasValue;
        if (running == !abort)
        {
            return;
        }
        // Resolve contested ownership up to the request before applying the director's change.
        AdvanceWarfare(world, catalog, system, now);
        if (world.Set<SavedSovereigntyClaim>().Find(system)?.HubId != hubId)
        {
            world.Commit();
            throw new InvalidDataException("The sovereignty claim has ended.");
        }
        claim.SelfDestructAt = abort ? null : checked(now + SovereigntyHubSelfDestructRules.Countdown);
        AddHubDestructNotice(
            world,
            claim,
            abort ? InboxNotificationType.SovereigntySelfDestructCancelled : InboxNotificationType.SovereigntySelfDestructRequested,
            now,
            new(target.TypeId, system, pilotId, abort ? null : corporation.Name, claim.SelfDestructAt)
        );
        world.AfterCommit(() => Interlocked.Increment(ref _viewRevision));
        world.Commit();
    }

    private void CompleteSelfDestruct(WorldAction world, CatalogDbContext catalog, HubCountdown countdown)
    {
        if (
            world.Set<SavedSovereigntyClaim>().Find(countdown.SystemId) is not { } claim
            || claim.HubId != countdown.HubId
            || claim.SelfDestructAt != countdown.ExpiresAt
        )
        {
            return;
        }
        if (
            world.Set<SavedStructure>().Find(countdown.HubId)
                is not {
                    TypeId: EntosisRules.HubTypeId,
                    State: not (StructureState.Destroyed or StructureState.Unanchored),
                    UnanchorAt: null
                } hub
            || hub.CorporationId != claim.CorporationId
        )
        {
            claim.SelfDestructAt = null;
            world.AfterCommit(() => Interlocked.Increment(ref _viewRevision));
            return;
        }
        RemoveCampaignNodes(world, claim.SystemId);
        DestroyClaimedHub(world, catalog, claim.SystemId, claim.HubId, countdown.ExpiresAt);
        SovereigntyDevelopmentPersistence.ReconcileCapital(world, claim.AllianceId, countdown.ExpiresAt);
        AddHubDestructNotice(
            world,
            claim,
            InboxNotificationType.SovereigntySelfDestructFinished,
            countdown.ExpiresAt,
            new(hub.TypeId, claim.SystemId)
        );
        world.AfterCommit(() => Interlocked.Increment(ref _viewRevision));
    }

    private static void AddHubDestructNotice(
        WorldAction world,
        SavedSovereigntyClaim claim,
        InboxNotificationType type,
        long at,
        SovereigntySelfDestructContent content
    )
    {
        var corporations = world
            .Filter<SavedAllianceMember>(row => row.AllianceId == claim.AllianceId)
            .Select(row => row.CorporationId)
            .ToArray();
        string message = JsonSerializer.Serialize(content);
        foreach (var member in world.Filter<Pilot>(pilot => Enumerable.Contains(corporations, pilot.CorporationId)))
        {
            world.Add(
                new SavedInboxNotification
                {
                    Type = type,
                    SenderId = claim.CorporationId,
                    ReceiverId = member.Id,
                    Created = at,
                    AllianceId = claim.AllianceId,
                    Message = message,
                }
            );
        }
        PilotInboxStore.PublishResident(world);
    }
}
