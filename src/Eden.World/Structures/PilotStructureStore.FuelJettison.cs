using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Structures;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureStore
{
    public IReadOnlyList<InventoryChange> JettisonFuel(StructureControlToken control, IReadOnlyList<long> itemIds) =>
        Execute<IReadOnlyList<InventoryChange>>(
            (world, catalog, now) =>
            {
                var structure = Require(world, control.StructureId);
                var pilot = Pilot(world, control.PilotId);
                if (
                    LiveWorld.Find(database.Path)?.StructureControllers.GetValueOrDefault(structure.Id)?.Token != control
                    || !CanControl(world, catalog, structure, pilot.Id)
                    || StructureCatalog.Require(catalog, structure.TypeId).Dockable
                    || pilot.CorporationId != structure.CorporationId
                    || world.Set<SavedCorporation>().Find(pilot.CorporationId) is not { } corporation
                    || !(
                        CorporationRoleStore.Has(world, pilot.Id, corporation, CorporationRole.StationManager)
                        || CorporationRoleStore.Has(world, pilot.Id, corporation, CorporationRole.StarbaseCaretaker)
                    )
                )
                {
                    throw new InvalidDataException("Control your corporation's structure with authority over its fuel bay.");
                }
                if (itemIds.Count is 0 or > JetcanRules.MaximumItemsPerCall)
                {
                    throw new InvalidDataException("Choose fuel stacks from this structure's fuel bay.");
                }
                var fuel = itemIds
                    .Distinct()
                    .Select(id => world.Set<OwnedItem>().Find(id))
                    .OfType<OwnedItem>()
                    .Where(item =>
                        item.LocationId == structure.Id
                        && item.OwnerId == corporation.Id
                        && item.Quantity > 0
                        && item.FlagId == StructureRules.FuelBayFlag
                        && (
                            item.TypeId == (int)HoldCargoType.LiquidOzone
                            || catalog.RequireItem(item.TypeId).GroupId == StructureRules.FuelBlockGroup
                        )
                    )
                    .ToArray();
                if (fuel.Length == 0)
                {
                    return [];
                }
                long can = AssetSafetyStore.CreateLoot(world, catalog, structure, corporation.Id, now, fuelCan: true);
                List<InventoryChange> changes = [];
                foreach (var item in fuel)
                {
                    var before = PilotInventoryStore.Read(catalog, item);
                    item.LocationId = can;
                    item.FlagId = (int)InventoryFlag.None;
                    changes.Add(new(PilotInventoryStore.Read(catalog, item), before));
                }
                return changes;
            },
            pilotId: control.PilotId,
            structureId: control.StructureId
        );
}
