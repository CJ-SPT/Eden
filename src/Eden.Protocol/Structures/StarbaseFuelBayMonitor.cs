using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable(InjectionType.Scoped)]
internal sealed class StarbaseFuelBayMonitor(IStarbaseTowers towers, IStarbaseSilos silos) : IDisposable
{
    private const int MaximumWatches = 32;
    private readonly List<ObservedBay> _bays = [];

    private sealed record ObservedBay(
        long TowerId,
        long PilotId,
        long ShipId,
        string Service,
        BlueObjectReference Binding,
        IStarbaseFuelBayWatch Watch,
        bool Silo,
        long Revision,
        Dictionary<long, InventoryItem> Items
    );

    internal BlueObjectReference Bind(PilotCallContext context, long towerId, string service, bool silo = false)
    {
        var watch = towers.WatchFuelBay(towerId);
        try
        {
            var pilot = context.Pilot;
            long revision = watch.Revision;
            var contents = Contents(pilot.PilotId, pilot.ShipId, towerId, silo);
            var reference = context.Reference(service, PilotBindingLifetime.Location);
            var items = contents.ToDictionary(item => item.Id);
            int existing = _bays.FindIndex(entry => entry.TowerId == towerId);
            if (existing >= 0)
            {
                RemoveAt(existing);
            }
            else if (_bays.Count == MaximumWatches)
            {
                RemoveAt(0);
            }
            _bays.Add(new(towerId, pilot.PilotId, pilot.ShipId, service, reference, watch, silo, revision, items));
            return reference;
        }
        catch
        {
            watch.Dispose();
            throw;
        }
    }

    internal void ApplyLocalChanges(long towerId, IReadOnlyList<InventoryChange> changes)
    {
        if (_bays.Find(entry => entry.TowerId == towerId) is not { } bay)
        {
            return;
        }
        // The move caller already received these deltas. Keep its baseline current while
        // letting the commit revision surface concurrent burns and refresh other viewers.
        foreach (var change in changes)
        {
            if (change.Item.LocationId == towerId && change.Item.Quantity > 0)
            {
                bay.Items[change.Item.Id] = change.Item;
            }
            else if (change.Previous is { LocationId: var oldLocation } && oldLocation == towerId)
            {
                bay.Items.Remove(change.Item.Id);
            }
        }
    }

    internal void Advance(PilotCallContext context)
    {
        for (int index = _bays.Count - 1; index >= 0; index--)
        {
            var bay = _bays[index];
            if (
                context.ActiveFlight?.Pilot is not { } pilot
                || bay.PilotId != pilot.PilotId
                || bay.ShipId != pilot.ShipId
                || context.ResolveReference(bay.Binding.Id) != bay.Service
            )
            {
                RemoveAt(index);
                continue;
            }
            long revision = bay.Watch.Revision;
            if (revision == bay.Revision)
            {
                continue;
            }
            try
            {
                StarbaseTowerHandler.Ready(context);
                var current = Contents(pilot.PilotId, pilot.ShipId, bay.TowerId, bay.Silo).ToDictionary(item => item.Id);
                foreach (var previous in bay.Items.Values.Where(item => !current.ContainsKey(item.Id)))
                {
                    InventoryChangesWire.NotifyItemChange(context, new(previous with { Quantity = 0 }, previous));
                }
                foreach (var item in current.Values)
                {
                    var previous = bay.Items.GetValueOrDefault(item.Id);
                    if (previous != item)
                    {
                        InventoryChangesWire.NotifyItemChange(context, new(item, previous));
                    }
                }
                _bays[index] = bay with { Revision = revision, Items = current };
            }
            catch (InvalidDataException)
            {
                context.ReleaseReference(bay.Service);
                RemoveAt(index);
            }
        }
    }

    private IReadOnlyList<InventoryItem> Contents(long pilot, long ship, long bay, bool silo) =>
        silo ? silos.SiloBay(pilot, ship, bay).Contents : towers.FuelBay(pilot, ship, bay).Contents;

    internal void Release(PilotCallContext context, IReadOnlyDictionary<string, object?> references)
    {
        for (int index = _bays.Count - 1; index >= 0; index--)
        {
            var bay = _bays[index];
            if (references.GetValueOrDefault(bay.Binding.Id) is long reference && reference == bay.Binding.ReferenceId)
            {
                context.ReleaseReference(bay.Service);
                RemoveAt(index);
            }
        }
    }

    private void RemoveAt(int index)
    {
        _bays[index].Watch.Dispose();
        _bays.RemoveAt(index);
    }

    public void Dispose()
    {
        foreach (var bay in _bays)
        {
            bay.Watch.Dispose();
        }
        _bays.Clear();
    }
}
