namespace Eden.Gameplay.Chat;

public sealed partial class ChatWorld
{
    private const int MaximumRoomPolicies = 512;
    private const long Permanent = long.MaxValue;
    private readonly Dictionary<ChatRoom, Dictionary<ChatAccessTarget, ChatRoomModeration>> _moderation = [];

    private long ModerationNow => (clock ?? TimeProvider.System).GetUtcNow().UtcTicks;

    public ChatRoomAffiliation PlayerAffiliation(ChatRoom room, long pilotId)
    {
        var policy = Policy(room, new(ChatAccessKind.Character, pilotId));
        if (PlayerRoom(room)?.OwnerId == pilotId && !policy.FounderAffiliationChanged)
        {
            return ChatRoomAffiliation.Owner;
        }
        return policy.BanUntil > ModerationNow ? ChatRoomAffiliation.Outcast : policy.Affiliation;
    }

    public ChatRoomAffiliation PlayerAffiliation(ChatRoom room, ChatPilot pilot)
    {
        var affiliation = PlayerAffiliation(room, pilot.Id);
        if (affiliation is ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin or ChatRoomAffiliation.Outcast)
        {
            return affiliation;
        }
        if (!_moderation.ContainsKey(room))
        {
            return affiliation;
        }
        var (corporationId, allianceId) = PlayerOrganization(pilot);
        var corporation = Policy(room, new(ChatAccessKind.Corporation, corporationId));
        var alliance = Policy(room, new(ChatAccessKind.Alliance, allianceId ?? 0));
        return corporation.BanUntil > ModerationNow || alliance.BanUntil > ModerationNow ? ChatRoomAffiliation.Outcast
            : corporation.Affiliation == ChatRoomAffiliation.Member || alliance.Affiliation == ChatRoomAffiliation.Member
                ? ChatRoomAffiliation.Member
            : affiliation;
    }

    private (int CorporationId, int? AllianceId) PlayerOrganization(ChatPilot pilot) =>
        pilotDirectory?.Read(pilot.Id) is { } current
            ? (current.CorporationId, current.AllianceId)
            : (pilot.CorporationId, pilot.AllianceId);

    public ChatRoomRole PlayerRole(ChatRoom room, ChatPilot pilot) =>
        PlayerAffiliation(room, pilot) switch
        {
            ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin => ChatRoomRole.Moderator,
            ChatRoomAffiliation.Outcast => ChatRoomRole.None,
            var affiliation => MemberVoice(room, pilot.Id, affiliation),
        };

    private ChatRoomRole MemberVoice(ChatRoom room, long pilotId, ChatRoomAffiliation affiliation)
    {
        var policy = Policy(room, new(ChatAccessKind.Character, pilotId));
        if (policy.MuteUntil > ModerationNow)
        {
            return ChatRoomRole.Visitor;
        }
        return policy.Voice
            ?? (
                PlayerRoom(room) is { Moderated: true, MembersByDefault: false } && affiliation == ChatRoomAffiliation.None
                    ? ChatRoomRole.Visitor
                    : ChatRoomRole.Participant
            );
    }

    public bool AllowPlayerAccess(ChatPilot pilot, ChatRoom room) =>
        PlayerRoom(room) is not null
        && PlayerAffiliation(room, pilot) switch
        {
            ChatRoomAffiliation.Outcast => false,
            ChatRoomAffiliation.None => PlayerRoom(room)?.MembersOnly != true,
            _ => true,
        };

    private ChatRoomModeration Policy(ChatRoom room, ChatAccessTarget target) =>
        _moderation.GetValueOrDefault(room)?.GetValueOrDefault(target) ?? new(room, target);

    public void RestorePlayerModeration(IEnumerable<ChatRoomModeration> rows)
    {
        foreach (var group in rows.GroupBy(row => row.Room))
        {
            _moderation.Add(group.Key, group.ToDictionary(row => row.Target));
        }
    }

    public void ClearPlayerModeration(ChatRoom room) => _moderation.Remove(room);

