using System.Collections.Frozen;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Runtime.Combat;

namespace Eden.World.Runtime;

internal sealed record VacantShipView(IReadOnlyList<VacantShipAnchor> Anchors, FrozenDictionary<long, VacantShipAnchor> ById);

internal sealed partial class LiveReadModels
{
    private readonly ResidentSnapshot<int, VacantShipView> _vacantShips = new(
        "resident.vacantShips",
        "WorldVacantShip",
        "WorldPosition",
        "WorldShip"
    );

    internal VacantShipView VacantShips(int system) =>
        Read(
            _vacantShips,
            system,
            () =>
            {
                using CatalogDbContext catalog = new(database.CatalogPath);
                var anchors = owner.Economy.Inspect(world => VacantShipMotion.ReadSystem(world, catalog, system));
                return new(Array.AsReadOnly(anchors), anchors.ToFrozenDictionary(anchor => anchor.Contact.Id));
            }
        );

    private void ObserveVacantShips(IReadOnlyCollection<CombatRowChange> changes) =>
        _vacantShips.ObserveValues(
            changes,
            (system, view, change) =>
                change.Table == "WorldVacantShip" && (change.System is null || change.System == system) || view.ById.ContainsKey(change.Id)
        );
}
