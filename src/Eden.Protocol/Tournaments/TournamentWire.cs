using Eden.Gameplay.Tournaments;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Tournaments;

internal sealed record TournamentCaptainRequested(long RefereeId) : PilotNotification("OnChangeFleetBoss")
{
    public override object?[] Arguments => [RefereeId, PilotLogin.NodeId];
}

internal sealed record TournamentBanRequested(TournamentOffer.Bans Offer) : PilotNotification("OnTournamentPerformBan")
{
    public override object?[] Arguments =>
        [
            Offer.Identity.Id,
            Offer.Quantity,
            new object?[] { new BlueList<int>(Offer.OwnBans), new BlueList<int>(Offer.OtherBans) },
            Offer.Identity.ExpiresAt,
            PilotLogin.NodeId,
            Offer.TournamentId,
        ];
}

internal sealed record TournamentSetupReply(TournamentDirectory Directory) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            Directory.Tournaments.ToDictionary(tournament => (long)tournament.Id, tournament => (object?)tournament.Name),
            Directory.Arenas.ToDictionary(
                arena => (long)arena.SystemId,
                arena => (object?)new object?[] { new BlueList<long>(arena.Beacons), new BlueList<long>([]) }
            ),
            new BlueList<int>(Directory.ActiveSystems),
        };
}

internal sealed record TournamentSeriesReply(IReadOnlyList<TournamentSeries> Series) : BlueModel
{
    public override object ToBlue() =>
        Series.ToDictionary(
            series => (long)series.Id,
            series =>
                (object?)
                    new Dictionary<string, object?>
                    {
                        ["redTeam"] = series.Red,
                        ["blueTeam"] = series.Blue,
                        ["system"] = series.SystemId,
                    }
        );
}

internal sealed record TournamentSeriesCounts(IReadOnlyList<TournamentSeries> Series) : BlueModel
{
    public override object ToBlue() => Series.ToDictionary(series => (long)series.Id, _ => (object?)new object?[] { 0, 1 });
}

internal sealed record TournamentRulesReply(TournamentSettings Rules, IReadOnlyList<TournamentHullOption> Hulls, bool Full) : BlueModel
{
    public override object ToBlue()
    {
        Dictionary<string, object?> fields = new()
        {
            ["allowedShipList"] = new BlueList<object?[]>(Hulls.Select(hull => new object?[] { hull.Name, hull.TypeId }).ToArray()),
        };
        if (Full)
        {
            fields.Add("maximumPointsMatch", Rules.MaximumPoints);
            fields.Add("matchLength", Rules.MatchSeconds);
            fields.Add("overtimeLength", Rules.OvertimeSeconds);
            fields.Add("externalRulesetID", null);
        }
        return fields;
    }
}

internal sealed record TournamentCreated(TournamentMatch Match) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            Match.Id,
            new BlueList<long>(Match.Beacons),
            new object?[] { Match.State.Red.Definition.CaptainId, Match.State.Blue.Definition.CaptainId },
        };
}

internal sealed record TournamentCameraMatch(TournamentMatch Match) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["matchID"] = Match.Id,
            ["teamOneName"] = Match.State.Red.Definition.Name,
            ["teamTwoName"] = Match.State.Blue.Definition.Name,
            ["nebulaID"] = null,
        };
}

internal sealed record TournamentCameraTeams(TournamentMatch Match) : BlueModel
{
    public override object ToBlue() => new object?[] { CameraTeam(Match.Red), CameraTeam(Match.Blue) };

    private static BlueList<object?[]> CameraTeam(IEnumerable<TournamentPilot> pilots) =>
        new(pilots.Select(pilot => new object?[] { pilot.Id, pilot.ShipTypeId, pilot.ShipId, pilot.Points }).ToArray());
}

internal sealed record TournamentFancyReply(TournamentFancyDetails Details) : BlueModel
{
    public override object ToBlue()
    {
        var state = Details.Match.State;
        return new object?[]
        {
            Bars(Details.Red),
            Bars(Details.Blue),
            // Hosted overtime extends the regular clock at the normal simulation rate.
            new object?[]
            {
                (int)state.Phase,
                state.StartsAt ?? 0L,
                0,
                state.MatchSeconds + state.OvertimeSeconds,
                0,
                state.MaximumPoints,
            },
            new object?[] { new BlueList<int>(state.Red.Bans), new BlueList<int>(state.Blue.Bans) },
        };
    }

    private static object?[]? Bars(TournamentFleetTelemetry? side) =>
        side is null
            ? null
            :
            [
                side.EffectiveHitPoints,
                side.RepairPerSecond,
                side.MaximumDamagePerSecond,
                side.AppliedDamagePerSecond,
                side.MaximumControl,
                side.AppliedControl,
            ];
}

internal sealed record TournamentMatchChanged(TournamentMatch Match) : PilotNotification("ProcessTournamentMatchUpdate")
{
    public override object?[] Arguments => [new TournamentMatchChangedReply(Match)];
}

internal sealed record TournamentMatchChangedReply(TournamentMatch Match) : BlueModel
{
    public override object ToBlue()
    {
        var state = Match.State;
        Dictionary<string, object?> fields = new()
        {
            ["matchID"] = Match.Id,
            ["solarsystemID"] = Match.SystemId,
            ["state"] = (int)state.Phase,
            ["redTeamBans"] = new BlueList<int>(state.Red.Bans),
            ["blueTeamBans"] = new BlueList<int>(state.Blue.Bans),
            ["redTeamDetails"] = Roster(Match.Red),
            ["blueTeamDetails"] = Roster(Match.Blue),
            ["redTeamLocked"] = state.Red.Locked,
            ["blueTeamLocked"] = state.Blue.Locked,
            ["moveRestrict"] = (state.Restrictions & TournamentRestrictions.Movement) != 0,
            ["warpRestrict"] = (state.Restrictions & TournamentRestrictions.Warp) != 0,
            ["lockRestrict"] = (state.Restrictions & TournamentRestrictions.Lock) != 0,
            ["droneRestrict"] = (state.Restrictions & TournamentRestrictions.Drones) != 0,
        };
        if (state.StartsAt is long starts)
        {
            fields["matchStartTime"] = starts;
        }
        return fields;
    }

    private static BlueList<object?[]> Roster(IEnumerable<TournamentPilot> pilots) =>
        new(
            pilots
                .Select(pilot =>
                    new object?[]
                    {
                        pilot.Id,
                        pilot.ShipTypeId,
                        pilot.ShipId,
                        pilot.LocationId,
                        pilot.Points,
                        new BlueList<string>(pilot.Errors),
                    }
                )
                .ToArray()
        );
}
