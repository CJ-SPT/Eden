using System.Net;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Gateway.ShipLogoFitting;
using Google.Protobuf;

namespace Eden.Protocol.Gateway;

[Injectable(InjectionType.Singleton)]
public sealed class ShipLogoGateway(IPilotShipEmblems emblems)
{
    private const int Capacity = 32;
    private const int WriterPartitionCount = 16;
    private const string Api = "eve_public.cosmetic.ship.logo.";

    private readonly Lock[] _writers = Enumerable.Range(0, WriterPartitionCount).Select(_ => new Lock()).ToArray();
    private readonly Lock _gate = new();
    private readonly Dictionary<(long Account, long Pilot), HashSet<Subscription>> _subscribers = new();

    internal sealed record Change(long ShipId, int Slot, ShipEmblemKind? Kind);

    internal sealed class Subscription(ShipLogoGateway source, (long Account, long Pilot) key) : IDisposable
    {
        private readonly Queue<Change> _changes = new();
        private volatile bool _pending;

        internal bool ForPilot(long pilotId) => key.Pilot == pilotId;

        internal void Enqueue(Change change)
        {
            if (_changes.Count >= Capacity)
            {
                _changes.Dequeue();
            }
            _changes.Enqueue(change);
            _pending = true;
        }

        internal Change[] Drain()
        {
            if (!_pending)
            {
                return [];
            }
            lock (source._gate)
            {
                var changes = _changes.ToArray();
                _changes.Clear();
                _pending = false;
                return changes;
            }
        }

        public void Dispose()
        {
            lock (source._gate)
            {
                if (source._subscribers.TryGetValue(key, out var subscribers) && subscribers.Remove(this) && subscribers.Count == 0)
                {
                    source._subscribers.Remove(key);
                }
                _changes.Clear();
                _pending = false;
            }
        }
    }

    internal Subscription Subscribe(long account, long pilot)
    {
        var key = (account, pilot);
        var subscription = new Subscription(this, key);
        lock (_gate)
        {
            if (!_subscribers.TryGetValue(key, out var subscribers))
            {
                _subscribers[key] = subscribers = [];
            }
            subscribers.Add(subscription);
        }
        return subscription;
    }

    internal GatewayReply? Read(string type, ByteString payload, AuthoritativeContext? context, long? authenticatedAccount)
    {
        bool display = type == Api + "DisplayRequest";
        if (!display && type != Api + "ClearRequest")
        {
            return null;
        }
        long pilot = context?.Identity?.Character?.Sequential ?? 0;
        if (authenticatedAccount is not (> 0 and long account) || pilot <= 0)
        {
            return new(HttpStatusCode.Unauthorized);
        }

        try
        {
            Identifier? id;
            ShipEmblemKind? kind = null;
            if (display)
            {
                var request = DisplayRequest.Parser.ParseFrom(payload);
                id = request.Id;
                kind = request.Attr?.LogoTypeCase switch
                {
                    Attributes.LogoTypeOneofCase.Corporation => ShipEmblemKind.Corporation,
                    Attributes.LogoTypeOneofCase.Alliance => ShipEmblemKind.Alliance,
                    _ => throw new InvalidDataException("Choose an emblem type to display."),
                };
            }
            else
            {
                id = ClearRequest.Parser.ParseFrom(payload).Logo;
            }
            if (id is null || id.Ship?.Sequential is not (> 0 and <= long.MaxValue and ulong ship) || id.Index < 0)
            {
                return new(HttpStatusCode.BadRequest);
            }

            // Serialize each hull's world commits and confirmations. Subscriber drains take only the queue lock.
            lock (_writers[(int)(ship % (uint)_writers.Length)])
            {
                emblems.Apply(account, pilot, (long)ship, id.Index, kind);
                // A native client waits for the slot confirmation even when repeating an already applied change.
                lock (_gate)
                {
                    if (_subscribers.TryGetValue((account, pilot), out var subscribers))
                    {
                        foreach (var subscriber in subscribers)
                        {
                            subscriber.Enqueue(new((long)ship, id.Index, kind));
                        }
                    }
                }
            }
            IMessage response = display ? new DisplayResponse() : new ClearResponse();
            return new(HttpStatusCode.OK, response);
        }
        catch (InvalidProtocolBufferException)
        {
            return new(HttpStatusCode.BadRequest);
        }
        catch (InvalidDataException error)
        {
            return new(HttpStatusCode.BadRequest, StatusMessage: error.Message);
        }
        catch (UnauthorizedAccessException error)
        {
            return new(HttpStatusCode.Forbidden, StatusMessage: error.Message);
        }
    }
}
