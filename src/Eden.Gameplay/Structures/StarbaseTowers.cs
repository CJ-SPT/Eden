using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Structures;

public sealed record StarbaseOptions(bool Enabled);

// Build 3662168 eve/common/script/mgt/posConst.pyj. The client distinguishes anchoring and
// unanchoring from the completed states by the accompanying native wall time.
public enum StarbasePositionState
{
    Unanchored = 0,
    Anchored = 1,
    Onlining = 2,
    Online = 4,
}

public sealed record StarbaseTowerScene(
    StarbasePositionState State,
    long? StartedAt,
    long DelayMilliseconds,
    double Mass,
    long? ForceFieldId = null,
    long? ControlTowerId = null,
    long? ControllerId = null
);

public sealed record StarbaseForceFieldScene(long TowerId, long Harmonic, int? AccessCorporationId, int? AccessAllianceId);

public sealed record StarbaseShieldConfiguration(string? Password, bool? AllowCorporation, bool? AllowAlliance);

public interface IStarbaseShields
{
    bool Enabled { get; }
    void Configure(long pilotId, long shipId, long towerId, StarbaseShieldConfiguration configuration);
    void SetShipPassword(long pilotId, long shipId, string password);
    void ClearShipPassword(long pilotId, long shipId);
}

public sealed record StarbaseTowerLocation(int TypeId, long TowerId, int SystemId);

public sealed record StarbaseTowerLaunch(long TowerId, InventoryChange Cargo);

public sealed record StarbaseFuelBay(InventoryItem Tower, double Capacity, double StrontiumCapacity, IReadOnlyList<InventoryItem> Contents);

public interface IStarbaseFuelBayWatch : IDisposable
{
    long Revision { get; }
}

public sealed record StarbaseFuelAdvisories(bool ShowInCalendar, bool SendFuelNotifications);

// Build 3662168 moonmining.pyj ShowAccess and StructureAccess.
public enum StarbaseAccessLevel
{
    ConfigurationRole = 0,
    Corporation = 1,
    Alliance = 2,
    FuelTechnician = 3,
}

public sealed record StarbasePermissions(
    StarbaseAccessLevel Anchor,
    StarbaseAccessLevel Unanchor,
    StarbaseAccessLevel Online,
    StarbaseAccessLevel Offline,
    StarbaseAccessLevel ReadOrDeposit,
    StarbaseAccessLevel Withdraw
)
{
    public static StarbasePermissions Default { get; } =
        new(
            StarbaseAccessLevel.ConfigurationRole,
            StarbaseAccessLevel.ConfigurationRole,
            StarbaseAccessLevel.ConfigurationRole,
            StarbaseAccessLevel.ConfigurationRole,
            StarbaseAccessLevel.FuelTechnician,
            StarbaseAccessLevel.ConfigurationRole
        );

    public void Validate()
    {
        if (
            !Enum.IsDefined(Anchor)
            || !Enum.IsDefined(Unanchor)
            || !Enum.IsDefined(Online)
            || !Enum.IsDefined(Offline)
            || !Enum.IsDefined(ReadOrDeposit)
            || !Enum.IsDefined(Withdraw)
        )
        {
            throw new InvalidDataException("Choose valid starbase access levels.");
        }
    }
}

public interface IStarbaseTowers
{
    bool Enabled { get; }
    StarbaseTowerLaunch? TryLaunch(long pilotId, long shipId, long itemId, long corporation, SpacePosition heading);
    bool OwnsId(long id, bool includeAttached = false);
    bool OwnsBattery(long id);
    IReadOnlyList<StarbaseTowerLocation> ReadCorporation(long pilotId);
    int ReadMoon(long pilotId, long shipId, long towerId);
    void SetAnchoring(long pilotId, long shipId, long towerId, bool anchor, SpacePosition? requestedPosition = null);
    IReadOnlyList<InventoryChange> Scoop(long pilotId, long shipId, long towerId);
    double ConsumptionFactor(long pilotId, long shipId, long towerId);
    void SetOnline(long pilotId, long shipId, long towerId, bool online);
    StarbaseFuelBay FuelBay(long pilotId, long shipId, long towerId);
    IStarbaseFuelBayWatch WatchFuelBay(long towerId);
    IReadOnlyList<InventoryChange> MoveFuel(long pilotId, long shipId, long towerId, long destinationId, InventoryMoveRequest request);
    void AdvanceFuel();
    StarbaseFuelAdvisories FuelAdvisories(long pilotId, long shipId, long towerId);
    void SetFuelAdvisories(long pilotId, long shipId, long towerId, StarbaseFuelAdvisories settings);
    StarbasePermissions Permissions(long pilotId, long shipId, long towerId);
    void SetPermissions(long pilotId, long shipId, long towerId, StarbasePermissions permissions);
}

public static class StarbaseTowerRules
{
    // Build 3662168 inventorycommon.const and playerOwned.CheckAnchoringPosition.
    public const int TowerGroup = 365;
    public const int ForceFieldGroup = 411;
    public const int ForceFieldType = 16103;
    public const int MoonGroup = 8;
    public const double InteractionRange = 30_000;
    public const double ConfigurationRange = 50_000;
    public const double ScoopRange = 2_500;
    public const double MoonSnapOffset = 100_000;
    public const double MinimumClearance = 2_000;
    public const int MaximumPasswordLength = 50;
}

public static class StarbaseBatteryRules
{
    // Build 3662168 inventorycommon.const and client/typedogma for the Energy Neutralizing Battery.
    public const int Type = 27672;
    public const int Group = 837;
    public const DogmaEffect NeutralizerEffect = (DogmaEffect)6696;
    public const string NeutralizerEffectName = "starbaseEnergyNeutralizerFalloff";
}