    public IReadOnlyList<ChatModerationEntry> ModerationList(
        Guid connection,
        ChatRoom room,
        ChatRoomAffiliation? affiliation,
        ChatRoomRole? role,
        ChatRestrictionKind? restriction
    )
    {
        var caller = RequireMember(connection, room);
        var settings = PlayerRoom(room) ?? throw new InvalidDataException("This room has no player moderation settings.");
        if (role is { } requested)
        {
            return Members(connection, room)
                .Where(pilot => PlayerRole(room, pilot) == requested)
                .Select(pilot => new ChatModerationEntry(
                    new(ChatAccessKind.Character, pilot.Id),
                    PlayerAffiliation(room, pilot),
                    requested
                ))
                .DistinctBy(entry => entry.Target)
                .ToArray();
        }
        if (
            PlayerRole(room, caller) != ChatRoomRole.Moderator
            && (restriction is not null || affiliation is not (ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin))
        )
        {
            throw new InvalidDataException("Only channel moderators can read restrictions.");
        }
        long now = ModerationNow;
        var rows = _moderation.GetValueOrDefault(room)?.Values.AsEnumerable() ?? [];
        if (restriction is { } kind)
        {
            return rows.Where(row =>
                    (kind == ChatRestrictionKind.Ban ? row.BanUntil : row.MuteUntil) is var deadline
                    && deadline > now
                    && deadline < Permanent
                )
                .OrderBy(row => row.Target.Id)
                .Select(row => new ChatModerationEntry(row.Target, row.Affiliation, ChatRoomRole.None, row.Reason))
                .ToArray();
        }
        List<ChatModerationEntry> entries = [];
        if ((affiliation is null or ChatRoomAffiliation.Owner) && PlayerAffiliation(room, settings.OwnerId) == ChatRoomAffiliation.Owner)
        {
            entries.Add(new(new(ChatAccessKind.Character, settings.OwnerId), ChatRoomAffiliation.Owner, ChatRoomRole.Moderator));
        }
        entries.AddRange(
            rows.OrderBy(row => row.Target.Id)
                .Select(row => new ChatModerationEntry(
                    row.Target,
                    row.BanUntil == Permanent ? ChatRoomAffiliation.Outcast : row.Affiliation,
                    ChatRoomRole.None,
                    row.Reason
                ))
                .Where(row => affiliation is null ? row.Affiliation != ChatRoomAffiliation.None : row.Affiliation == affiliation)
        );
        return entries;
    }

