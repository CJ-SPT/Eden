using Eden.Gameplay.Corporations;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Docking;

public interface IPilotLookup
{
    AccountProfile ReadAccount(long accountId);
    AccountProfile? FindAccount(long accountId);
    IReadOnlyList<DockedPilot> ListPilots(long accountId);
    int CountPilots(long accountId);
}

public interface IShipPositionStore
{
    void SetPosition(long shipId, SpacePosition? position, int? systemId = null);
}

public interface IDockedWorld : IPilotLookup, IShipPositionStore;

public interface IStationDocking
{
    DockedPilot Dock(long pilotId, long shipId, long stationId);
    DockingAttempt RequestDock(long pilotId, long shipId, long stationId);
    DockingAttempt RequestStaffStationDock(long pilotId, long shipId, long stationId);
    bool HasDockingStanding(long pilotId, int stationId);
}

public abstract record DockingAttempt
{
    private DockingAttempt() { }

    public sealed record Docked(DockedPilot Pilot) : DockingAttempt;

    public sealed record Denied(DockingDenial Reason, string Message) : DockingAttempt;
}

public enum DockingDenial
{
    Access,
    Unavailable,
    ShipTooLarge,
}

public static class DockingDefinitions
{
    public const double MaximumRange = 2500;
}

public sealed record PilotIdentity(
    long Id,
    string Name,
    int CorporationId,
    AccountProfile Account,
    PilotProfile Profile,
    string CorporationTicker = "",
    long CorporationRoles = 0,
    CorporationMemberAccess? CorporationAccess = null,
    int CorporationAccountKey = CorporationWalletRules.MasterKey,
    FleetIdentity? Fleet = null,
    int? AllianceId = null,
    MilitiaFaction? WarFaction = null
);

public sealed record PilotShip(
    long Id,
    int TypeId,
    int GroupId,
    int CategoryId,
    string Name,
    double CargoCapacity,
    int TurretSlots,
    FlightProperties Flight,
    HullProperties Hull,
    TacticalStanceState? TacticalStance = null
);

public sealed record PilotStation(
    long Id,
    int TypeId,
    int OwnerId,
    FlightSystem System,
    int OperationId,
    int OrbitId,
    SpacePosition Position,
    StationIdentity Identity,
    StationUndockPoint? UndockPoint = null
)
{
    public StaticCollisionGeometry? Collision { get; init; }
    public IReadOnlyList<StationUndockPoint> UndockPoints { get; init; } = [];
    public double UndockYaw { get; init; }
}

public sealed record PilotLocation(SpacePosition? Position = null, FlightSystem? System = null);

public sealed record DockedPilot(PilotIdentity Identity, PilotShip Ship, PilotStation Home, PilotLocation Location)
{
    public long PilotId => Identity.Id;
    public string Name
    {
        get => Identity.Name;
        init => Identity = Identity with { Name = value };
    }
    public int CorpId => Identity.CorporationId;
    public long ShipId
    {
        get => Ship.Id;
        init => Ship = Ship with { Id = value };
    }
    public int ShipTypeId => Ship.TypeId;
    public int ShipGroupId
    {
        get => Ship.GroupId;
        init => Ship = Ship with { GroupId = value };
    }
    public int ShipCategoryId => Ship.CategoryId;
    public long DockedLocationId => Home.Id;
    public int StationId => Home.Id is > 0 and <= int.MaxValue ? (int)Home.Id : 0;
    public int NpcStationId => StationId > 0 ? StationId : throw new InvalidDataException("This service requires an NPC station.");
    public bool InStructure => Position is null && Home.Id >= Structures.StructureRules.FirstStructureId;
    public int StationTypeId => Home.TypeId;
    public int StationOwnerId => Home.OwnerId;
    public int HomeSystemId => Home.System.Id;
    public int HomeConstellationId => Home.System.ConstellationId;
    public int HomeRegionId => Home.System.RegionId;
    public int OperationId => Home.OperationId;
    public int OrbitId => Home.OrbitId;
    public double X => Home.Position.X;
    public double Y => Home.Position.Y;
    public double Z => Home.Position.Z;
    public string ShipName => Ship.Name;
    public double CargoCapacity => Ship.CargoCapacity;
    public int TurretSlots => Ship.TurretSlots;
    public FlightProperties Flight
    {
        get => Ship.Flight;
        init => Ship = Ship with { Flight = value };
    }
    public StationIdentity Station => Home.Identity;
    public HullProperties Hull => Ship.Hull;
    public AccountProfile Account => Identity.Account;
    public PilotProfile Profile => Identity.Profile;
    public SpacePosition? Position
    {
        get => Location.Position;
        init => Location = Location with { Position = value };
    }
    public FlightSystem? CurrentSystem
    {
        get => Location.System;
        init => Location = Location with { System = value };
    }
    public string CorporationTicker
    {
        get => Identity.CorporationTicker;
        init => Identity = Identity with { CorporationTicker = value };
    }
    public int SystemId => CurrentSystem?.Id ?? HomeSystemId;
    public int ConstellationId => CurrentSystem?.ConstellationId ?? HomeConstellationId;
    public int RegionId => CurrentSystem?.RegionId ?? HomeRegionId;
    public long LocationId => Position is null ? DockedLocationId : SystemId;
}

// Pinned clonegrade.const CLONE_STATE_ALPHA/OMEGA values.
public enum AccountCloneGrade
{
    Alpha = 0,
    Omega = 1,
}

public sealed record AccountProfile(string UserName, long CreatedAt, AccountCloneGrade CloneGrade = AccountCloneGrade.Alpha);

public sealed record PilotProfile(int RaceId, int BloodlineId, int GenderId, int AncestryId, int SchoolId, long CreatedAt);

public sealed record FlightSystem(int Id, int ConstellationId, int RegionId);

public sealed record FlightProperties(float StationRadius, float ShipRadius, double Mass, float Agility, float MaxSpeed, double WarpSpeed)
{
    public double InertiaTime => Mass * Agility / 1_000_000;
}

public sealed record StationIdentity(string Name, int GroupId, int CategoryId);

public sealed record HullProperties(
    double Structure,
    double Capacitor,
    double RechargeTime,
    double Shield,
    double Armor,
    double ShieldRechargeTime
);
