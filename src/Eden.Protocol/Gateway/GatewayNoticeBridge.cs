using Eden.Infrastructure.Registration;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;

namespace Eden.Protocol.Gateway;

[Injectable(InjectionType.Singleton)]
internal sealed class GatewayNoticeBridge(TimeProvider clock) : IGatewayNoticeBridge
{
    private const int PendingNoticeCapacity = 32;
    private const int PendingNoticeByteLimit = 256 * 1024;
    private const int PendingAccountLimit = 128;

    private sealed class QueueState
    {
        internal Queue<(Notice Notice, int Bytes)> Items { get; } = new();
        internal int Bytes { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly OrderedDictionary<long, QueueState> _pending = new();

    public void Enqueue(long accountId, long pilotId, IMessage payload)
    {
        if (accountId <= 0 || pilotId <= 0)
        {
            return;
        }

        Notice notice = new()
        {
            Dispatched = Timestamp.FromDateTimeOffset(clock.GetUtcNow()),
            Uuid = ByteString.CopyFrom(Guid.NewGuid().ToByteArray(bigEndian: true)),
            InternalOrigin = "eden",
            TargetGroup = new() { Character = checked((uint)pilotId) },
            Payload = Any.Pack(payload),
        };
        int bytes = notice.CalculateSize();
        if (bytes > PendingNoticeByteLimit)
        {
            return;
        }

        lock (_gate)
        {
            if (!_pending.TryGetValue(accountId, out QueueState? state))
            {
                if (_pending.Count >= PendingAccountLimit)
                {
                    _pending.RemoveAt(0);
                }
                state = new();
                _pending.Add(accountId, state);
            }
            while (state.Items.Count >= PendingNoticeCapacity || state.Bytes + bytes > PendingNoticeByteLimit)
            {
                state.Bytes -= state.Items.Dequeue().Bytes;
            }
            state.Items.Enqueue((notice, bytes));
            state.Bytes += bytes;
        }
    }

    public IReadOnlyList<Notice> Drain(long accountId, int maximumCount)
    {
        if (maximumCount <= 0)
        {
            return [];
        }

        lock (_gate)
        {
            if (!_pending.TryGetValue(accountId, out QueueState? state))
            {
                return [];
            }
            List<Notice> notices = new(Math.Min(state.Items.Count, maximumCount));
            while (notices.Count < maximumCount && state.Items.TryDequeue(out var item))
            {
                state.Bytes -= item.Bytes;
                notices.Add(item.Notice);
            }
            if (state.Items.Count == 0)
            {
                _pending.Remove(accountId);
            }
            return notices;
        }
    }
}