    public IReadOnlyList<ChatRoomModeration> PlanPlayerModeration(
        Guid connection,
        ChatRoom room,
        IReadOnlyList<ChatModerationChange> changes
    )
    {
        var actor = RequireMember(connection, room);
        var affiliation = PlayerAffiliation(room, actor.Id);
        if (affiliation is not (ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin) || PlayerRoom(room) is not { } settings)
        {
            throw new InvalidDataException("Only channel moderators can change access.");
        }
        long now = ModerationNow;
        if (changes.Select(change => change.Target).Distinct().Count() != changes.Count)
        {
            throw new InvalidDataException("A moderation target may only appear once per request.");
        }
        Dictionary<ChatAccessTarget, ChatRoomModeration> planned = [];
        foreach (var change in changes)
        {
            var target = change.Target;
            var policy = Policy(room, target).Prune(now);
            var current = target.Kind == ChatAccessKind.Character ? PlayerAffiliation(room, target.Id) : policy.Affiliation;
            CheckModerationChange(affiliation, current, change);
            bool isFounder = target == new ChatAccessTarget(ChatAccessKind.Character, settings.OwnerId);
            planned[target] = change switch
            {
                ChatModerationChange.Affiliation { Value: ChatRoomAffiliation.Outcast } => policy with { BanUntil = Permanent },
                // The native timed-ban flow sets outcast, registers a deadline, then sends affiliation none.
                ChatModerationChange.Affiliation { Value: ChatRoomAffiliation.None } when policy.BanUntil != 0 => policy.BanUntil
                == Permanent
                    ? policy with
                    {
                        BanUntil = 0,
                    }
                    : policy,
                ChatModerationChange.Affiliation set => policy with
                {
                    Affiliation = isFounder && set.Value == ChatRoomAffiliation.Owner ? ChatRoomAffiliation.None : set.Value,
                    FounderAffiliationChanged = isFounder && set.Value != ChatRoomAffiliation.Owner,
                    BanUntil = 0,
                },
                ChatModerationChange.Role { Value: ChatRoomRole.None } => policy,
                ChatModerationChange.Role { Value: ChatRoomRole.Visitor } mute => policy with
                {
                    MuteUntil = Permanent,
                    Reason = mute.Reason,
                },
                ChatModerationChange.Role { Value: ChatRoomRole.Participant } => policy with
                {
                    MuteUntil = 0,
                    Voice = ChatRoomRole.Participant,
                },
                ChatModerationChange.Restriction { Kind: ChatRestrictionKind.Ban } ban => policy with { BanUntil = Deadline(ban, now) },
                ChatModerationChange.Restriction mute => policy with { MuteUntil = Deadline(mute, now) },
                _ => throw new InvalidDataException("Invalid moderation change."),
            };
        }
        var stored = _moderation.GetValueOrDefault(room)?.Values.AsEnumerable() ?? [];
        foreach (var row in stored.Where(row => !planned.ContainsKey(row.Target) && row.Prune(now).IsEmpty()).ToArray())
        {
            planned.Add(row.Target, row.Prune(now));
        }
        var remaining = stored.Where(row => !planned.ContainsKey(row.Target)).Concat(planned.Values).ToArray();
        var founder = new ChatAccessTarget(ChatAccessKind.Character, settings.OwnerId);
        bool founderOwns = !(remaining.FirstOrDefault(row => row.Target == founder)?.FounderAffiliationChanged ?? false);
        if (!founderOwns && !remaining.Any(row => row.Affiliation == ChatRoomAffiliation.Owner))
        {
            throw new InvalidDataException("A channel must retain at least one owner.");
        }
        if (remaining.Count(row => !row.IsEmpty()) > MaximumRoomPolicies)
        {
            throw new InvalidDataException("This channel has too many access entries.");
        }
        return planned.Values.ToArray();
    }

    public ChatRoomModeration PlanOwnershipGrant(ChatRoom room, long pilotId)
    {
        var settings = PlayerRoom(room) ?? throw new InvalidDataException("This channel is unavailable.");
        return new(room, new(ChatAccessKind.Character, pilotId))
        {
            Affiliation = settings.OwnerId == pilotId ? ChatRoomAffiliation.None : ChatRoomAffiliation.Owner,
        };
    }

    private static void CheckModerationChange(ChatRoomAffiliation actor, ChatRoomAffiliation subject, ChatModerationChange change)
    {
        bool subjectModerates = subject is ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin;
        bool grantsModerator = change is ChatModerationChange.Affiliation { Value: ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin };
        if (
            change.Target.Id <= 0
            || actor != ChatRoomAffiliation.Owner && (subjectModerates || grantsModerator)
            || subjectModerates && change is not ChatModerationChange.Affiliation { Value: not ChatRoomAffiliation.Outcast }
        )
        {
            throw new InvalidDataException("This moderation change is not allowed.");
        }
        if (
            change.Target.Kind != ChatAccessKind.Character
            && change
                is not ChatModerationChange.Affiliation
                {
                    Value: ChatRoomAffiliation.None or ChatRoomAffiliation.Member or ChatRoomAffiliation.Outcast
                }
        )
        {
            throw new InvalidDataException("Only characters can hold channel roles.");
        }
    }

    private static long Deadline(ChatModerationChange.Restriction change, long now) =>
        change.DurationSeconds switch
        {
            null => 0,
            0 => Permanent,
            > 0 and <= ChatModerationRules.MaximumRestrictionSeconds => now + TimeSpan.FromSeconds(change.DurationSeconds.Value).Ticks,
            _ => throw new InvalidDataException("Invalid chat restriction duration."),
        };

