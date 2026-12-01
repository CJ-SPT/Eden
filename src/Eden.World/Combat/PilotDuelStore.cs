using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Infrastructure.Registration;
using Eden.World.Characters;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

[Injectable(InjectionType.Singleton)]
internal sealed class PilotDuelStore(WorldDatabase database, TimeProvider clock, IPilotCombatPresence presence) : IPilotDuels
{
    private sealed class Session(Guid id)
    {
        internal Guid Id { get; } = id;
        internal Offer? Outgoing { get; set; }
        internal Offer? Incoming { get; set; }
        internal List<DuelEvent> Notifications { get; } = [];
    }

    private readonly record struct Location(int SystemId, long? DockedLocationId);

    private sealed record Offer(Session Source, Session Target, long TargetId, Location Location, long Deadline, DuelEvent.Challenged Event)
    {
        internal bool Sent { get; set; }
    }

    private readonly object _gate = new();
    private readonly Dictionary<long, Session> _sessions = [];
    private long _lastExpiry;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public void Connect(long pilotId, Guid session)
    {
        lock (_gate)
        {
            if (_sessions.TryGetValue(pilotId, out var previous))
            {
                if (previous.Id == session)
                {
                    return;
                }
                RemoveOffers(previous);
            }
            _sessions[pilotId] = new(session);
        }
    }

    public void Disconnect(long pilotId, Guid session)
    {
        lock (_gate)
        {
            if (_sessions.GetValueOrDefault(pilotId) is { } selected && selected.Id == session)
            {
                RemoveOffers(selected);
                _sessions.Remove(pilotId);
            }
        }
    }

    public void CancelOffers(long pilotId, Guid session)
    {
        lock (_gate)
        {
            if (_sessions.GetValueOrDefault(pilotId) is { } selected && selected.Id == session)
            {
                RemoveOffers(selected);
            }
        }
    }

    public DuelResult Challenge(long pilotId, Guid session, DuelChallengeRequest request)
    {
        using WorldActionScope action = new(database, new(pilots: [pilotId, request.TargetId]));
        lock (_gate)
        {
            return Challenge(action.World, pilotId, session, request.TargetId);
        }
    }

    private DuelResult Challenge(WorldAction world, long pilotId, Guid session, long targetId)
    {
        if (pilotId == targetId || _sessions.GetValueOrDefault(pilotId) is not { } source || source.Id != session)
        {
            return default;
        }
        if (
            _sessions.GetValueOrDefault(targetId) is not { } target
            || world.Pilots.Find(pilotId) is not { } challenger
            || At(world, challenger.ActiveShip) is not { } location
            || At(world, world.Pilots.Find(targetId)?.ActiveShip) != location
        )
        {
            return new(DuelRejection.TargetUnavailable, targetId);
        }
        long now = Now;
        if (
            database.Catalog.SystemPolitics.GetValueOrDefault(location.SystemId).Security is not > 0
            || CrimewatchPersistence.Engagement(world, pilotId, targetId)?.ExpiresAt > now
        )
        {
            return default;
        }
        if (
            world.Set<SavedBlockedContact>().Find(targetId, pilotId) is not null
            || PilotCharacterSettingsStore.Read(world, targetId, DuelRules.AutoRejectSetting)?.Value
                is CharacterSettingValue.Text { Value: "1" }
        )
        {
            return new(DuelRejection.Blocked, targetId);
        }
        if (Active(source.Outgoing, now) is { } prior)
        {
            return new(DuelRejection.OutgoingOfferOutstanding, targetId, prior.TargetId);
        }
        if (Active(target.Incoming, now) is not null)
        {
            return new(DuelRejection.IncomingOfferOutstanding, targetId);
        }

        long deadline = checked(now + DuelRules.OfferDuration.Ticks);
        // The native response echoes expiry instead of carrying a separate offer ID.
        // Consecutive offers in the same wall-clock tick must still have distinct wire values.
        long expiry = _lastExpiry = Math.Max(deadline, checked(_lastExpiry + 1));
        int corporation = challenger.CorporationId;
        int? alliance = world.Set<SavedAllianceMember>().Find(corporation)?.AllianceId;
        DuelEvent.Challenged notice = new(pilotId, corporation, alliance, expiry);
        source.Outgoing = target.Incoming = new(source, target, targetId, location, deadline, notice);
        return default;
    }

