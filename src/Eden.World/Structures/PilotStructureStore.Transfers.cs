using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Mail;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.World.Calendar;
using Eden.World.Corporations;
using Eden.World.Mail;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureStore : IPilotStructureTransfers
{
    public void Transfer(long pilotId, StructureOwnershipTransfer transfer)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Structure transfers require a running world.");
        using var ownership = live.EnterPersistence("structure ownership transfer", TransactionParticipants.None);
        var lease = Execute(
            (world, catalog, now) =>
            {
                var structure = Require(world, transfer.StructureId);
                var skyhook = world.Set<SavedSovereigntySkyhook>().Find(structure.Id);
                var pilot = skyhook is null ? Manage(world, structure, pilotId) : Pilot(world, pilotId);
                int previous = transfer.PreviousCorporationId;
                int receiving = transfer.ReceivingCorporationId;
                if (
                    previous != structure.CorporationId
                    || pilot.CorporationId != previous
                    || previous == receiving
                    || world.Set<SavedCorporation>().Find(previous) is not { ClosedAt: null } sender
                    || !CorporationRoleStore.Has(world, pilotId, sender, CorporationRole.Director)
                    || world.Set<SavedCorporation>().Find(receiving) is not { ClosedAt: null } recipient
                    || !CorporationAdministrationStore.AcceptsStructureTransfers(recipient)
                )
                {
                    throw new InvalidDataException("Choose a corporation accepting transfers and confirm the current owner as a director.");
                }
                // Build 3662168's menu uses the structure offline states and the local ballpark.
                if (
                    structure.State
                        is StructureState.Unknown
                            or StructureState.Unanchored
                            or StructureState.Anchoring
                            or StructureState.AnchorVulnerable
                            or StructureState.DeployVulnerable
                    || pilot.ActiveShip.Position is not { } position
                    || (position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId) != structure.SystemId
                )
                {
                    throw new InvalidDataException("Choose an online structure in your current solar system.");
                }
                if (
                    CorporationWarStore.Organization(world, previous) != CorporationWarStore.Organization(world, receiving)
                    && (
                        CorporationWarStore.HasPendingOrActiveWar(world, previous, now)
                        || CorporationWarStore.IsActiveWarHeadquarters(world, structure.Id, now)
                    )
                )
                {
                    throw new InvalidDataException("This structure cannot leave its organization during a war.");
                }

                if (skyhook is not null)
                {
                    SovereigntyResourcePersistence.Advance(world, catalog, now);
                    SovereigntyResourceStore.TransferSkyhook(world, skyhook, structure, receiving, null);
                    SovereigntyResourcePersistence.Refresh(world, catalog, now);
                }

                TransferEquipment(world, structure.Id, previous, receiving);
                world.RemoveRange(world.Filter<SavedStructureAccess>(entry => entry.StructureId == structure.Id).ToArray());
                structure.PublicAccess = false;
                structure.CorporationId = receiving;
                StructureAccessProfileStore.TransferProfile(world, structure);
                if (ActiveExtraction(world, structure.Id) is { } extraction)
                {
                    CorporationCalendarStore.CancelLinked(world, extraction.CorporationId, extraction.CalendarEventId, now);
                    extraction.CalendarEventId = null;
                    extraction.CorporationId = receiving;
                }
                var notice = new StructureOwnershipTransferContent(
                    structure.Id,
                    structure.TypeId,
                    structure.SystemId,
                    receiving,
                    previous,
                    pilotId,
                    structure.Name
                );
                string message = JsonSerializer.Serialize(notice);
                foreach (long receiver in world.MembershipChangeAudience(previous, receiving).Recipients)
                {
                    world.Add(
                        new SavedInboxNotification
                        {
                            Type = InboxNotificationType.StructureOwnershipTransferred,
                            SenderId = receiving,
                            ReceiverId = receiver,
                            Created = now,
                            Message = message,
                        }
                    );
                }
                PilotInboxStore.PublishResident(world);
                return live.StructureControllers.GetValueOrDefault(structure.Id);
            },
            pilotId: pilotId,
            structureId: transfer.StructureId
        );
        // Releasing control may persist tackle cleanup and recalls. The transfer must already be committed and closed.
        lease?.Dispose();
    }

    private static void TransferEquipment(WorldAction world, long structureId, int previous, int receiving)
    {
        foreach (
            var item in world
                .Filter<OwnedItem>(item => item.LocationId == structureId && item.OwnerId == previous)
                .AsEnumerable()
                .Where(item =>
                    InventoryDefinitions.IsFittedSlot(item.FlagId)
                    || FighterDeckRules.IsTube(item.FlagId)
                    || item.FlagId
                        is >= StructureRules.FirstServiceSlot
                            and <= (int)InventoryFlag.ServiceSlot7
                            or StructureRules.FuelBayFlag
                            or StructureRules.CoreRoomFlag
                            or (int)InventoryFlag.FighterBay
                            or (int)InventoryFlag.AmmoHold
                            or (int)InventoryFlag.MoonMaterialBay
                )
        )
        {
            item.OwnerId = receiving;
            foreach (var charge in world.Filter<OwnedItem>(charge => charge.LocationId == item.Id && charge.OwnerId == previous))
            {
                charge.OwnerId = receiving;
            }
        }
        foreach (var fighter in world.Filter<WorldDrone>(fighter => fighter.ControllerShipId == structureId && fighter.SystemId != null))
        {
            if (world.Set<OwnedItem>().Find(fighter.ItemId) is { } item && item.OwnerId == previous)
            {
                item.OwnerId = receiving;
            }
        }
    }
}