    public IReadOnlyList<ChatDelivery> ApplyPlayerModeration(
        ChatRoom room,
        IReadOnlyList<ChatRoomModeration> rows,
        IReadOnlyList<ChatModerationChange> changes
    )
    {
        if (!_moderation.TryGetValue(room, out var current))
        {
            _moderation.Add(room, current = []);
        }
        foreach (var row in rows)
        {
            if (row.IsEmpty())
            {
                current.Remove(row.Target);
            }
            else
            {
                current[row.Target] = row;
            }
        }
        var kicks = changes
            .OfType<ChatModerationChange.Role>()
            .Where(change => change.Value == ChatRoomRole.None)
            .ToDictionary(change => change.Target.Id, change => change.Reason);
        List<ChatDelivery> events = [];
        foreach (var connection in RoomConnections(room))
        {
            var pilot = ConnectedPilot(connection)!;
            if (kicks.TryGetValue(pilot.Id, out string? reason))
            {
                events.AddRange(ModeratedLeave(connection, room, ChatRemovalStatus.Kicked, reason));
            }
            else if (!AllowPlayerAccess(pilot, room))
            {
                var status =
                    PlayerAffiliation(room, pilot) == ChatRoomAffiliation.Outcast
                        ? ChatRemovalStatus.Banned
                        : ChatRemovalStatus.MembershipRevoked;
                events.AddRange(ModeratedLeave(connection, room, status));
            }
        }
        var remaining = RoomConnections(room);
        foreach (var pilot in remaining.Select(id => ConnectedPilot(id)!).DistinctBy(pilot => pilot.Id))
        {
            var (corporation, alliance) = PlayerOrganization(pilot);
            if (
                changes.Any(change =>
                    change.Target switch
                    {
                        { Kind: ChatAccessKind.Character } target => target.Id == pilot.Id,
                        { Kind: ChatAccessKind.Corporation } target => target.Id == corporation,
                        var target => target.Id == alliance,
                    }
                )
            )
            {
                events.AddRange(remaining.Select(id => new ChatDelivery(id, OccupantPresence(room, pilot, true))));
            }
        }
        return events;
    }

    public IReadOnlyList<ChatDelivery> ReconcilePlayerOccupants(ChatRoom room, bool refreshRoles = false)
    {
        List<ChatDelivery> events = [];
        foreach (var connection in RoomConnections(room))
        {
            var pilot = ConnectedPilot(connection)!;
            if (!AllowPlayerAccess(pilot, room))
            {
                events.AddRange(ModeratedLeave(connection, room, ChatRemovalStatus.MembershipRevoked));
            }
            else if (refreshRoles)
            {
                events.Add(new(connection, OccupantPresence(room, pilot, true)));
            }
        }
        return events;
    }

    private IEnumerable<ChatDelivery> ModeratedLeave(Guid connection, ChatRoom room, ChatRemovalStatus status, string reason = "") =>
        Leave(connection, room)
            .Select(delivery =>
                delivery.Event is ChatEvent.Presence presence
                    ? delivery with
                    {
                        Event = presence with { Status = status, Reason = reason },
                    }
                    : delivery
            );

    private ChatEvent.Presence OccupantPresence(ChatRoom room, ChatPilot pilot, bool available)
    {
        if (room.Kind != ChatRoomKind.Player)
        {
            return new(room, pilot, available);
        }
        var role = available ? PlayerRole(room, pilot) : ChatRoomRole.None;
        return new(room, pilot, available)
        {
            Affiliation = PlayerAffiliation(room, pilot),
            Role = role,
            Reason = role == ChatRoomRole.Visitor ? Policy(room, new(ChatAccessKind.Character, pilot.Id)).Reason : "",
        };
    }

    private IReadOnlyList<ChatDelivery> RefreshExpiredMute(ChatRoom room, ChatPilot sender)
    {
        var target = new ChatAccessTarget(ChatAccessKind.Character, sender.Id);
        var policies = _moderation.GetValueOrDefault(room);
        if (policies?.GetValueOrDefault(target) is not { MuteUntil: > 0 } previous || previous.MuteUntil > ModerationNow)
        {
            return [];
        }
        var current = previous.Prune(ModerationNow) with { Reason = "" };
        if (current.IsEmpty())
        {
            policies.Remove(target);
        }
        else
        {
            policies[target] = current;
        }
        return RoomConnections(room).Select(connection => new ChatDelivery(connection, OccupantPresence(room, sender, true))).ToArray();
    }
}
