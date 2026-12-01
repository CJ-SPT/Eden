using Eden.Gameplay.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Docking;

internal sealed record EscrowInfo(double Isk = 0, double Items = 0) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance("utillib.KeyVal", new Dictionary<string, object?> { ["iskEscrow"] = Isk, ["itemsEscrow"] = Items });
}

internal sealed record HomeStationInfo(long Id, int TypeId, int SystemId, bool IsFallback = false) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["id"] = Id,
                ["type_id"] = TypeId,
                ["solar_system_id"] = SystemId,
                ["is_fallback"] = IsFallback,
            }
        );
}

internal sealed record StationItemBits(DockedPilot Pilot) : BlueModel
{
    public override object ToBlue() =>
        new object?[] { Pilot.StationOwnerId, Pilot.DockedLocationId, Pilot.OperationId, Pilot.StationTypeId };
}

internal sealed record StructureDockingDenialValues(DockingDenial Reason, string Message) : BlueModel
{
    // Build 3662168 structureDocking.Dock exempts this native UE_LOC tuple from refreshing cached docking access.
    private const int LocalizationLabel = 101;
    private const string ShipTooLargeLabel = "UI/Station/StationManagment/ShipTooLarge";

    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["reason"] = Reason == DockingDenial.ShipTooLarge ? new object?[] { LocalizationLabel, ShipTooLargeLabel } : Message,
        };
}

internal sealed record StationGuest(long CharacterId, int CorporationId, int? AllianceId = null) : BlueModel
{
    public override object ToBlue() => new object?[] { CharacterId, CorporationId, AllianceId, null };
}

internal sealed record StructureGuestsReply(IReadOnlyList<StationGuest> Guests) : BlueModel
{
    public override object ToBlue() =>
        Guests.ToDictionary(g => g.CharacterId, g => (object?)new object?[] { g.CorporationId, g.AllianceId, null });
}

internal sealed record StructureGuestArrived(StationGuest Guest) : PilotNotification("OnCharacterEnteredStructure")
{
    public override object?[] Arguments => [Guest.CharacterId, Guest.CorporationId, Guest.AllianceId, null];
}

internal sealed record StructureGuestDeparted(StationGuest Guest) : PilotNotification("OnCharacterLeftStructure")
{
    public override object?[] Arguments => [Guest.CharacterId];
}

// Both native station events take one four-field guest tuple, including departure.
internal sealed record StationGuestArrived(StationGuest Guest) : PilotNotification("OnCharNowInStation")
{
    public override object?[] Arguments => [Guest];
}

internal sealed record StationGuestDeparted(StationGuest Guest) : PilotNotification("OnCharNoLongerInStation")
{
    public override object?[] Arguments => [Guest];
}

internal sealed record ShipLabelChanged(long ShipId, string Label) : PilotNotification("OnCfgDataChanged")
{
    public override object?[] Arguments => ["evelocations", new List<object?> { ShipId, new BlueUnicode(Label), null, 0d, 0d, 0d, null }];
}

internal sealed record LocationRow(long Id, string? Name, int? SystemId, double X, double Y, double Z) : BlueModel
{
    public override object ToBlue() => new object?[] { Id, Name, SystemId, X, Y, Z, null };
}

internal sealed record LocationTable(IReadOnlyList<LocationRow> Locations) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            new object?[] { "locationID", "locationName", "solarSystemID", "x", "y", "z", "locationNameID" },
            new BlueList<LocationRow>(Locations),
        };
}

internal sealed record CompatibilityRowset(IReadOnlyList<string> Header, IReadOnlyList<IBlueWritable> Rows) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "eve.common.script.sys.rowset.Rowset",
            new Dictionary<string, object?> { ["header"] = new BlueList<string>(Header), ["lines"] = new BlueList<IBlueWritable>(Rows) }
        );
}

internal sealed record EveOwnerRow(long Id, string Name, int GenderId) : BlueModel
{
    private const int CharacterTypeId = 1373;

    // Build 3662168 CorporationMembersO.__PrimeEveOwners appends ownerNameID=None
    // before placing these four fields into the five-column owner cache.
    public override object ToBlue() => new object?[] { Id, Name, CharacterTypeId, GenderId };
}

internal sealed record StationInfoRow(StationDirectoryEntry Station, long ServiceMask) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            Station.Id,
            Station.TypeId,
            Station.Name,
            Station.SystemId,
            Station.ConstellationId,
            Station.RegionId,
            Station.OwnerId,
            Station.OwnerId,
            Station.OperationId,
            Station.OrbitId,
            Station.Position.X,
            Station.Position.Y,
            Station.Position.Z,
            ServiceMask,
        };
}
