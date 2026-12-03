using Eden.Gameplay.Support;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Support;

[Injectable(InjectionType.Singleton)]
internal sealed class PetitionNotices
{
    private const int MaximumPending = 64;
    private readonly Dictionary<long, Dictionary<long, Queue<PilotNotification>>> _accounts = [];

    internal void Join(long account, long session)
    {
        lock (_accounts)
        {
            if (!_accounts.TryGetValue(account, out var sessions))
            {
                sessions = [];
                _accounts.Add(account, sessions);
            }
            sessions.TryAdd(session, new());
        }
    }

    internal void Leave(long account, long session)
    {
        lock (_accounts)
        {
            if (_accounts.TryGetValue(account, out var sessions) && sessions.Remove(session) && sessions.Count == 0)
            {
                _accounts.Remove(account);
            }
        }
    }

    internal void Publish(long account, PilotNotification notice)
    {
        lock (_accounts)
        {
            if (_accounts.TryGetValue(account, out var sessions))
            {
                foreach (var pending in sessions.Values)
                {
                    if (pending.Count == MaximumPending)
                    {
                        pending.Dequeue();
                    }
                    pending.Enqueue(notice);
                }
            }
        }
    }

    internal IReadOnlyList<PilotNotification> Drain(long account, long session)
    {
        lock (_accounts)
        {
            var pending = _accounts.GetValueOrDefault(account)?.GetValueOrDefault(session);
            if (pending is not { Count: > 0 })
            {
                return [];
            }
            var notices = pending.ToArray();
            pending.Clear();
            return notices;
        }
    }
}

[Injectable(InjectionType.Scoped)]
internal sealed class PetitionMonitor(PetitionNotices notices) : IDisposable
{
    private (long Account, long Session)? _client;

    internal void Enter(PilotCallContext context)
    {
        if (_client is null && context.Selected)
        {
            _client = (context.AccountId, context.SessionId);
            notices.Join(context.AccountId, context.SessionId);
        }
    }

    internal void Advance(PilotCallContext context)
    {
        if (context.Selected && _client is { } client)
        {
            context.Notifications.AddRange(notices.Drain(client.Account, client.Session));
        }
    }

    internal void Reset()
    {
        if (_client is { } client)
        {
            notices.Leave(client.Account, client.Session);
            _client = null;
        }
    }

    public void Dispose() => Reset();
}

internal sealed record PetitionReplyNotice(PetitionMessage Reply) : PilotNotification("OnPetitionMessage")
{
    public override object?[] Arguments => [Reply.PetitionId, Reply.SenderId, PetitionText.Plain(Reply.Text), Reply.Id];
}

internal sealed record PetitionClosedNotice(long PetitionId) : PilotNotification("OnClosePetition")
{
    public override object?[] Arguments => [PetitionId];
}

internal sealed record PetitionAssignedNotice(long PetitionId, long? AssigneeId) : PilotNotification("OnAssignPetition")
{
    public override object?[] Arguments => [PetitionId, AssigneeId];
}
