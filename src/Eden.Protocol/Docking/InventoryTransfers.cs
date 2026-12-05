using Eden.Gameplay.Agents;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Ammunition;
using Eden.Protocol.Corporations;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Docking;

[Injectable]
internal sealed class InventoryTransfers(
    TimeProvider clock,
    IPilotInventory inventory,
    IPilotFitting fitting,
    IPilotFleet fleet,
    IPilotAmmunition ammunition,
    IWrecks wrecks,
    IPilotMissionContainers missionContainers,
    MagazineWire magazinesWire,
    FittingOperations fittingOperations,
    DeferredRefitPrimes refits,
    ICorporationStorage corporationStorage,
    Eden.Gameplay.Exploration.IPilotHacking? hacking = null,
    Eden.Gameplay.Structures.IPilotStructures? structures = null,
    ICargoContainers? containers = null,
    CargoContainerHandler? containerHandler = null,
    Eden.Gameplay.Structures.IPilotStructureFitting? structureFitting = null,
    Eden.Gameplay.Structures.IPilotStructureAmmunition? structureAmmunition = null,
    IPilotShipSharing? sharing = null,
    IPilotMobileRefitting? mobileRefitting = null,
    IIncursionCargo? incursionCargo = null,
    Eden.Gameplay.Structures.IMetenoxHarvesting? metenox = null,
    Eden.Protocol.Structures.StarbaseTowerHandler? starbases = null,
    IVoidSpace? voidSpace = null
)
{
    internal PilotCallResult Move(PilotCallContext context, string service, InventoryMoveRequest request, string? passwordBinding = null)
    {
        var ids = request.ItemIds;
        long source = request.SourceId;
        int flag = request.FlagId;
        int? quantity = request.Quantity;
        bool skyhookCustoms = context.Flight.LocalObject(source)?.Skyhook is not null;
        long shared = InventoryHandler.SharedShipContainer(service);
        bool qaVoidCargo = VoidSpaceHandler.CanEnter(context, voidSpace);
        long destination =
            shared > 0 ? shared
            : service == "@hangar" ? context.Pilot.DockedLocationId
            : InventoryHandler.ShipContainer(service, context.Pilot);
        try
        {
            if (destination == context.Pilot.ShipId && starbases?.OwnsId(source) == true)
            {
                return starbases.MoveStock(context, source, destination, request);
            }
            if (
                context.Pilot.Position is null
                && source == context.Pilot.DockedLocationId
                && corporationStorage.TryWithdrawCapsuleerDeliveries(context.Pilot.PilotId, destination, request) is { } capsuleerDeliveries
            )
            {
                CorporationStorageHandler.NotifyItems(context, capsuleerDeliveries);
                return PilotCallResult.None;
            }
            if (
                context.Pilot.Position is null
                && source == context.Pilot.DockedLocationId
                && corporationStorage.TryWithdrawMarketDeliveries(context.Pilot.PilotId, destination, request) is { } marketDeliveries
            )
            {
                CorporationStorageHandler.NotifyItems(context, marketDeliveries);
                return PilotCallResult.None;
            }
            if (
                shared > 0
                || context.Pilot.Position is not null
                    && destination == context.Pilot.ShipId
                    && source != destination
                    && context.Flight.HasPeerShip(source)
            )
            {
                var flight = context.Flight;
                if (!flight.CanUseSelfModules || flight.InWarp || flight.PreparingWarp || flight.Cloaked)
                {
                    return new PilotCallResult.Failure("Use shared fleet storage from your active ship outside warp.");
                }
                flight.Checkpoint();
                if (sharing?.MoveFleetHangar(context.Pilot.PilotId, destination, request) is { } sharedChanges)
                {
                    foreach (var change in sharedChanges)
                    {
                        InventoryChangesWire.NotifyItemChange(context, change, qaVoidCargo: qaVoidCargo);
                    }
                    return PilotCallResult.None;
                }
                if (shared > 0)
                {
                    return new PilotCallResult.Failure("The shared fleet hangar is unavailable at your current location.");
                }
            }
            if (containers?.Handles(source) == true && containerHandler is not null)
            {
                bool inSpace = containerHandler.IsDeployed(source);
                if (inSpace)
                {
                    CargoContainerHandler.CheckpointDeployedAccess(context);
                }
                var banksBefore = fittingOperations.ReadBanks(context);
                var containerChanges = containers.Move(
                    context.Pilot.PilotId,
                    destination,
                    request,
                    containerHandler.Access(context, source)
                );
                if (inSpace && containerChanges.Count > 0)
                {
                    context.Flight.RefreshWrecks();
                    SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.CargoScooped);
                }
                foreach (var change in containerChanges)
                {
                    InventoryChangesWire.NotifyItemChange(context, change, qaVoidCargo: qaVoidCargo);
                }
                if (containerChanges.Any(change => InventoryDefinitions.IsFittedSlot(change.Item.FlagId)))
                {
                    fittingOperations.NotifyOnlineChanges(context, containerChanges);
                    fittingOperations.NotifyShipAttributes(context, banksBefore);
                }
                return PilotCallResult.None;
            }
            if (
                source >= Eden.Gameplay.Structures.StructureRules.FirstStructureId
                && metenox?.CanRead(context.Pilot.PilotId, source) == true
                && destination == context.Pilot.ShipId
                && flag == (int)InventoryFlag.Cargo
                && metenox.Materials(context.Pilot.PilotId, source).Any(i => ids.Contains(i.Id))
            )
            {
                CargoContainerHandler.CheckpointDeployedAccess(context);
                foreach (var change in metenox.Withdraw(context.Pilot.PilotId, source, ids, quantity).Changes)
                {
                    InventoryChangesWire.NotifyItemChange(context, change, qaVoidCargo: qaVoidCargo);
                }
                return PilotCallResult.None;
            }
            if (
                structures is not null
                && !skyhookCustoms
                && source >= Eden.Gameplay.Structures.StructureRules.FirstStructureId
                && structures.Read(context.Pilot.PilotId, source) is not null
                && ids.Count == 1
                && !inventory.List(context.Pilot.PilotId, source).Any(i => i.Id == ids[0])
                && fleet.Find(context.Pilot.PilotId, ids[0]) is null
            )
            {
                var contents = structures.Inventory(context.Pilot.PilotId, source);
                if (contents.SingleOrDefault(i => i.Id == ids[0]) is { } owned)
                {
                    if (
                        flag != (int)(service == "@hangar" ? InventoryFlag.Hangar : InventoryFlag.Cargo)
                        || destination != context.Pilot.DockedLocationId && destination != context.Pilot.ShipId
                    )
                    {
                        throw new InvalidDataException("Withdraw structure contents into personal hangar or ordinary cargo.");
                    }
                    fittingOperations.NotifyStructureChanges(
                        context,
                        service == "@hangar" && InventoryDefinitions.IsFittedSlot(owned.FlagId) && quantity is null or 1
                                ? (structureFitting ?? throw new InvalidDataException("Structure fitting is unavailable.")).Remove(
                                    context.Pilot.PilotId,
                                    source,
                                    owned.Id
                                )
                            : service == "@hangar"
                            && owned.FlagId >= Eden.Gameplay.Structures.StructureRules.FirstServiceSlot
                            && owned.FlagId
                                < Eden.Gameplay.Structures.StructureRules.FirstServiceSlot
                                    + Eden.Gameplay.Structures.StructureRules.MaximumServiceSlots
                            && quantity is null or 1
                                ? structures.RemoveService(context.Pilot.PilotId, source, owned.Id)
                            : owned.FlagId == (int)InventoryFlag.Cargo && owned.CategoryId == (int)InventoryCategory.Charge
                                ? (structureAmmunition ?? throw new InvalidDataException("Structure ammunition is unavailable.")).Withdraw(
                                    context.Pilot.PilotId,
                                    source,
                                    owned.Id,
                                    quantity ?? owned.Quantity,
                                    service != "@hangar"
                                )
                            : structures.Withdraw(context.Pilot.PilotId, source, owned.Id, quantity ?? owned.Quantity, service != "@hangar")
                    );
                    return PilotCallResult.None;
                }
            }
            if (source is >= CorporationStorageRules.FirstOfficeId and <= CorporationStorageRules.LastOfficeId)
            {
                CorporationStorageHandler.NotifyItems(context, corporationStorage.Move(context.Pilot.PilotId, destination, request));
                return PilotCallResult.None;
            }
            var previousBanks = fittingOperations.ReadBanks(context);
            var previousMagazines = ammunition.Read(context.Pilot.PilotId, context.Pilot.ShipId);
            bool looting =
                context.Pilot.Position is not null
                && destination == context.Pilot.ShipId
                && ShipHoldRules.IsHold(flag)
                && (
                    JetcanRules.IsJetcan(source)
                    || context.Flight.VisibleWrecks.Any(w => w.Id == source)
                    || skyhookCustoms
                    || MissionContainerRules.IsContainer(source)
                    || IncursionObjectIds.IsCargo(source)
                    || Eden.Gameplay.Exploration.HackingRules.IsContainer(source)
                );
            if (looting && !context.Flight.CanTarget)
            {
                return new PilotCallResult.Failure("Container contents cannot be transferred during warp or a system transition.");
            }
            if (looting)
            {
                context.Flight.Checkpoint();
                if (!context.Flight.CanTarget)
                {
                    return new PilotCallResult.Failure("Container contents cannot be transferred during warp or a system transition.");
                }
            }
            var changes = TransferItems(context, request, destination, looting);
            if (looting && changes.Count > 0)
            {
                SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.CargoScooped);
            }
            var currentMagazines = ammunition.Read(context.Pilot.PilotId, context.Pilot.ShipId).ToDictionary(m => m.ModuleId);
            var changedMagazines = previousMagazines
                .Where(m => !currentMagazines.TryGetValue(m.ModuleId, out var current) || m != current)
                .ToArray();
            // Charge sublocations are keyed by ship/slot/type in this client.
            // Clear every old slot before moving either module in a swap, then
            // prime the new slots after their inventory rows have moved.
            foreach (var magazine in changedMagazines)
            {
                MagazineWire.NotifyQuantity(context, magazine, 0, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            }
            var relocated = changes
                .Where(c =>
                    c.Previous is { } old
                    && old.LocationId == c.Item.LocationId
                    && old.FlagId != c.Item.FlagId
                    && InventoryDefinitions.IsFittedSlot(old.FlagId)
                    && InventoryDefinitions.IsFittedSlot(c.Item.FlagId)
                )
                .ToDictionary(c => c.Item.Id, c => c.Previous! with { FlagId = (int)InventoryFlag.Cargo });
            // A direct fitted-to-fitted flag change updates dogmaItem.flagID,
            // but build 3662168 retains its old ship slot/effect associations.
            // Detach all moving modules from the client rack before refitting
            // either one. This is cache staging, never a saved cargo transfer.
            foreach (var change in changes.Where(c => relocated.ContainsKey(c.Item.Id)))
            {
                InventoryChangesWire.NotifyItemChange(context, new(relocated[change.Item.Id], change.Previous), qaVoidCargo: qaVoidCargo);
            }
            foreach (var change in changes)
            {
                InventoryChangesWire.NotifyItemChange(
                    context,
                    relocated.TryGetValue(change.Item.Id, out var detached) ? change with
                    {
                        Previous = detached
                    } : change,
                    qaVoidCargo: qaVoidCargo
                );
            }
            if (looting)
            {
                context.Flight.RefreshWrecks();
            }
            if (
                changes.Any(c =>
                    InventoryDefinitions.IsFittedSlot(c.Item.FlagId)
                    || (c.Previous is not null && InventoryDefinitions.IsFittedSlot(c.Previous.FlagId))
                )
            )
            {
                // Let OnItemChange fetch the module through ItemGetInfo. A live
                // OnGodmaPrimeItem replaces its inventory row with an incompatible
                // godma row in build 3662168, removing it from clientDogmaLocation.
                fittingOperations.NotifyOnlineChanges(context, changes);
                if (
                    changes.Any(change =>
                        change.Item.LocationId == context.Pilot.ShipId && InventoryDefinitions.IsFittedSlot(change.Item.FlagId)
                        || change.Previous is { } old
                            && old.LocationId == context.Pilot.ShipId
                            && InventoryDefinitions.IsFittedSlot(old.FlagId)
                    )
                )
                {
                    fittingOperations.NotifyShipAttributes(context, previousBanks);
                }
            }
            var movedMagazines = changedMagazines
                .Where(m => currentMagazines.ContainsKey(m.ModuleId))
                .Select(m => new MagazineChange(null, currentMagazines[m.ModuleId]))
                .ToArray();
            if (relocated.Count > 0 && movedMagazines.Length > 0)
            {
                // Refitting fetches ItemGetInfo asynchronously. A charge fitted
                // before those replies can start its passive effects with no
                // module in the new slot. Wait for the fresh module primes.
                refits.Defer(context.Pilot.ShipId, relocated.Keys, movedMagazines);
            }
            else
            {
                magazinesWire.NotifyChanges(context, movedMagazines);
            }
            return PilotCallResult.None;
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (CargoContainerPasswordRequiredException error)
        {
            return containerHandler?.TransferPasswordRequired(context, passwordBinding ?? service, error)
                ?? CargoContainerHandler.PasswordRequired(error);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal PilotCallResult EnterContainerPassword(
        PilotCallContext context,
        string service,
        object?[] args,
        Dictionary<string, object?>? keywords
    ) => containerHandler?.EnterTransferPassword(context, service, args, keywords) ?? PilotCallResult.Unsupported;

    private IReadOnlyList<InventoryChange> TransferItems(
        PilotCallContext context,
        InventoryMoveRequest request,
        long destination,
        bool looting
    )
    {
        if (looting)
        {
            if (Eden.Gameplay.Exploration.HackingRules.IsContainer(request.SourceId))
            {
                return hacking?.Take(context.Pilot.PilotId, context.Pilot.ShipId, request, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                    ?? throw new InvalidDataException("Exploration transfers are unavailable.");
            }
            if (IncursionObjectIds.IsCargo(request.SourceId))
            {
                return incursionCargo?.Take(context.Pilot.PilotId, context.Pilot.ShipId, request)
                    ?? throw new InvalidDataException("Incursion cargo transfers are unavailable.");
            }
            return MissionContainerRules.IsContainer(request.SourceId)
                ? missionContainers.Take(context.Pilot.PilotId, context.Pilot.ShipId, request)
                : LootWreck(context, request);
        }
        if (
            destination == context.Pilot.ShipId
            && (request.FlagId == (int)InventoryFlag.AutoFit || InventoryDefinitions.IsFittedSlot(request.FlagId))
        )
        {
            return FitItems(context, request);
        }
        return MoveInventory(context, request, destination);
    }

    private IReadOnlyList<InventoryChange> LootWreck(PilotCallContext context, InventoryMoveRequest request) =>
        wrecks.Take(
            context.Pilot.PilotId,
            context.Pilot.ShipId,
            request.SourceId,
            request.ItemIds,
            request.Quantity,
            clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
            (InventoryFlag)request.FlagId
        );

    private IReadOnlyList<InventoryChange> FitItems(PilotCallContext context, InventoryMoveRequest request)
    {
        if (context.Pilot.Position is not null && mobileRefitting is not null)
        {
            CheckRefitFlight(context);
            return mobileRefitting.Fit(context.Pilot.PilotId, context.Pilot.ShipId, request);
        }
        return fitting.Fit(context.Pilot.PilotId, request.ItemIds, request.SourceId, request.FlagId);
    }

    private IReadOnlyList<InventoryChange> MoveInventory(PilotCallContext context, InventoryMoveRequest request, long destination)
    {
        var pilot = context.Pilot;
        if (
            mobileRefitting is not null
            && pilot.Position is not null
            && destination == pilot.ShipId
            && request.SourceId == destination
            && request.FlagId == (int)InventoryFlag.Cargo
            && inventory
                .List(pilot.PilotId, destination)
                .Any(item => request.ItemIds.Contains(item.Id) && InventoryDefinitions.IsFittedSlot(item.FlagId))
        )
        {
            CheckRefitFlight(context);
            if (mobileRefitting.Unfit(pilot.PilotId, destination, request) is { } result)
            {
                return result;
            }
        }
        return inventory.Move(pilot.PilotId, destination, request);
    }

    internal static void CheckRefitFlight(PilotCallContext context)
    {
        var flight = context.Flight;
        if (!flight.CanUseSelfModules || flight.InWarp || flight.PreparingWarp || flight.Cloaked || flight.MicroJumpSpooling)
        {
            throw new InvalidDataException("Change your active ship's fitting outside warp and while uncloaked.");
        }
        flight.Checkpoint();
    }
}
