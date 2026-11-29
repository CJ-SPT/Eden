using System.Collections.Immutable;

namespace Eden.Gameplay.FactionWarfare;

public enum MilitiaFaction
{
    Caldari = 500001,
    Minmatar = 500002,
    Amarr = 500003,
    Gallente = 500004,
}

public enum WarzoneId
{
    AmarrMinmatar = 1,
    CaldariGallente = 2,
}

public enum WarzoneAdjacency
{
    Frontline,
    CommandOperations,
    Rearguard,
}

public sealed record WarzoneDefinition(WarzoneId Id, MilitiaFaction FirstFaction, MilitiaFaction SecondFaction, int PirateFactionId);

public sealed record MilitiaHeadquarters(MilitiaFaction Faction, int SystemId);

public sealed record WarzoneSystem(
    int SystemId,
    WarzoneDefinition Warzone,
    MilitiaFaction Occupier,
    WarzoneAdjacency Adjacency,
    int VictoryPoints,
    long? CapturedAt
)
{
    public long? PendingTransferAt { get; init; }
    public MilitiaHubPhase HubPhase => MilitiaHubRules.Phase(VictoryPoints, PendingTransferAt);
}

public interface IFactionWarzones
{
    long Revision => 0;
    ImmutableArray<WarzoneDefinition> Warzones { get; }
    ImmutableArray<MilitiaHeadquarters> Headquarters { get; }
    WarzoneSystem? System(int systemId);
    ImmutableArray<WarzoneSystem> Systems();
    MilitiaAdvantageState? Advantage(int systemId, long now) => null;
    IReadOnlyList<MilitiaAdvantageContribution> AdvantageContributions(long accountId, long now) => [];
}

public static class FactionWarzoneRules
{
    public const int VictoryPointThreshold = 75_000;
    public const int VictoryPointBuffer = 500;

    // The EVE.js map reply counts one point for occupation and up to five for LP upgrades.
    public const int MaximumControlPointsPerSystem = 6;

    public static WarzoneAdjacency Adjacency(int systemId, Func<int, MilitiaFaction> occupier, Func<int, IReadOnlyList<int>> neighbors)
    {
        if (IsFrontline(systemId))
        {
            return WarzoneAdjacency.Frontline;
        }
        return neighbors(systemId).Any(IsFrontline) ? WarzoneAdjacency.CommandOperations : WarzoneAdjacency.Rearguard;

        bool IsFrontline(int system)
        {
            var faction = occupier(system);
            return neighbors(system).Any(neighbor => faction != occupier(neighbor));
        }
    }
}
