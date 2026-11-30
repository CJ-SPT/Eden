using Eden.World.Information;

namespace Eden.World.Runtime;

internal sealed partial class LiveReadModels
{
    private readonly ResidentSnapshot<long, DirectionalObserver> _directionalObservers = new(
        "resident.directionalObserver",
        "WorldPilot",
        "WorldShip",
        "WorldPosition",
        "WorldFitRevision",
        "WorldAccount"
    );

    private readonly ResidentSnapshot<int, IReadOnlyList<DirectionalEntry>> _directionalContacts = new(
        "resident.directionalContacts",
        "WorldShip",
        "WorldPosition",
        "WorldVacantShip",
        "WorldDrone",
        "WorldItem",
        "WorldNpc",
        "WorldWreck",
        "WorldStructureLoot",
        "WorldDeployedCargoContainer",
        "WorldCargoContainer",
        "WorldPlanetaryLaunch",
        "WorldLogoff",
        "WorldCapsuleerSuspension"
    );

    private readonly ResidentSnapshot<int, IReadOnlyList<DirectionalEntry>> _directionalProbes = new(
        "resident.directionalProbes",
        "WorldScanProbe"
    );

    internal DirectionalObserver DirectionalObserver(long pilot, Func<DirectionalObserver> load) =>
        ReadSkillDependent(_directionalObservers, pilot, pilot, load);

    internal IReadOnlyList<DirectionalEntry> DirectionalContacts(int system, Func<IReadOnlyList<DirectionalEntry>> load) =>
        Read(_directionalContacts, system, load);

    internal IReadOnlyList<DirectionalEntry> DirectionalProbes(int system, Func<IReadOnlyList<DirectionalEntry>> load) =>
        Read(_directionalProbes, system, load);
}
