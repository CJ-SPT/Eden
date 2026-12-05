using Eden.Gameplay.Capsuleers;

namespace Eden.Server.Administration;

public sealed partial class SettingsForm
{
    internal CapsuleerTravelRoutinePolicy CivilianTravel { get; set; } = new();
    internal CapsuleerMiningPolicy MiningRoutine { get; set; } = new();
    internal CapsuleerPvePolicy Pve { get; set; } = new();

    public int BotTravelBusyLocalWeight
    {
        get => CivilianTravel.BusyLocalWeight;
        set => CivilianTravel = CivilianTravel with { BusyLocalWeight = value };
    }

    public int BotTravelBusyRegionalWeight
    {
        get => CivilianTravel.BusyRegionalWeight;
        set => CivilianTravel = CivilianTravel with { BusyRegionalWeight = value };
    }

    public int BotTravelBusyLongDistanceWeight
    {
        get => CivilianTravel.BusyLongDistanceWeight;
        set => CivilianTravel = CivilianTravel with { BusyLongDistanceWeight = value };
    }

    public int BotTravelQuietLocalWeight
    {
        get => CivilianTravel.QuietLocalWeight;
        set => CivilianTravel = CivilianTravel with { QuietLocalWeight = value };
    }

    public int BotTravelQuietRegionalWeight
    {
        get => CivilianTravel.QuietRegionalWeight;
        set => CivilianTravel = CivilianTravel with { QuietRegionalWeight = value };
    }

    public int BotTravelQuietLongDistanceWeight
    {
        get => CivilianTravel.QuietLongDistanceWeight;
        set => CivilianTravel = CivilianTravel with { QuietLongDistanceWeight = value };
    }

    public int BotTravelLocalMaximumJumps
    {
        get => CivilianTravel.LocalMaximumJumps;
        set => CivilianTravel = CivilianTravel with { LocalMaximumJumps = value };
    }

    public int BotTravelRegionalMinimumJumps
    {
        get => CivilianTravel.RegionalMinimumJumps;
        set => CivilianTravel = CivilianTravel with { RegionalMinimumJumps = value };
    }

    public int BotTravelRegionalMaximumJumps
    {
        get => CivilianTravel.RegionalMaximumJumps;
        set => CivilianTravel = CivilianTravel with { RegionalMaximumJumps = value };
    }

    public int BotTravelLongDistanceMinimumJumps
    {
        get => CivilianTravel.LongDistanceMinimumJumps;
        set => CivilianTravel = CivilianTravel with { LongDistanceMinimumJumps = value };
    }

    public int BotTravelLongDistanceMaximumJumps
    {
        get => CivilianTravel.LongDistanceMaximumJumps;
        set => CivilianTravel = CivilianTravel with { LongDistanceMaximumJumps = value };
    }

    public int BotTravelGateVisitorMaximumJumps
    {
        get => CivilianTravel.GateVisitorMaximumJumps;
        set => CivilianTravel = CivilianTravel with { GateVisitorMaximumJumps = value };
    }

    public int BotTravelLocalLayoverSeconds
    {
        get => CivilianTravel.LocalLayoverSeconds;
        set => CivilianTravel = CivilianTravel with { LocalLayoverSeconds = value };
    }

    public int BotTravelVisitorLayoverSeconds
    {
        get => CivilianTravel.VisitorLayoverSeconds;
        set => CivilianTravel = CivilianTravel with { VisitorLayoverSeconds = value };
    }

    public int BotTravelGateVisitorCadencePercent
    {
        get => CivilianTravel.GateVisitorCadencePercent;
        set => CivilianTravel = CivilianTravel with { GateVisitorCadencePercent = value };
    }

    public int BotTravelThreatMemorySeconds
    {
        get => CivilianTravel.ThreatMemorySeconds;
        set => CivilianTravel = CivilianTravel with { ThreatMemorySeconds = value };
    }

    public int BotTravelShelterMinimumSeconds
    {
        get => CivilianTravel.ShelterMinimumSeconds;
        set => CivilianTravel = CivilianTravel with { ShelterMinimumSeconds = value };
    }

    public int BotTravelShelterMaximumSeconds
    {
        get => CivilianTravel.ShelterMaximumSeconds;
        set => CivilianTravel = CivilianTravel with { ShelterMaximumSeconds = value };
    }

    public int BotTravelShipmentMaximumStacks
    {
        get => CivilianTravel.ShipmentMaximumStacks;
        set => CivilianTravel = CivilianTravel with { ShipmentMaximumStacks = value };
    }

    public int MiningCrewSize
    {
        get => MiningRoutine.CrewSize;
        set => MiningRoutine = MiningRoutine with { CrewSize = value };
    }

    public int MiningLargerCrewMinimumBelts
    {
        get => MiningRoutine.LargerCrewMinimumBelts;
        set => MiningRoutine = MiningRoutine with { LargerCrewMinimumBelts = value };
    }

    public bool MiningUseExhumers
    {
        get => MiningRoutine.UseExhumers;
        set => MiningRoutine = MiningRoutine with { UseExhumers = value };
    }

