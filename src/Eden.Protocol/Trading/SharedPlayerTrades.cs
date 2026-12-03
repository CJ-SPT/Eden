using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Trading;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Trading;

[Injectable(InjectionType.Singleton)]
internal sealed class SharedPlayerTrades
{
    // Runtime-only IDs in a separate range from persisted locations and item identities.
    private const long FirstTradeId = 25_000_000_000_000;

    private sealed class Presence(DockedPilot pilot)
    {
        internal DockedPilot Pilot { get; set; } = pilot;
        internal Trade? Trade { get; set; }
        internal List<PilotNotification> Notifications { get; } = [];
        internal List<InventoryChange> Inventory { get; } = [];
    }

    private sealed record OfferedItem(TradeItemOffer Stack, InventoryRow Row);

    private sealed class Trader(Presence presence)
    {
        internal Presence Presence { get; } = presence;
        internal long PilotId { get; } = presence.Pilot.PilotId;
        internal List<OfferedItem> Items { get; } = [];
        internal List<InventoryRow> VaultPlex { get; } = [];
        internal int OfferCount => Items.Count + Items.Sum(item => item.Stack.Merged.Count) + VaultPlex.Count;
        internal long PlexQuantity => VaultPlex.Sum(row => (long)row.Quantity);
        internal long Money { get; set; }
        internal TradeManifest? Acceptance { get; set; }

        internal TradeSide Side() => new(PilotId, Money, Items.Select(item => item.Stack).ToArray(), PlexQuantity);

        internal void ValidateNewItems(IReadOnlyList<TradeItemOffer> quotes)
        {
            var heldIds = Items
                .SelectMany(item => item.Stack.Sources)
                .SelectMany(offer => offer.Asset.Contents.Append(offer.Asset.Root))
                .Select(item => item.Id)
                .ToHashSet();
            if (quotes.SelectMany(offer => offer.Asset.Contents.Append(offer.Asset.Root)).Any(item => !heldIds.Add(item.Id)))
            {
                throw new InvalidDataException("A selected item is already included in the trade.");
            }
        }
    }

    private sealed class Trade(long id, Presence initiator, Presence partner)
    {
        internal long Id { get; } = id;
        internal long StationId { get; } = initiator.Pilot.DockedLocationId;
        internal Trader Initiator { get; } = new(initiator);
        internal Trader Partner { get; } = new(partner);
        internal TradeAmounts Amounts => new(Initiator.Money, Partner.Money);
        internal TradeAcceptances State => new(Initiator.Acceptance, Partner.Acceptance);
        internal IEnumerable<OfferedItem> Offers => Initiator.Items.Concat(Partner.Items);
        internal TradeItems Items => new(Offers.Select(item => item.Row).Concat(Initiator.VaultPlex).Concat(Partner.VaultPlex).ToArray());

        internal TradeList List() => new(Id, Initiator.PilotId, Partner.PilotId, State, Amounts, Items);

        internal Trader For(Presence pilot) => ReferenceEquals(Initiator.Presence, pilot) ? Initiator : Partner;

        internal void Notify(PilotNotification notification)
        {
            Initiator.Presence.Notifications.Add(notification);
            Partner.Presence.Notifications.Add(notification);
        }

        internal void Reset()
        {
            Initiator.Acceptance = null;
            Partner.Acceptance = null;
            Notify(new TradeOfferChanged(Id, State));
        }

        internal void Close(PilotNotification notification)
        {
            Notify(notification);
            Initiator.Presence.Trade = null;
            Partner.Presence.Trade = null;
        }
    }

    private readonly object _gate = new();
    private readonly Dictionary<PlayerTradeHandler, Presence> _pilots = [];
    private readonly Dictionary<long, Presence> _byPilotId = [];
    private long _nextId = FirstTradeId;

    internal void Advance(PlayerTradeHandler connection, PilotCallContext context)
    {
        lock (_gate)
        {
            var pilot = context.ActiveFlight?.Pilot;
            if (_pilots.TryGetValue(connection, out var presence))
            {
                if (presence.Pilot.PilotId == pilot?.PilotId)
                {
                    if (pilot.Position is not null || presence.Pilot.DockedLocationId != pilot.DockedLocationId)
                    {
                        Cancel(presence);
                    }
                    foreach (var change in presence.Inventory)
                    {
                        InventoryChangesWire.NotifyItemChange(context, change);
                    }
                    presence.Inventory.Clear();
                    context.Notifications.AddRange(presence.Notifications);
                    presence.Notifications.Clear();
                }
                if (pilot is { Position: null } && presence.Pilot.PilotId == pilot.PilotId)
                {
                    presence.Pilot = pilot;
                    return;
                }
                RemoveCore(connection);
            }
            if (pilot is { Position: null } && !_byPilotId.ContainsKey(pilot.PilotId))
            {
                var added = new Presence(pilot);
                _pilots.Add(connection, added);
                _byPilotId.Add(pilot.PilotId, added);
            }
        }
    }

