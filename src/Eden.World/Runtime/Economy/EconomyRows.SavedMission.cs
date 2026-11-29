using System.Text.Json;
using Eden.Gameplay.Agents;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomySavedMission(
    long Id,
    long? AcceptedAt,
    long AgentId,
    long? ClosedAt,
    double CorporationFraction,
    int DestinationStation,
    long ExpiresAt,
    double FactionFraction,
    long IskCents,
    int Level,
    long LoyaltyPoints,
    int MissionId,
    bool ObjectiveComplete,
    long OfferedAt,
    long PilotId,
    MissionState State,
    bool Storyline,
    int SystemId,
    int Wave,
    double X,
    double Y,
    double Z,
    long BonusIskCents,
    long BonusWindowTicks,
    int ItemRewardTypeId,
    int ItemRewardQuantity,
    int? PickupStation
);

internal sealed partial class ResidentEconomy
{
    private readonly SortedSet<(long DueAt, long MissionId, long PilotId)> _missionExpiries = [];
    private long _earliestMissionExpiry = long.MaxValue;

    internal (long MissionId, long PilotId)[] DueMissionExpiries(long now, int limit)
    {
        if (limit <= 0 || IsLoaded && Volatile.Read(ref _earliestMissionExpiry) > now)
        {
            return [];
        }

        using var scope = _owner.EnterShared("mission expiry deadlines");
        EnsureLoaded();
        return _missionExpiries.TakeWhile(row => row.DueAt <= now).Take(limit).Select(row => (row.MissionId, row.PilotId)).ToArray();
    }

    private void MissionExpiryChanged(EconomySavedMission? before, EconomySavedMission? after)
    {
        var previous = MissionExpiryDeadline(before);
        var current = MissionExpiryDeadline(after);
        if (previous == current)
        {
            return;
        }
        if (previous is { } oldDeadline)
        {
            _missionExpiries.Remove(oldDeadline);
        }
        if (current is { } newDeadline)
        {
            _missionExpiries.Add(newDeadline);
        }
        Volatile.Write(ref _earliestMissionExpiry, _missionExpiries.Count == 0 ? long.MaxValue : _missionExpiries.Min.DueAt);
    }

    private static (long DueAt, long MissionId, long PilotId)? MissionExpiryDeadline(EconomySavedMission? row) =>
        row is { ClosedAt: null, State: MissionState.Offered or MissionState.Accepted, ExpiresAt: < long.MaxValue }
            ? (row.ExpiresAt, row.Id, row.PilotId)
            : null;

    private static void ProjectSavedMission(WorldDbContext world, IReadOnlyList<EconomyChange<EconomySavedMission>> changes)
    {
        // Release each pilot/agent's unique active slot before projecting new offers.
        // A checkpoint may coalesce several completed, cancelled and restarted chain parts.
        foreach (var batch in changes.OrderBy(change => change.Value is { ClosedAt: null } ? 1 : 0).Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(c => c.Value is null).Select(c => c.Key).ToArray();
            if (removed.Length != 0)
            {
                string deleted = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql(
                    $"""
                    DELETE FROM WorldMission
                    WHERE EXISTS (SELECT 1 FROM json_each({deleted}) WHERE
                        WorldMission.Id=json_extract(value,'$.Id')
                    )
                    """
                );
            }
            var rows = batch.Where(c => c.Value is not null).Select(c => c.Value).ToArray();
            if (rows.Length != 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldMission(
                        Id,AcceptedAt,AgentId,ClosedAt,CorporationFraction,DestinationStation,ExpiresAt,FactionFraction,
                        IskCents,Level,LoyaltyPoints,MissionId,ObjectiveComplete,OfferedAt,PilotId,State,Storyline,SystemId,
                        Wave,X,Y,Z,BonusIskCents,BonusWindowTicks,ItemRewardTypeId,ItemRewardQuantity,PickupStation
                    )
                    SELECT
                        json_extract(value,'$.Id'),json_extract(value,'$.AcceptedAt'),json_extract(value,'$.AgentId'),
                        json_extract(value,'$.ClosedAt'),json_extract(value,'$.CorporationFraction'),
                        json_extract(value,'$.DestinationStation'),json_extract(value,'$.ExpiresAt'),
                        json_extract(value,'$.FactionFraction'),json_extract(value,'$.IskCents'),
                        json_extract(value,'$.Level'),json_extract(value,'$.LoyaltyPoints'),
                        json_extract(value,'$.MissionId'),json_extract(value,'$.ObjectiveComplete'),
                        json_extract(value,'$.OfferedAt'),json_extract(value,'$.PilotId'),json_extract(value,'$.State'),
                        json_extract(value,'$.Storyline'),json_extract(value,'$.SystemId'),json_extract(value,'$.Wave'),
                        json_extract(value,'$.X'),json_extract(value,'$.Y'),json_extract(value,'$.Z'),
                        json_extract(value,'$.BonusIskCents'),json_extract(value,'$.BonusWindowTicks'),
                        json_extract(value,'$.ItemRewardTypeId'),json_extract(value,'$.ItemRewardQuantity'),
                        json_extract(value,'$.PickupStation')
                    FROM json_each({values}) WHERE 1
                    ON CONFLICT(Id) DO UPDATE SET
                        AcceptedAt=excluded.AcceptedAt,AgentId=excluded.AgentId,ClosedAt=excluded.ClosedAt,
                        CorporationFraction=excluded.CorporationFraction,DestinationStation=excluded.DestinationStation,
                        ExpiresAt=excluded.ExpiresAt,FactionFraction=excluded.FactionFraction,IskCents=excluded.IskCents,
                        Level=excluded.Level,LoyaltyPoints=excluded.LoyaltyPoints,MissionId=excluded.MissionId,
                        ObjectiveComplete=excluded.ObjectiveComplete,OfferedAt=excluded.OfferedAt,PilotId=excluded.PilotId,
                        State=excluded.State,Storyline=excluded.Storyline,SystemId=excluded.SystemId,Wave=excluded.Wave,
                        X=excluded.X,Y=excluded.Y,Z=excluded.Z,
                        BonusIskCents=excluded.BonusIskCents,BonusWindowTicks=excluded.BonusWindowTicks,
                        ItemRewardTypeId=excluded.ItemRewardTypeId,ItemRewardQuantity=excluded.ItemRewardQuantity,
                        PickupStation=excluded.PickupStation
                    """
                );
            }
        }
    }
}