    public bool MiningPreferCrewBelt
    {
        get => MiningRoutine.PreferCrewBelt;
        set => MiningRoutine = MiningRoutine with { PreferCrewBelt = value };
    }

    public int MiningBeltDangerMemorySeconds
    {
        get => MiningRoutine.BeltDangerMemorySeconds;
        set => MiningRoutine = MiningRoutine with { BeltDangerMemorySeconds = value };
    }

    public int MiningDepletedBeltCooldownSeconds
    {
        get => MiningRoutine.DepletedBeltCooldownSeconds;
        set => MiningRoutine = MiningRoutine with { DepletedBeltCooldownSeconds = value };
    }

    public int MiningUnavailableRetrySeconds
    {
        get => MiningRoutine.UnavailableRetrySeconds;
        set => MiningRoutine = MiningRoutine with { UnavailableRetrySeconds = value };
    }

    public bool MiningMineOre
    {
        get => MiningRoutine.MineOre;
        set => MiningRoutine = MiningRoutine with { MineOre = value };
    }

    public bool MiningVisitNeighboringBelts
    {
        get => MiningRoutine.VisitNeighboringBelts;
        set => MiningRoutine = MiningRoutine with { VisitNeighboringBelts = value };
    }

    public bool MiningMineIce
    {
        get => MiningRoutine.MineIce;
        set => MiningRoutine = MiningRoutine with { MineIce = value };
    }

    public bool MiningMineMoonOre
    {
        get => MiningRoutine.MineMoonOre;
        set => MiningRoutine = MiningRoutine with { MineMoonOre = value };
    }

    public bool MiningMineMercoxit
    {
        get => MiningRoutine.MineMercoxit;
        set => MiningRoutine = MiningRoutine with { MineMercoxit = value };
    }

    public int MiningMercoxitMaximumJumps
    {
        get => MiningRoutine.MercoxitMaximumJumps;
        set => MiningRoutine = MiningRoutine with { MercoxitMaximumJumps = value };
    }

    public int BotPveBeltDepartureDivisor
    {
        get => Pve.BeltDepartureDivisor;
        set => Pve = Pve with { BeltDepartureDivisor = value };
    }

    public int BotPveAnomalyDepartureDivisor
    {
        get => Pve.AnomalyDepartureDivisor;
        set => Pve = Pve with { AnomalyDepartureDivisor = value };
    }

    public int BotPveAnomalyDepartureInterval
    {
        get => Pve.AnomalyDepartureInterval;
        set => Pve = Pve with { AnomalyDepartureInterval = value };
    }

    public int BotPveMaximumBelts
    {
        get => Pve.MaximumBelts;
        set => Pve = Pve with { MaximumBelts = value };
    }

    public int BotPveRattingSortieSeconds
    {
        get => Pve.RattingSortieSeconds;
        set => Pve = Pve with { RattingSortieSeconds = value };
    }

    public int BotPveMaximumClearSeconds
    {
        get => Pve.MaximumClearSeconds;
        set => Pve = Pve with { MaximumClearSeconds = value };
    }

    public int BotPveSupplyBudgetPercent
    {
        get => Pve.SupplyBudgetPercent;
        set => Pve = Pve with { SupplyBudgetPercent = value };
    }

    public int BotPveSupplyShoppingJumps
    {
        get => Pve.SupplyShoppingJumps;
        set => Pve = Pve with { SupplyShoppingJumps = value };
    }

    public int BotPveSalvageMaximumCycles
    {
        get => Pve.SalvageMaximumCycles;
        set => Pve = Pve with { SalvageMaximumCycles = value };
    }

    public int BotPveExplorationSlotsPerStation
    {
        get => Pve.ExplorationSlotsPerStation;
        set => Pve = Pve with { ExplorationSlotsPerStation = value };
    }

    public int BotPveExplorationSortieSeconds
    {
        get => Pve.ExplorationSortieSeconds;
        set => Pve = Pve with { ExplorationSortieSeconds = value };
    }

    public int BotPveExplorationRetrySeconds
    {
        get => Pve.ExplorationRetrySeconds;
        set => Pve = Pve with { ExplorationRetrySeconds = value };
    }

    public int BotPveExplorationProbeRetrySeconds
    {
        get => Pve.ExplorationProbeRetrySeconds;
        set => Pve = Pve with { ExplorationProbeRetrySeconds = value };
    }

    public int BotPveExplorationMaximumScans
    {
        get => Pve.ExplorationMaximumScans;
        set => Pve = Pve with { ExplorationMaximumScans = value };
    }

    public int BotPveExplorationMaximumHackTurns
    {
        get => Pve.ExplorationMaximumHackTurns;
        set => Pve = Pve with { ExplorationMaximumHackTurns = value };
    }

    public CapsuleerExplorationSites BotPveExplorationSites
    {
        get => Pve.ExplorationSites;
        set => Pve = Pve with { ExplorationSites = value };
    }
}
