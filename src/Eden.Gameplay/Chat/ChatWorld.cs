using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;

namespace Eden.Gameplay.Chat;

// The host serializes operations and delivers the resulting immutable events.
// No network callback runs while these membership rules are being evaluated.
public sealed partial class ChatWorld(
    long roomSeed = 0,
    TimeProvider? clock = null,
    IChatPilotDirectory? pilotDirectory = null,
    ChatWordPolicy? wordPolicy = null,
    IResourceWarsExpeditions? resourceWars = null
)
{
    private readonly Dictionary<Guid, ChatPilot> _sessions = [];
    private readonly Dictionary<Guid, Guid> _connections = [];
    private readonly Dictionary<ChatRoom, HashSet<Guid>> _members = [];
    private readonly Dictionary<ChatRoom, HashSet<Guid>> _speakers = [];
    private readonly Dictionary<ChatRoom, ChatRoomInfo> _rooms = [];
    private readonly Dictionary<ChatRoom, HashSet<long>> _privateAccess = [];
    private readonly Dictionary<Guid, Queue<long>> _sentAt = [];
    private readonly Dictionary<Guid, PendingMessage> _pendingMessages = [];
    private readonly Dictionary<ChatRoom, HashSet<PendingInvitation>> _pendingInvitations = [];
    private long _nextRoom = roomSeed;
    private long? _resourceWarsRoom;

    private sealed record PendingMessage(ChatRoom Room, string Text, string Id, long QueuedAt);

    private readonly record struct PendingInvitation(Guid Inviter, Guid Invitee);

    public ChatPilot? Pilot(Guid session) => _sessions.GetValueOrDefault(session);

    private readonly Dictionary<long, ChatPilot> _capsuleers = [];

    public bool HasHumanPilots => _sessions.Count > 0;

    public ChatPilot? OnlinePilot(long id) => _sessions.Values.FirstOrDefault(p => p.Id == id) ?? _capsuleers.GetValueOrDefault(id);

    private IEnumerable<ChatPilot> LocalCapsuleers(ChatRoom room) =>
        room.Kind == ChatRoomKind.Local ? _capsuleers.Values.Where(p => p.SystemId == room.Id && p.LocalKind == room.Kind) : [];

    public IReadOnlyList<ChatDelivery> UpdateCapsuleer(ChatPilot pilot) => UpdateCapsuleers([pilot]);

    public IReadOnlyList<ChatDelivery> UpdateCapsuleers(IReadOnlyList<ChatPilot> pilots)
    {
        List<ChatDelivery> events = [];
        HashSet<ChatRoom> changed = [];
        foreach (var pilot in pilots)
        {
            var previous = _capsuleers.GetValueOrDefault(pilot.Id);
            if (previous == pilot)
            {
                continue;
            }
            _capsuleers[pilot.Id] = pilot;
            if (previous is not null)
            {
                Notify(previous, false);
            }
            Notify(pilot, true);
        }
        foreach (var room in changed.OrderBy(room => room.Id))
        {
            var connections = _members[room];
            if (connections.Count == 0)
            {
                continue;
            }
            // Ordinary Local has one shared roster. /viking supplies native user data
            // and participant roles together without a burst of arrival messages.
            ChatEvent.Roster roster = new(room, Members(connections.First(), room));
            foreach (var connection in connections)
            {
                events.Add(new(connection, roster));
            }
        }
        return events;

        void Notify(ChatPilot member, bool available)
        {
            var room = new ChatRoom(member.LocalKind, member.SystemId);
            if (room.Kind == ChatRoomKind.Local && _members.TryGetValue(room, out var connections))
            {
                changed.Add(room);
                if (!available)
                {
                    // The native snapshot adds members; explicit leaves remove old ones.
                    events.AddRange(
                        connections.Select(connection => new ChatDelivery(connection, new ChatEvent.Presence(room, member, false)))
                    );
                }
            }
        }
    }

    public ChatPilot? ConnectedPilot(Guid connection) => _connections.TryGetValue(connection, out var session) ? Pilot(session) : null;

    public IReadOnlyList<ChatDelivery> UpdateFleet(Guid connection, long? fleet)
    {
        return _connections.TryGetValue(connection, out var session) && Pilot(session) is { } pilot
            ? Update(session, pilot with { FleetId = fleet })
            : [];
    }

    public IReadOnlyList<ChatDelivery> UpdateAlliance(Guid connection, int? alliance) =>
        _connections.TryGetValue(connection, out var session) && Pilot(session) is { } pilot
            ? Update(session, pilot with { AllianceId = alliance })
            : [];

    public Guid[] RoomConnections(ChatRoom room) => _members.TryGetValue(room, out var connections) ? connections.ToArray() : [];

    public bool InPrivateConversation(Guid session, ChatRoom room, long target)
    {
        if (room.Kind != ChatRoomKind.Private || Pilot(session) is not { } pilot || target == pilot.Id)
        {
            return false;
        }
        var occupants = RoomConnections(room);
        return occupants.Any(connection => _connections.GetValueOrDefault(connection) == session)
            && occupants.Any(connection => ConnectedPilot(connection)?.Id == target);
    }

    public IReadOnlyList<ChatDelivery> UpdateMilitia(Guid connection, MilitiaFaction? faction) =>
        _connections.TryGetValue(connection, out var session) && Pilot(session) is { } pilot
            ? Update(session, pilot with { WarFaction = faction })
            : [];

    public IReadOnlyList<ChatDelivery> Update(Guid session, ChatPilot? pilot)
    {
        List<ChatDelivery> events = [];
        List<Guid> localTransfers = [];
        if (_sessions.GetValueOrDefault(session) == pilot)
        {
            return events;
        }
        foreach (var connection in _connections.Where(c => c.Value == session).Select(c => c.Key).ToArray())
        {
            if (_pendingMessages.TryGetValue(connection, out var pending) && (pilot is null || !Eligible(pilot, pending.Room)))
            {
                _pendingMessages.Remove(connection);
            }
            if (pilot is null || _sessions[session].Id != pilot.Id)
            {
                events.AddRange(Disconnect(connection));
                events.Add(new(connection, new ChatEvent.Closed()));
                continue;
            }
            foreach (var room in _members.Where(m => m.Value.Contains(connection) && !Eligible(pilot, m.Key)).Select(m => m.Key).ToArray())
            {
                if (room.Kind is ChatRoomKind.Local or ChatRoomKind.Wormhole or ChatRoomKind.Triglavian)
                {
                    localTransfers.Add(connection);
                }
                events.AddRange(Leave(connection, room));
            }
        }
        if (pilot is null)
        {
            _sessions.Remove(session);
        }
        else
        {
            _sessions[session] = pilot;
            // The native session-change callback leaves old Local, but does not
            // join its replacement. Transfer the existing membership after the
            // authoritative pilot update so presence and roster use the destination.
            foreach (var connection in localTransfers)
            {
                events.AddRange(Join(connection, new(pilot.LocalKind, pilot.SystemId), null));
            }
        }
        return events;
    }

    public IReadOnlyList<ChatDelivery> Connect(Guid session, Guid connection)
    {
        if (!_sessions.ContainsKey(session))
        {
            throw new InvalidDataException("Select a pilot before connecting to chat.");
        }
        List<ChatDelivery> events = [];
        foreach (var old in _connections.Where(c => c.Value == session).Select(c => c.Key).ToArray())
        {
            events.AddRange(Disconnect(old));
            events.Add(new(old, new ChatEvent.Closed()));
        }
        _connections.Add(connection, session);
        return events;
    }

    public IReadOnlyList<ChatRoom> SystemChannels(Guid session)
    {
        var pilot = Pilot(session) ?? throw new InvalidDataException("Select a pilot before joining chat.");
        List<ChatRoom> rooms = [new(pilot.LocalKind, pilot.SystemId), new(ChatRoomKind.Corporation, pilot.CorporationId)];
        if (pilot.AllianceId is int alliance)
        {
            rooms.Add(new(ChatRoomKind.Alliance, alliance));
        }
        if (pilot.WarFaction is { } faction)
        {
            rooms.Add(new(ChatRoomKind.Militia, (int)faction));
        }
        if (pilot.FleetId is { } fleet)
        {
            rooms.Add(new(ChatRoomKind.Fleet, fleet));
        }
        return rooms;
    }

    public ChatRoom CreatePrivate(Guid session, long target)
    {
        var pilot = Pilot(session) ?? throw new InvalidDataException("Select a pilot before creating chat.");
        CheckRoomLimit(pilot.Id);
        if (target == pilot.Id || !_sessions.Values.Any(p => p.Id == target))
        {
            throw new InvalidDataException("Choose another online pilot for a private conversation.");
        }
        ChatRoom room = new(ChatRoomKind.Private, ++_nextRoom);
        _rooms.Add(room, new(room, "Private chat", pilot.Id));
        _privateAccess.Add(room, [pilot.Id, target]);
        return room;
    }

    public ChatRoom CreatePublic(Guid session, string name)
    {
        var pilot = Pilot(session) ?? throw new InvalidDataException("Select a pilot before creating chat.");
        CheckRoomLimit(pilot.Id);
        name = PlayerChatRoomRules.Name(name);
        RequirePlayerRoomName(name);
        ChatRoom room = new(ChatRoomKind.Player, ++_nextRoom);
        RestorePlayerRoom(new(room, pilot.Id, name));
        return room;
    }

    public void CheckRoomLimit(long pilotId)
    {
        if (
            _rooms.Values.Count(room => room.OwnerId == pilotId) + _playerRooms.Values.Count(room => room.OwnerId == pilotId)
            >= ChatRules.MaximumCreatedRooms
        )
        {
            throw new InvalidDataException("Too many created channels.");
        }
    }

    public void AllowPrivate(Guid session, ChatRoom room, long target)
    {
        var pilot = Pilot(session);
        if (
            pilot is null
            || !_rooms.TryGetValue(room, out var info)
            || info.OwnerId != pilot.Id
            || !_privateAccess.TryGetValue(room, out var allowed)
        )
        {
            throw new InvalidDataException("Only the private channel's creator can invite pilots.");
        }
        if (!_sessions.Values.Any(p => p.Id == target))
        {
            throw new InvalidDataException("This pilot is not online.");
        }
        allowed.Add(target);
    }

    private bool Eligible(ChatPilot pilot, ChatRoom room) =>
        room.Kind switch
        {
            ChatRoomKind.Local or ChatRoomKind.Wormhole or ChatRoomKind.Triglavian => room.Id == pilot.SystemId
                && room.Kind == pilot.LocalKind,
            ChatRoomKind.Corporation => room.Id == pilot.CorporationId,
            ChatRoomKind.Alliance => room.Id == pilot.AllianceId,
            ChatRoomKind.Militia => room.Id == (int?)pilot.WarFaction,
            ChatRoomKind.Fleet => room.Id == pilot.FleetId,
            ChatRoomKind.Private => _privateAccess.TryGetValue(room, out var allowed) && allowed.Contains(pilot.Id),
            ChatRoomKind.Player => AllowPlayerAccess(pilot, room),
            ChatRoomKind.Help => HelpChatChannels.Info(room) is not null,
            ChatRoomKind.ResourceWars => _resourceWarsRoom == room.Id
                && resourceWars?.CanChat(pilot.Id, pilot.ConnectionId, pilot.SystemId, room.Id) == true,
            _ => false,
        };

    public (ChatRoom Room, IReadOnlyList<ChatDelivery> Deliveries) EnsureResourceWars(Guid session, long instanceId)
    {
        if (Pilot(session) is not { } pilot || resourceWars?.CanChat(pilot.Id, pilot.ConnectionId, pilot.SystemId, instanceId) != true)
        {
            throw new InvalidDataException("Enter the active expedition to use its channel.");
        }
        var previous = _resourceWarsRoom;
        _resourceWarsRoom = instanceId;
        return (
            new(ChatRoomKind.ResourceWars, instanceId),
            previous is long id ? PruneResourceWars(new(ChatRoomKind.ResourceWars, id)) : []
        );
    }

    public IReadOnlyList<ChatDelivery> PruneResourceWars(ChatRoom room) =>
        room.Kind == ChatRoomKind.ResourceWars && _members.TryGetValue(room, out var members)
            ? members
                .Where(connection => ConnectedPilot(connection) is not { } pilot || !Eligible(pilot, room))
                .ToArray()
                .SelectMany(connection => Leave(connection, room))
                .ToArray()
            : [];

    private ChatPilot RequireMember(Guid connection, ChatRoom room)
    {
        var pilot = ConnectedPilot(connection);
        if (pilot is null || !Eligible(pilot, room) || !_members.TryGetValue(room, out var members) || !members.Contains(connection))
        {
            throw new InvalidDataException("Join an authorized channel before using it.");
        }
        return pilot;
    }

    public IReadOnlyList<ChatDelivery> Join(
        Guid connection,
        ChatRoom room,
        string? correlationId,
        long now = 0,
        bool passwordVerified = false
    )
    {
        var pilot = ConnectedPilot(connection) ?? throw new InvalidDataException("Chat is not authenticated.");
        if (!Eligible(pilot, room))
        {
            if (PlayerRoom(room) is not null)
            {
                throw new ChatRoomAccessException();
            }
            throw new InvalidDataException("This pilot cannot join that channel.");
        }
        bool joined = _members.TryGetValue(room, out var members) && members.Contains(connection);
        if (!passwordVerified && !joined && PlayerRoomPassword(connection, room) is not null)
        {
            throw new ChatRoomPasswordException();
        }
        if (!joined && _members.Count(m => m.Value.Contains(connection)) >= ChatRules.MaximumJoinedRooms)
        {
            throw new InvalidDataException("Too many joined channels.");
        }
        // The native client completes its join/window switch on this acknowledgement.
        // Deliver the roster afterwards, including on retries that repair a cleared UI.
        List<ChatDelivery> events = room.Kind == ChatRoomKind.Player ? [.. ReconcilePlayerOccupants(room)] : [];
        if (!_members.TryGetValue(room, out members))
        {
            members = [];
            _members.Add(room, members);
        }
        events.Add(new(connection, OccupantPresence(room, pilot, true), correlationId));
        members.Add(connection);
        if (!joined)
        {
            RemoveInvitations(room, pending => ConnectedPilot(pending.Invitee)?.Id == pilot.Id);
        }
        var visible = members
            .Where(member => !ChatRules.Delayed(room) || _speakers.GetValueOrDefault(room)?.Contains(member) == true)
            .Select(member => ConnectedPilot(member)!)
            .Concat(LocalCapsuleers(room))
            .OrderBy(member => member.Id)
            .ToArray();
        if (room.Kind is ChatRoomKind.Local or ChatRoomKind.Wormhole or ChatRoomKind.Triglavian)
        {
            // Delayed Local ignores self-presence. Even an empty roster switches
            // its window to the destination without revealing silent pilots.
            events.Add(new(connection, new ChatEvent.Roster(room, visible)));
        }
        else
        {
            events.AddRange(
                visible
                    .Where(member => member.Id != pilot.Id)
                    .Select(member => new ChatDelivery(connection, OccupantPresence(room, member, true)))
            );
        }
        if (!joined && !ChatRules.Delayed(room))
        {
            events.AddRange(
                members
                    .Where(member => member != connection)
                    .Select(member => new ChatDelivery(member, OccupantPresence(room, pilot, true)))
            );
        }
        if (_pendingMessages.TryGetValue(connection, out var pending) && pending.Room == room)
        {
            _pendingMessages.Remove(connection);
            if (now - pending.QueuedAt < ChatRules.PendingMessageLifetime.Ticks && StaffMute(room, pilot.Id) is null)
            {
                events.AddRange(Broadcast(connection, room, pending.Text, pending.Id));
            }
        }
        return events;
    }

    public IReadOnlyList<ChatDelivery> Leave(Guid connection, ChatRoom room, bool disconnecting = false)
    {
        if (_pendingMessages.TryGetValue(connection, out var pending) && pending.Room == room)
        {
            _pendingMessages.Remove(connection);
        }
        if (!_members.TryGetValue(room, out var members) || !members.Contains(connection))
        {
            return [];
        }
        var pilot = ConnectedPilot(connection)!;
        bool visible = !ChatRules.Delayed(room) || _speakers.GetValueOrDefault(room)?.Contains(connection) == true;
        var events = members
            .Where(member => visible || member == connection)
            .Select(member => new ChatDelivery(member, OccupantPresence(room, pilot, false)))
            .ToArray();
        members.Remove(connection);
        _speakers.GetValueOrDefault(room)?.Remove(connection);
        RemoveInvitations(room, pending => pending.Inviter == connection);
        if (members.Count == 0)
        {
            _members.Remove(room);
            _speakers.Remove(room);
            if (room.Kind == ChatRoomKind.Private && !disconnecting)
            {
                _rooms.Remove(room);
                _privateAccess.Remove(room);
            }
        }
        return events;
    }

    public IReadOnlyList<ChatDelivery> Disconnect(Guid connection)
    {
        List<ChatDelivery> events = [];
        foreach (var room in _members.Where(m => m.Value.Contains(connection)).Select(m => m.Key).ToArray())
        {
            events.AddRange(Leave(connection, room, disconnecting: true));
        }
        foreach (var room in _pendingInvitations.Keys.ToArray())
        {
            RemoveInvitations(room, pending => pending.Invitee == connection);
        }
        _connections.Remove(connection);
        _sentAt.Remove(connection);
        _pendingMessages.Remove(connection);
        return events;
    }

    public IReadOnlyList<ChatDelivery> Send(Guid connection, ChatRoom room, string text, string id, long now)
    {
        ChatRules.CheckMessage(text);
        RequireStaffVoice(room, ConnectedPilot(connection));
        if (wordPolicy?.Allows(ChatWordPolicyKind.Text, text) == false)
        {
            throw new InvalidDataException("This message contains a term blocked by the chat word policy.");
        }
        if (!_members.TryGetValue(room, out var members) || !members.Contains(connection))
        {
            var selected = ConnectedPilot(connection);
            bool systemRoom =
                room.Kind
                is ChatRoomKind.Local
                    or ChatRoomKind.Wormhole
                    or ChatRoomKind.Triglavian
                    or ChatRoomKind.Corporation
                    or ChatRoomKind.Alliance
                    or ChatRoomKind.Militia;
            if (selected is null || !systemRoom || !Eligible(selected, room))
            {
                throw new InvalidDataException("Join an authorized channel before using it.");
            }
            if (
                _pendingMessages.TryGetValue(connection, out var pending)
                && now - pending.QueuedAt < ChatRules.PendingMessageLifetime.Ticks
            )
            {
                throw new InvalidDataException("Wait for the initial channel join before sending another message.");
            }
            CheckSendRate(connection, now);
            _pendingMessages[connection] = new(room, text, id, now);
            return [];
        }
        var sender = RequireMember(connection, room);
        if (room.Kind == ChatRoomKind.Player && PlayerRole(room, sender) == ChatRoomRole.Visitor)
        {
            throw new InvalidDataException("You do not have voice in this channel.");
        }
        CheckSendRate(connection, now);
        if (room.Kind == ChatRoomKind.Player)
        {
            return [.. ReconcilePlayerOccupants(room), .. RefreshExpiredMute(room, sender), .. Broadcast(connection, room, text, id)];
        }
        return Broadcast(connection, room, text, id);
    }

    private void CheckSendRate(Guid connection, long now)
    {
        if (!_sentAt.TryGetValue(connection, out var times))
        {
            times = [];
            _sentAt.Add(connection, times);
        }
        while (times.TryPeek(out long first) && now - first >= TimeSpan.TicksPerSecond)
        {
            times.Dequeue();
        }
        if (times.Count >= ChatRules.MessagesPerSecond)
        {
            throw new InvalidDataException("Chat messages are being sent too quickly.");
        }
        times.Enqueue(now);
    }

    private IReadOnlyList<ChatDelivery> Broadcast(Guid connection, ChatRoom room, string text, string id)
    {
        var pilot = RequireMember(connection, room);
        List<ChatDelivery> events = [];
        if (ChatRules.Delayed(room))
        {
            if (!_speakers.TryGetValue(room, out var speakers))
            {
                speakers = [];
                _speakers.Add(room, speakers);
            }
            if (speakers.Add(connection))
            {
                events.AddRange(_members[room].Select(member => new ChatDelivery(member, new ChatEvent.Presence(room, pilot, true))));
            }
        }
        var recipients =
            room.Kind == ChatRoomKind.ResourceWars
                ? _members[room].Where(member => ConnectedPilot(member) is { } receiver && Eligible(receiver, room))
                : _members[room];
        events.AddRange(recipients.Select(member => new ChatDelivery(member, new ChatEvent.Message(room, pilot, text, id))));
        return events;
    }

    public IReadOnlyList<ChatDelivery> Subject(ChatRoom room, string text) =>
        _members.TryGetValue(room, out var members)
            ? members
                .Where(member => ConnectedPilot(member) is { } pilot && Eligible(pilot, room))
                .Select(member => new ChatDelivery(member, new ChatEvent.Subject(room, text)))
                .ToArray()
            : [];

    public IReadOnlyList<ChatDelivery> Invite(Guid connection, ChatRoom room, long target)
    {
        var pilot = RequireMember(connection, room);
        if (
            PlayerRoom(room) is { AllowInvites: false }
            && PlayerAffiliation(room, pilot) is not (ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin)
        )
        {
            throw new InvalidDataException("Only a channel operator may invite pilots to this channel.");
        }
        if (!_sessions.Values.Any(p => p.Id == target && Eligible(p, room)))
        {
            throw new InvalidDataException("This pilot cannot be invited to that channel.");
        }
        List<ChatDelivery> deliveries = [];
        var invitation = new ChatEvent.Invitation(room, pilot);
        foreach (var recipient in _connections.Keys.Where(c => ConnectedPilot(c)?.Id == target))
        {
            if (!_members[room].Contains(recipient))
            {
                if (!_pendingInvitations.TryGetValue(room, out var pending))
                {
                    pending = [];
                    _pendingInvitations.Add(room, pending);
                }
                pending.Add(new(connection, recipient));
            }
            deliveries.Add(new(recipient, invitation));
        }
        return deliveries;
    }

    public IReadOnlyList<ChatDelivery> Decline(Guid connection, ChatRoom room, long inviter, ChatInviteDeclineReason reason)
    {
        var pilot = ConnectedPilot(connection) ?? throw new InvalidDataException("Chat is not authenticated.");
        if (
            !_pendingInvitations.TryGetValue(room, out var invitations)
            || !invitations.Any(pending => pending.Invitee == connection && ConnectedPilot(pending.Inviter)?.Id == inviter)
        )
        {
            throw new InvalidDataException("No pending invitation from this pilot for that channel.");
        }
        var declined = new ChatEvent.InvitationDeclined(room, pilot, reason);
        var deliveries = invitations
            .Where(Matches)
            .Select(pending => pending.Inviter)
            .Distinct()
            .Select(recipient => new ChatDelivery(recipient, declined))
            .ToArray();
        RemoveInvitations(room, Matches);
        return deliveries;

        bool Matches(PendingInvitation pending) =>
            ConnectedPilot(pending.Inviter)?.Id == inviter && ConnectedPilot(pending.Invitee)?.Id == pilot.Id;
    }

    private void RemoveInvitations(ChatRoom room, Predicate<PendingInvitation> match)
    {
        if (_pendingInvitations.TryGetValue(room, out var invitations))
        {
            invitations.RemoveWhere(match);
            if (invitations.Count == 0)
            {
                _pendingInvitations.Remove(room);
            }
        }
    }

    public IReadOnlyList<ChatPilot> Members(Guid connection, ChatRoom room)
    {
        _ = RequireMember(connection, room);
        return _members[room]
            .Where(member =>
                !ChatRules.Delayed(room) || member == connection || _speakers.GetValueOrDefault(room)?.Contains(member) == true
            )
            .Select(member => ConnectedPilot(member)!)
            .Concat(LocalCapsuleers(room))
            .OrderBy(p => p.Id)
            .ToArray();
    }

    public ChatRoomInfo RoomInfo(Guid connection, ChatRoom room)
    {
        var pilot = ConnectedPilot(connection);
        if (pilot is null || !Eligible(pilot, room))
        {
            throw new InvalidDataException("This channel is unavailable.");
        }
        if (HelpChatChannels.Info(room) is { } help)
        {
            return help with { PublicOccupantCount = _members.GetValueOrDefault(room)?.Count ?? 0 };
        }
        if (PlayerRoom(room) is { } settings)
        {
            return PlayerRoomInfo(settings);
        }
        return _rooms.GetValueOrDefault(room)
            ?? new(
                room,
                room.Kind == ChatRoomKind.Corporation ? "Corporation"
                    : room.Kind == ChatRoomKind.Alliance ? "Alliance"
                    : room.Kind == ChatRoomKind.Militia ? "Militia"
                    : room.Kind == ChatRoomKind.Fleet ? "Fleet"
                    : room.Kind == ChatRoomKind.ResourceWars ? "Resource Wars"
                    : "Local"
            );
    }

    public IReadOnlyList<ChatRoomInfo> PublicRooms(Guid? connection = null)
    {
        var pilot = connection is { } id ? ConnectedPilot(id) : null;
        return HelpChatChannels
            .Rooms.Concat(
                _playerRooms
                    .Values.Where(settings => pilot is null ? !settings.MembersOnly : AllowPlayerAccess(pilot, settings.Room))
                    .Select(settings =>
                        PlayerRoomInfo(settings) with
                        {
                            Affiliation = pilot is null ? null : PlayerAffiliation(settings.Room, pilot),
                        }
                    )
            )
            .ToArray();
    }
}