    public DuelResult Respond(long pilotId, Guid session, DuelChallengeResponse response)
    {
        using WorldActionScope action = new(database, new(pilots: [pilotId, response.SourceId]));
        var world = action.World;
        lock (_gate)
        {
            long now = Now;
            if (
                _sessions.GetValueOrDefault(pilotId) is not { } target
                || target.Id != session
                || Active(target.Incoming, now) is not { } offer
                || offer.Event.SourceId != response.SourceId
                || offer.Event.Expiry != response.Expiry
            )
            {
                return default;
            }
            if (!response.Accept)
            {
                Remove(offer);
                offer.Source.Notifications.Add(new DuelEvent.Declined(pilotId));
                return default;
            }

            var targetShip = world.Pilots.Find(pilotId)?.ActiveShip;
            if (At(world, targetShip) != offer.Location || At(world, world.Pilots.Find(response.SourceId)?.ActiveShip) != offer.Location)
            {
                Remove(offer);
                return new(DuelRejection.AcceptanceFailed, response.SourceId);
            }
            var engagement = CrimewatchPersistence.Engagement(world, response.SourceId, pilotId);
            if (engagement?.ExpiresAt > now)
            {
                RemovePair(offer);
                return default;
            }
            Session[] audience = targetShip!.Position is null ? [] : NearbySessions(world, offer.Location.SystemId, targetShip.Id);
            engagement ??= world
                .Add(
                    new SavedEngagement
                    {
                        LowerPilotId = Math.Min(pilotId, response.SourceId),
                        HigherPilotId = Math.Max(pilotId, response.SourceId),
                    }
                )
                .Entity;
            engagement.ActiveUntil = 0;
            engagement.ExpiresAt = checked(now + CrimewatchRules.EngagementDuration.Ticks);
            action.Commit();
            RemovePair(offer);
            DuelEvent.AcceptedNearby accepted = new(response.SourceId, pilotId);
            foreach (var observer in audience)
            {
                observer.Notifications.Add(accepted);
            }
            return default;
        }
    }

    private Location? At(WorldAction world, Ship? ship)
    {
        if (ship is null)
        {
            return null;
        }
        if (ship.Position is null && ship.StructureId is long structureId)
        {
            return world.Structure(structureId) is { SystemId: var structureSystem } ? new(structureSystem, structureId) : null;
        }
        int? system = ship.Position?.SystemId ?? database.Catalog.FindStation(ship.StationId)?.SolarSystemId;
        return system is int id ? new(id, ship.Position is null ? ship.StationId : null) : null;
    }

    private Session[] NearbySessions(WorldAction world, int system, long shipId)
    {
        if (presence.FindArea(system, shipId) is not { Position: var origin })
        {
            return [];
        }
        HashSet<Session> observers = [];
        foreach (long ship in presence.NearbyShips(system, origin))
        {
            if (
                world.Ships.Find(ship) is { OwnerId: var owner }
                && _sessions.TryGetValue(owner, out var observer)
                && presence.FindArea(system, ship) is { Position: var position }
                && origin.DistanceTo(position) <= NpcEncounterDefinitions.VisibilityRange
            )
            {
                observers.Add(observer);
            }
        }
        return [.. observers];
    }

    public IReadOnlyList<DuelEvent> Drain(long pilotId, Guid session)
    {
        lock (_gate)
        {
            if (_sessions.GetValueOrDefault(pilotId) is not { } selected || selected.Id != session)
            {
                return [];
            }
            long now = Now;
            Active(selected.Outgoing, now);
            if (Active(selected.Incoming, now) is { Sent: false } offer)
            {
                selected.Notifications.Add(offer.Event);
                offer.Sent = true;
            }
            if (selected.Notifications.Count == 0)
            {
                return [];
            }
            var notifications = selected.Notifications.ToArray();
            selected.Notifications.Clear();
            return notifications;
        }
    }

    private static Offer? Active(Offer? offer, long now)
    {
        if (offer is not null && offer.Deadline <= now)
        {
            Remove(offer);
            return null;
        }
        return offer;
    }

    private static void RemoveOffers(Session selected)
    {
        Remove(selected.Outgoing);
        Remove(selected.Incoming);
    }

    private static void RemovePair(Offer offer)
    {
        Remove(offer);
        if (offer.Target.Outgoing is { } reciprocal && ReferenceEquals(reciprocal.Target, offer.Source))
        {
            Remove(reciprocal);
        }
    }

    private static void Remove(Offer? offer)
    {
        if (offer is not null)
        {
            offer.Source.Outgoing = offer.Target.Incoming = null;
        }
    }
}