    internal void Remove(PlayerTradeHandler connection)
    {
        lock (_gate)
        {
            RemoveCore(connection);
        }
    }

    private void RemoveCore(PlayerTradeHandler connection)
    {
        if (_pilots.Remove(connection, out var presence))
        {
            Cancel(presence);
            _byPilotId.Remove(presence.Pilot.PilotId);
        }
    }

    private static void Cancel(Presence presence)
    {
        if (presence.Trade is { } trade)
        {
            // The client may have yet to receive the initial notification.
            trade.Initiator.Presence.Notifications.RemoveAll(n => n is TradeInitiated started && started.Session.ContainerId == trade.Id);
            trade.Partner.Presence.Notifications.RemoveAll(n => n is TradeInitiated started && started.Session.ContainerId == trade.Id);
            trade.Close(new TradeCancelled(trade.Id));
        }
    }

    internal TradeMoniker Initiate(PlayerTradeHandler connection, long partnerId)
    {
        lock (_gate)
        {
            if (
                !_pilots.TryGetValue(connection, out var actor)
                || !_byPilotId.TryGetValue(partnerId, out var partner)
                || ReferenceEquals(actor, partner)
                || actor.Pilot.DockedLocationId != partner.Pilot.DockedLocationId
            )
            {
                throw new InvalidDataException("Choose another connected pilot docked at your location.");
            }
            if (actor.Trade is { } current && ReferenceEquals(current, partner.Trade))
            {
                return new(current.Id);
            }
            if (actor.Trade is not null || partner.Trade is not null)
            {
                throw new InvalidDataException("One pilot is already trading.");
            }

            Trade trade = new(++_nextId, actor, partner);
            actor.Trade = partner.Trade = trade;
            TradeMoniker moniker = new(trade.Id);
            partner.Notifications.Add(new TradeInitiated(actor.Pilot.PilotId, moniker));
            return moniker;
        }
    }

    internal TradeList Require(PlayerTradeHandler connection, long id)
    {
        lock (_gate)
        {
            return Find(connection, id).List();
        }
    }

    private Trade Find(PlayerTradeHandler connection, long id) =>
        _pilots.GetValueOrDefault(connection)?.Trade is { } trade && trade.Id == id
            ? trade
            : throw new InvalidDataException("This trade session has ended.");

    internal bool Add(PlayerTradeHandler connection, long id, IPlayerTradeStore store, InventoryMoveRequest request)
    {
        lock (_gate)
        {
            var trade = Find(connection, id);
            var trader = trade.For(_pilots[connection]);
            if (trader.OfferCount + request.ItemIds.Count > PlayerTradeRules.MaximumItemsPerPilot)
            {
                throw new InvalidDataException("The trade window has reached its item limit.");
            }
            var quotes = store.Quote(trader.PilotId, trade.StationId, request);
            trader.ValidateNewItems(quotes);

            var staged = quotes.Select(offer => new OfferedItem(offer, DisplayRow(trade, offer.Asset.Root, offer.Quantity))).ToArray();
            trader.Items.AddRange(staged);
            long[] named = staged.Where(item => item.Stack.Asset.ShipName is not null).Select(item => item.Row.Id).ToArray();
            if (named.Length > 0)
            {
                trade.Notify(new TradeLocationsNeeded(named));
            }
            foreach (var item in staged)
            {
                // Offers have virtual rows. The authoritative assets remain in the owner's inventory until settlement.
                trade.Notify(new ItemChanged(item.Row, new Dictionary<InventoryColumn, long> { [InventoryColumn.Location] = 0 }));
            }
            trade.Reset();
            return true;
        }
    }

    internal void Merge(
        PlayerTradeHandler connection,
        long id,
        IPlayerTradeStore store,
        long source,
        IReadOnlyList<InventoryStackMerge> operations
    )
    {
        InventoryStackRules.CheckMergeSelection(operations);
        lock (_gate)
        {
            var trade = Find(connection, id);
            var trader = trade.For(_pilots[connection]);
            if (trader.OfferCount + operations.Count > PlayerTradeRules.MaximumItemsPerPilot)
            {
                throw new InvalidDataException("The trade window has reached its item limit.");
            }
            var sources = operations.Select(operation => operation.SourceItemId).ToArray();
            var quotes = store.Quote(trader.PilotId, trade.StationId, new(sources, source, (int)InventoryFlag.Hangar, null));
            trader.ValidateNewItems(quotes);
            var quotesById = quotes.ToDictionary(quote => quote.Asset.Root.Id);
            Dictionary<int, OfferedItem> updates = [];
            foreach (var operation in operations)
            {
                int index = trader.Items.FindIndex(item => item.Row.Id == operation.TargetItemId);
                if (index < 0)
                {
                    throw new InvalidDataException("Choose a destination stack in your offer.");
                }
                var target = updates.GetValueOrDefault(index, trader.Items[index]);
                var quote = quotesById[operation.SourceItemId] with { Quantity = operation.Quantity };
                int quantity = PlayerTradeRules.MergeQuantity(target.Stack with { Quantity = target.Row.Quantity }, quote);
                updates[index] = new(
                    target.Stack with
                    {
                        Merged = [.. target.Stack.Merged, quote],
                    },
                    target.Row with
                    {
                        Quantity = quantity,
                    }
                );
            }

            foreach (var (index, updated) in updates)
            {
                var previous = trader.Items[index].Row;
                trader.Items[index] = updated;
                trade.Notify(
                    new ItemChanged(
                        updated.Row,
                        new Dictionary<InventoryColumn, long>
                        {
                            [InventoryColumn.Quantity] = previous.Quantity,
                            [InventoryColumn.StackSize] = previous.Quantity,
                        }
                    )
                );
            }
            trade.Reset();
        }
    }

