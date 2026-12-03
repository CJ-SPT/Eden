namespace Eden.Gameplay.Exploration;

// Build 3662168 devtools.script.abyssal_content_constants. Only IDs with hosted equivalents are listed.
public enum AbyssalSpawnTable
{
    DroneBoss = 83,
    TriglavianGang = 86,
    OmniDroneSwarm = 88,
    TriglavianDroneFleet = 89,
    SeekerAndDrifterSwarm = 90,
    DroneBattlecruisers = 91,
    SleeperSwarm = 93,
    TriglaviansAndRogueDrones = 97,
    Sansha = 366,
    TriglavianBattlecruisers = 369,
    RodivaAndKikimora = 370,
    ConcordFleet = 371,
    AngelExpedition = 375,
}

public readonly record struct AbyssalSpawnReportRequest(int Tier, AbyssalSpawnTable Table, int Repetitions)
{
    public const int MaxTier = 6;
    public const int MaxRepetitions = 50;
}

public sealed record AbyssalSpawnReport(AbyssalSpawnReportRequest Request, string FormationName, IReadOnlyList<AbyssalEncounter> Encounters)
{
    public static AbyssalSpawnReport Sample(AbyssalSpawnReportRequest request)
    {
        if (
            request.Tier is < 0 or > AbyssalSpawnReportRequest.MaxTier
            || request.Repetitions is < 1 or > AbyssalSpawnReportRequest.MaxRepetitions
        )
        {
            throw new InvalidDataException("Supply an Abyssal tier from 0 to 6 and a sample count from 1 to 50.");
        }
        var (family, name) = request.Table switch
        {
            AbyssalSpawnTable.DroneBoss => (AbyssalEncounterFamily.DroneOvermind, "Drone Boss"),
            AbyssalSpawnTable.TriglavianGang => (AbyssalEncounterFamily.TriglavianGang, "Triglavian Gang"),
            AbyssalSpawnTable.OmniDroneSwarm => (AbyssalEncounterFamily.DroneSwarm, "Omni Drone Swarm"),
            AbyssalSpawnTable.TriglavianDroneFleet => (AbyssalEncounterFamily.TriglavianDroneFleet, "Triglavian Drone Fleet"),
            AbyssalSpawnTable.SeekerAndDrifterSwarm => (AbyssalEncounterFamily.DriftersAndSeekers, "Seeker and Drifter swarm"),
            AbyssalSpawnTable.DroneBattlecruisers => (AbyssalEncounterFamily.DroneBattlecruisers, "Drone Battlecruisers"),
            AbyssalSpawnTable.SleeperSwarm => (AbyssalEncounterFamily.Sleepers, "Sleeper Swarm"),
            AbyssalSpawnTable.TriglaviansAndRogueDrones => (AbyssalEncounterFamily.TriglavianDroneSwarm, "Triglavians and Rogue Drones"),
            AbyssalSpawnTable.Sansha => (AbyssalEncounterFamily.Sansha, "Sansha's nation"),
            AbyssalSpawnTable.TriglavianBattlecruisers => (AbyssalEncounterFamily.TriglavianBattlecruisers, "Triglavian Battlecruisers"),
            AbyssalSpawnTable.RodivaAndKikimora => (AbyssalEncounterFamily.TriglavianLogistics, "Triglavian Logistics"),
            AbyssalSpawnTable.ConcordFleet => (AbyssalEncounterFamily.ConcordAndEdencom, "CONCORD and EDENCOM"),
            AbyssalSpawnTable.AngelExpedition => (AbyssalEncounterFamily.AngelCartel, "Angel Cartel Expedition"),
            _ => throw new InvalidDataException("This Abyssal spawn table has no hosted formation."),
        };
        return new(request, name, AbyssalEncounters.Sample(family, request.Tier, request.Repetitions));
    }
}

public interface IAbyssalSpawnReports
{
    AbyssalSpawnReport ReadSpawnReport(AbyssalSpawnReportRequest request);
}
