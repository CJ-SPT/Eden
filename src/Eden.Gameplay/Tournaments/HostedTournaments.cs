using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Eden.Gameplay.Tournaments;

public sealed record TournamentArenaSettings(
    int SystemId,
    long CenterBeaconId,
    long[] Beacons,
    int RadiusMeters,
    int[]? StagingStations = null,
    long[]? RedBeacons = null,
    long[]? BlueBeacons = null
);

public sealed record TournamentTeamSettings(string Name, int CorporationId, long CaptainId);

public sealed record TournamentSeriesSettings(int Id, TournamentTeamSettings Red, TournamentTeamSettings Blue);

public sealed record TournamentHullOption(int TypeId, string Name);

public sealed record TournamentSettings(
    int Id,
    string Name,
    int MaximumPoints,
    int MatchSeconds,
    int OvertimeSeconds,
    int MaximumPilots,
    int BansPerTeam,
    Dictionary<int, int> ShipPoints,
    TournamentSeriesSettings[] Series,
    bool AllowBannedFlagships = false
);

public sealed record TournamentHostOptions(long[] RefereeAccounts, TournamentArenaSettings[] Arenas, TournamentSettings[] Tournaments)
{
    public static TournamentHostOptions Disabled { get; } = new([], [], []);

    public static TournamentHostOptions Load(string? path) =>
        string.IsNullOrWhiteSpace(path)
            ? Disabled
            : JsonSerializer.Deserialize<TournamentHostOptions>(File.ReadAllText(path), JsonSerializerOptions.Web)
                ?? throw new InvalidDataException("The tournament host file is empty.");

    public bool IsReferee(long accountId) => RefereeAccounts.Contains(accountId);
}

// Build 3662168 tournamentmanagement/const.pyj phase values.
public enum TournamentPhase
{
    Banning,
    Pregame,
    Warpin,
    Countdown,
    InProgress = 5,
    Complete,
    Closed,
}

public enum TournamentSide
{
    Red,
    Blue,
}

[Flags]
public enum TournamentRestrictions
{
    None = 0,
    Movement = 1,
    Warp = 2,
    Lock = 4,
    Drones = 8,
}

public sealed record TournamentTeamState(
    TournamentTeamSettings Definition,
    ImmutableArray<long> Pilots,
    ImmutableArray<int> Bans,
    bool Locked
);

public sealed record TournamentFlagship(long PilotId, long ShipId, int ShipTypeId);

public sealed record TournamentMatchState(
    TournamentPhase Phase,
    TournamentTeamState Red,
    TournamentTeamState Blue,
    ImmutableDictionary<int, int> ShipPoints,
    int MaximumPoints,
    int MaximumPilots,
    int BansPerTeam,
    int MatchSeconds,
    int OvertimeSeconds,
    long Revision,
    long? StartsAt = null,
    long? EndsAt = null
)
{
    public ImmutableArray<TournamentPilot> RedEntered { get; init; } = [];
    public ImmutableArray<TournamentPilot> BlueEntered { get; init; } = [];
    public Guid? CountdownRuntime { get; init; }
    public ImmutableDictionary<TournamentSide, TournamentFlagship> Flagships { get; init; } =
        ImmutableDictionary<TournamentSide, TournamentFlagship>.Empty;

    [JsonIgnore]
    public TournamentRestrictions Restrictions { get; init; }
}

public sealed record TournamentPilot(
    long Id,
    int ShipTypeId,
    long ShipId,
    long LocationId,
    int Points,
    string[] Errors,
    long ConnectionId = 0
);

public sealed record TournamentMatch(
    long Id,
    int TournamentId,
    int SeriesId,
    int SystemId,
    TournamentMatchState State,
    TournamentPilot[] Red,
    TournamentPilot[] Blue,
    IReadOnlyList<long> Beacons
);

public sealed record TournamentSeries(int Id, string Red, string Blue, int SystemId);

public sealed record TournamentDirectory(
    IReadOnlyList<TournamentSettings> Tournaments,
    IReadOnlyList<TournamentArenaSettings> Arenas,
    IReadOnlyList<int> ActiveSystems
);

public abstract record TournamentAction
{
    public sealed record Ban(TournamentSide Side, int ShipTypeId, bool Remove = false) : TournamentAction;

    public sealed record Refresh(TournamentSide Side) : TournamentAction;

    public sealed record Lock(TournamentSide Side, long[] Pilots) : TournamentAction;

    public sealed record Unlock(TournamentSide Side) : TournamentAction;

    public sealed record ChangePilot(TournamentSide Side, long PilotId, bool Add) : TournamentAction;

    public sealed record Restrict(TournamentRestrictions Rule, bool Enabled) : TournamentAction;

    public sealed record NominateCaptain(TournamentSide Side, long PilotId, long RefereeId) : TournamentAction;

    public sealed record RequestBans(int TournamentId, long RedPilotId, long BluePilotId, int Quantity) : TournamentAction;

    public sealed record OverrideError(long PilotId, string Error) : TournamentAction;

    public sealed record CleanupGrid : TournamentAction;

    public sealed record Transition(TournamentPhase Phase, TournamentPhase? From = null) : TournamentAction;
}

public interface IHostedTournaments
{
    bool Enabled { get; }
    bool TravelEnabled { get; }
    bool CanBind(int systemId);
    TournamentDirectory Directory();
    TournamentSettings? Rules(int tournamentId);
    IReadOnlyList<TournamentHullOption> Hulls(int tournamentId);
    IReadOnlyList<TournamentSeries> Series(int tournamentId);
    TournamentMatch? Current(int systemId);
    TournamentMatch? Read(int systemId, long matchId);
    TournamentFancyDetails FancyDetails(int systemId, long matchId);
    TournamentMatch Create(int systemId, int tournamentId, int seriesId, int points, int seconds, int overtime);
    TournamentMatch Update(int systemId, long matchId, TournamentAction action);
    TournamentRestrictions Restrictions(int systemId, long pilotId);
    TournamentOffer? PendingOffer(long pilotId);
    void AcceptCaptain(long pilotId, long offerId);
    void SubmitBans(long pilotId, long offerId, int[] shipTypes);
    void TeleportTeam(int systemId, long matchId, TournamentSide side, int beaconIndex);
    void ReturnParticipants(int systemId, long matchId, TournamentSide? side);
    void TeleportReferee(int systemId, long pilotId, long shipId, long connectionId);
    void ReturnReferee(int systemId, long? matchId, long pilotId, long shipId, long connectionId);
    void Advance();
}