    internal long AddVaultPlex(PlayerTradeHandler connection, long id, long partnerId, int quantity, IPlayerTradeStore store)
    {
        lock (_gate)
        {
            var trade = Find(connection, id);
            var trader = trade.For(_pilots[connection]);
            long partner = ReferenceEquals(trader, trade.Initiator) ? trade.Partner.PilotId : trade.Initiator.PilotId;
            if (partnerId != partner || trader.OfferCount >= PlayerTradeRules.MaximumItemsPerPilot)
            {
                throw new PlexVaultRejected(PlexVaultFailure.Location);
            }
            var quote = store.QuoteVaultPlex(trader.PilotId, partner, trade.StationId, quantity, trader.PlexQuantity);
            var row = DisplayRow(trade, quote, quantity);
            trader.VaultPlex.Add(row);
            trade.Notify(new ItemChanged(row, new Dictionary<InventoryColumn, long> { [InventoryColumn.Location] = 0 }));
            trade.Reset();
            return row.Id;
        }
    }

    private InventoryRow DisplayRow(Trade trade, InventoryItem item, int quantity) =>
        InventoryRow.From(item with { Id = ++_nextId, LocationId = trade.Id, FlagId = (int)InventoryFlag.Hangar, Quantity = quantity });

    internal bool OfferMoney(PlayerTradeHandler connection, long id, long amount, IPlayerTradeStore store)
    {
        lock (_gate)
        {
            var trade = Find(connection, id);
            var trader = trade.For(_pilots[connection]);
            if (amount > store.Balance(trader.PilotId))
            {
                throw new InvalidDataException("You do not have enough ISK to offer that amount.");
            }
            if (trader.Money != amount)
            {
                trader.Money = amount;
                trade.Notify(new TradeMoneyChanged(id, trade.Amounts));
                trade.Reset();
            }
            return true;
        }
    }

    internal bool Accept(PlayerTradeHandler connection, long id, TradeManifest manifest, IPlayerTradeStore store)
    {
        lock (_gate)
        {
            var trade = Find(connection, id);
            var presence = _pilots[connection];
            var items = trade.Items;
            if (
                manifest.ContainerId != id
                || manifest.Money != trade.Amounts
                || manifest.Items.Rows.Count != items.Rows.Count
                || !items.Rows.ToHashSet().SetEquals(manifest.Items.Rows)
            )
            {
                presence.Notifications.Add(new TradeOfferReset(id));
                presence.Notifications.Add(new TradeMoneyChanged(id, trade.Amounts));
                trade.Reset();
                return false;
            }

            trade.For(presence).Acceptance = new(id, trade.Amounts, items);
            if (trade.Initiator.Acceptance is null || trade.Partner.Acceptance is null)
            {
                trade.Notify(new TradeOfferChanged(id, trade.State));
                return true;
            }

            TradeSettlement result;
            bool settled = false;
            try
            {
                result = store.Settle(trade.StationId, trade.Initiator.Side(), trade.Partner.Side());
                settled = true;
            }
            finally
            {
                if (!settled)
                {
                    trade.Reset();
                }
            }

            trade.Initiator.Presence.Inventory.AddRange(result.InitiatorChanges);
            trade.Partner.Presence.Inventory.AddRange(result.PartnerChanges);
            trade.Close(new TradeCompleted(id, items));
            return true;
        }
    }

    internal bool Abort(PlayerTradeHandler connection, long id)
    {
        lock (_gate)
        {
            if (_pilots.GetValueOrDefault(connection) is { } pilot && pilot.Trade?.Id == id)
            {
                Cancel(pilot);
            }
            // Closing the window can issue Abort after a completion or remote cancellation.
            return true;
        }
    }

    internal IReadOnlyList<LocationRow> Locations(PlayerTradeHandler connection, IReadOnlyCollection<long> ids)
    {
        lock (_gate)
        {
            if (_pilots.GetValueOrDefault(connection)?.Trade is not { } trade)
            {
                return [];
            }
            var pilot = _pilots[connection].Pilot;
            return trade
                .Offers.Where(item => ids.Contains(item.Row.Id) && item.Stack.Asset.ShipName is not null)
                .Select(item => new LocationRow(item.Row.Id, item.Stack.Asset.ShipName!, pilot.SystemId, pilot.X, pilot.Y, pilot.Z))
                .ToArray();
        }
    }
}
