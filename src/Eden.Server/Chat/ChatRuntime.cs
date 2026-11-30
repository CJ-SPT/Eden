using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Chat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Fleets;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Chat;
using Eden.Server.Launcher;

namespace Eden.Server.Chat;

[Injectable(InjectionType.Singleton)]
internal sealed class ChatRuntime(
    LauncherOptions options,
    TimeProvider clock,
    ICooperativeFleets fleets,
    ICorporationCommunications? communications = null,
    IAlliances? alliances = null,
    IAllianceSocial? allianceSocial = null,
    IMilitiaEnlistment? militia = null
) : IPilotChat, IXmppChat
{
    private const int QueueCapacity = 256;
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(1);
    private readonly object _gate = new();

    // Serialize saved subjects with joins without holding the chat gate while
    // entering the resident owner (traffic publication takes those locks in reverse).
    private readonly object _motdGate = new();

    // Give transient rooms a fresh namespace after restart so a saved client
    // window cannot accidentally address another newly created conversation.
    private readonly ChatWorld _world = new(BitConverter.ToInt64(RandomNumberGenerator.GetBytes(sizeof(long))) & (long.MaxValue / 2));
    private readonly Dictionary<string, PendingToken> _tokens = [];
    private readonly Dictionary<Guid, Channel<ChatDelivery>> _queues = [];

    internal void PublishCapsuleer(ChatPilot pilot) => PublishCapsuleers([pilot]);

    internal void PublishCapsuleers(IReadOnlyList<ChatPilot> pilots)
    {
        lock (_gate)
        {
            Dispatch(_world.UpdateCapsuleers(pilots));
        }
    }

    private sealed record PendingToken(Guid Session, long PilotId, DateTimeOffset Expires);

    public ChatEndpoint Endpoint { get; } = new(ChatServer.Domain, new Uri("tcp://" + options.GameAddress).DnsSafeHost);

    public void Update(Guid session, ChatPilot? pilot)
    {
        lock (_gate)
        {
            long? previousPilot = _world.Pilot(session)?.Id;
            Dispatch(_world.Update(session, pilot));
            if (pilot is null || previousPilot != pilot.Id)
            {
                foreach (string token in _tokens.Where(t => t.Value.Session == session).Select(t => t.Key).ToArray())
                {
                    _tokens.Remove(token);
                }
            }
        }
    }

    public string IssueToken(Guid session)
    {
        lock (_gate)
        {
            if (_world.Pilot(session) is not { } pilot)
            {
                throw new InvalidDataException("Select a pilot before authenticating chat.");
            }
            foreach (
                string expired in _tokens
                    .Where(t => t.Value.Session == session || t.Value.Expires <= clock.GetUtcNow())
                    .Select(t => t.Key)
                    .ToArray()
            )
            {
                _tokens.Remove(expired);
            }
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            _tokens.Add(Hash(token), new(session, pilot.Id, clock.GetUtcNow() + TokenLifetime));
            return token;
        }
    }

    public XmppChatConnection Authenticate(string username, string token)
    {
        lock (_gate)
        {
            if (
                token.Length > 128
                || !_tokens.TryGetValue(Hash(token), out var claim)
                || claim.Expires <= clock.GetUtcNow()
                || _world.Pilot(claim.Session) is not { } pilot
                || pilot.Id != claim.PilotId
                || username != pilot.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)
            )
            {
                throw new InvalidDataException("Chat authentication failed.");
            }
            _tokens.Remove(Hash(token));
            Guid id = Guid.NewGuid();
            var queue = Channel.CreateBounded<ChatDelivery>(
                new BoundedChannelOptions(QueueCapacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait }
            );
            _queues.Add(id, queue);
            Dispatch(_world.Connect(claim.Session, id));
            return new(id, pilot, queue.Reader);
        }
    }

    public void Disconnect(Guid connection)
    {
        lock (_gate)
        {
            Dispatch(_world.Disconnect(connection));
            if (_queues.Remove(connection, out var queue))
            {
                queue.Writer.TryComplete();
            }
        }
    }

    public void Join(Guid connection, ChatRoom room, string? requestId)
    {
        lock (_motdGate)
        {
            string motd = "";
            if (room.Kind is ChatRoomKind.Corporation or ChatRoomKind.Alliance)
            {
                lock (_gate)
                {
                    RefreshAffiliation(connection, room);
                    _ = _world.RoomInfo(connection, room);
                }
                if (room.Kind == ChatRoomKind.Alliance)
                {
                    motd = (allianceSocial ?? throw new InvalidDataException("Alliance communications are unavailable.")).ReadMotd(
                        checked((int)room.Id)
                    );
                }
                else if (room.Id >= CorporationRules.FirstCorporationId)
                {
                    motd = (communications ?? throw new InvalidDataException("Corporation communications are unavailable.")).ReadMotd(
                        checked((int)room.Id)
                    );
                }
            }
            lock (_gate)
            {
                if (room.Kind == ChatRoomKind.Fleet && _world.ConnectedPilot(connection) is { } pilot)
                {
                    Dispatch(_world.UpdateFleet(connection, fleets.Identity(pilot.Id)?.FleetId));
                }
                if (room.Kind == ChatRoomKind.Militia)
                {
                    RefreshAffiliation(connection, room);
                    RevokeStaleMilitiaMembers(room);
                }
                Dispatch(_world.Join(connection, room, requestId, clock.GetElapsedTime(0, clock.GetTimestamp()).Ticks));
                if (room.Kind is ChatRoomKind.Corporation or ChatRoomKind.Alliance)
                {
                    Dispatch([new(connection, new ChatEvent.Subject(room, motd))]);
                }
            }
        }
    }

    public void Leave(Guid connection, ChatRoom room)
    {
        lock (_gate)
        {
            Dispatch(_world.Leave(connection, room));
        }
    }

    public void Send(Guid connection, ChatRoom room, string text, string id)
    {
        lock (_gate)
        {
            RefreshAffiliation(connection, room);
            if (room.Kind == ChatRoomKind.Fleet && _world.ConnectedPilot(connection) is { } pilot)
            {
                Dispatch(_world.UpdateFleet(connection, fleets.Identity(pilot.Id)?.FleetId));
            }
            Dispatch(_world.Send(connection, room, text, id, clock.GetElapsedTime(0, clock.GetTimestamp()).Ticks));
        }
    }

    public void Invite(Guid connection, ChatRoom room, long target)
    {
        lock (_gate)
        {
            Dispatch(_world.Invite(connection, room, target));
        }
    }

    public void Decline(Guid connection, ChatRoom room, long inviter, ChatInviteDeclineReason reason)
    {
        lock (_gate)
        {
            Dispatch(_world.Decline(connection, room, inviter, reason));
        }
    }

    public IReadOnlyList<ChatRoom> SystemChannels(Guid session)
    {
        lock (_gate)
        {
            if (_world.Pilot(session) is { } pilot)
            {
                Dispatch(
                    _world.Update(
                        session,
                        pilot with
                        {
                            AllianceId = alliances is null ? pilot.AllianceId : alliances.PilotAffiliation(pilot.Id),
                            WarFaction = MilitiaFor(pilot),
                        }
                    )
                );
            }
            return _world.SystemChannels(session);
        }
    }

    public ChatRoom CreatePrivate(Guid session, long target)
    {
        lock (_gate)
        {
            return _world.CreatePrivate(session, target);
        }
    }

    public ChatRoom CreatePublic(Guid session, string name)
    {
        lock (_gate)
        {
            return _world.CreatePublic(session, name);
        }
    }

    public void SetMotd(Guid session, ChatRoom room, string text)
    {
        lock (_motdGate)
        {
            ChatPilot pilot;
            lock (_gate)
            {
                pilot = _world.Pilot(session) ?? throw new InvalidDataException("Select a pilot before editing chat.");
                if (room.Kind == ChatRoomKind.Alliance)
                {
                    pilot = pilot with { AllianceId = alliances?.PilotAffiliation(pilot.Id) };
                    Dispatch(_world.Update(session, pilot));
                }
                if (
                    !(room.Kind == ChatRoomKind.Corporation && room.Id == pilot.CorporationId)
                    && !(room.Kind == ChatRoomKind.Alliance && room.Id == pilot.AllianceId)
                )
                {
                    throw new InvalidDataException("Choose your current corporation or alliance channel.");
                }
            }
            if (room.Kind == ChatRoomKind.Alliance)
            {
                (allianceSocial ?? throw new InvalidDataException("Alliance communications are unavailable.")).SetMotd(
                    pilot.Id,
                    checked((int)room.Id),
                    text
                );
            }
            else
            {
                (communications ?? throw new InvalidDataException("Corporation communications are unavailable.")).SetMotd(
                    pilot.Id,
                    pilot.CorporationId,
                    text
                );
            }
            lock (_gate)
            {
                Dispatch(_world.Subject(room, text));
            }
        }
    }

    public void AllowPrivate(Guid session, ChatRoom room, long pilotId)
    {
        lock (_gate)
        {
            _world.AllowPrivate(session, room, pilotId);
        }
    }

    public IReadOnlyList<ChatPilot> Members(Guid connection, ChatRoom room)
    {
        lock (_gate)
        {
            RefreshAffiliation(connection, room);
            if (room.Kind == ChatRoomKind.Fleet && _world.ConnectedPilot(connection) is { } pilot)
            {
                Dispatch(_world.UpdateFleet(connection, fleets.Identity(pilot.Id)?.FleetId));
            }
            var members = _world.Members(connection, room);
            return room.Kind switch
            {
                ChatRoomKind.Alliance => members.Where(pilot => alliances?.PilotAffiliation(pilot.Id) == room.Id).ToArray(),
                ChatRoomKind.Militia => members.Where(pilot => (int?)MilitiaFor(pilot) == room.Id).ToArray(),
                _ => members,
            };
        }
    }

    // The caller obtains the occupant snapshot before this read, so the chat gate stays outside the world read.
    public IReadOnlyList<long> AllianceMotdEditors(int allianceId, IReadOnlyList<long> occupants) =>
        allianceSocial?.MotdEditors(allianceId, occupants) ?? [];

    public ChatRoomInfo RoomInfo(Guid connection, ChatRoom room)
    {
        lock (_gate)
        {
            RefreshAffiliation(connection, room);
            if (room.Kind == ChatRoomKind.Fleet && _world.ConnectedPilot(connection) is { } pilot)
            {
                Dispatch(_world.UpdateFleet(connection, fleets.Identity(pilot.Id)?.FleetId));
            }
            return _world.RoomInfo(connection, room);
        }
    }

    public IReadOnlyList<ChatRoomInfo> PublicRooms()
    {
        lock (_gate)
        {
            return _world.PublicRooms();
        }
    }

    public ChatPilot? User(long pilotId)
    {
        lock (_gate)
        {
            return _world.OnlinePilot(pilotId);
        }
    }

    private void Dispatch(IReadOnlyList<ChatDelivery> deliveries)
    {
        Queue<ChatDelivery> pending = new(deliveries);
        while (pending.TryDequeue(out var delivery))
        {
            ChatRoom? protectedRoom = delivery.Event switch
            {
                ChatEvent.Message { Room.Kind: ChatRoomKind.Alliance } allianceMessage => allianceMessage.Room,
                ChatEvent.Subject { Room.Kind: ChatRoomKind.Alliance } subject => subject.Room,
                _ => null,
            };
            if (
                protectedRoom is not null
                && _world.ConnectedPilot(delivery.Recipient) is { } member
                && alliances?.PilotAffiliation(member.Id) != protectedRoom.Id
            )
            {
                foreach (var revoked in _world.UpdateAlliance(delivery.Recipient, alliances?.PilotAffiliation(member.Id)))
                {
                    pending.Enqueue(revoked);
                }
                continue;
            }
            if (
                delivery.Event is ChatEvent.Message { Room.Kind: ChatRoomKind.Fleet } message
                && _world.ConnectedPilot(delivery.Recipient) is { } recipient
                && fleets.Identity(recipient.Id)?.FleetId != message.Room.Id
            )
            {
                foreach (var revoked in _world.UpdateFleet(delivery.Recipient, fleets.Identity(recipient.Id)?.FleetId))
                {
                    pending.Enqueue(revoked);
                }
                continue;
            }
            if (
                delivery.Event is ChatEvent.Message { Room.Kind: ChatRoomKind.Militia } militiaMessage
                && _world.ConnectedPilot(delivery.Recipient) is { } militiaMember
                && (int?)MilitiaFor(militiaMember) != militiaMessage.Room.Id
            )
            {
                foreach (var revoked in _world.UpdateMilitia(delivery.Recipient, MilitiaFor(militiaMember)))
                {
                    pending.Enqueue(revoked);
                }
                continue;
            }
            if (!_queues.TryGetValue(delivery.Recipient, out var queue))
            {
                continue;
            }
            bool accepted = queue.Writer.TryWrite(delivery);
            if (!accepted || delivery.Event is ChatEvent.Closed)
            {
                if (!accepted)
                {
                    ServerLog.Console.Warning(
                        $"Chat delivery queue exhausted for pilot {_world.ConnectedPilot(delivery.Recipient)?.Id}; closing connection."
                    );
                }
                _queues.Remove(delivery.Recipient);
                queue.Writer.TryComplete();
                foreach (var departed in _world.Disconnect(delivery.Recipient))
                {
                    pending.Enqueue(departed);
                }
            }
        }
    }

    // The published owner directory is immutable: these checks never enter the world owner while holding the chat gate.
    private void RefreshAffiliation(Guid connection, ChatRoom room)
    {
        if (_world.ConnectedPilot(connection) is not { } pilot)
        {
            return;
        }
        switch (room.Kind)
        {
            case ChatRoomKind.Alliance:
                Dispatch(_world.UpdateAlliance(connection, alliances?.PilotAffiliation(pilot.Id)));
                break;
            case ChatRoomKind.Militia:
                Dispatch(_world.UpdateMilitia(connection, MilitiaFor(pilot)));
                break;
        }
    }

    private MilitiaFaction? MilitiaFor(ChatPilot pilot) => militia is null ? pilot.WarFaction : militia.EffectiveFaction(pilot.Id);

    private void RevokeStaleMilitiaMembers(ChatRoom room)
    {
        foreach (Guid connection in _world.RoomConnections(room))
        {
            RefreshAffiliation(connection, room);
        }
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
