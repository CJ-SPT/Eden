using System.Collections.Concurrent;
using System.Text.Json;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Propulsion;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record WebificationRow(
        long TargetId,
        TackleTargetKind TargetKind,
        long ProbeId,
        long PilotId,
        long SourceShipId,
        int SystemId,
        double SpeedFactor,
        double Radius,
        long StartedAt,
        long ExpiresAt
    );

    private readonly object _webificationDeadlineGate = new();
    private readonly Dictionary<int, SortedSet<(long End, long Target)>> _webificationEnds = [];
    private readonly ConcurrentDictionary<int, int> _webificationProbeSystems = new();

    internal bool HasWebificationProbes(int system) => _webificationProbeSystems.ContainsKey(system);

    private void WebificationProbeChanged(InterdictionRow? before, InterdictionRow? after)
    {
        int? oldSystem = before?.Kind == InterdictionKind.WebificationProbe ? before.SystemId : null;
        int? newSystem = after?.Kind == InterdictionKind.WebificationProbe ? after.SystemId : null;
        if (oldSystem == newSystem)
        {
            return;
        }
        if (oldSystem is int gone && _webificationProbeSystems.AddOrUpdate(gone, 0, (_, count) => count - 1) <= 0)
        {
            _webificationProbeSystems.TryRemove(gone, out _);
        }
        if (newSystem is int added)
        {
            _webificationProbeSystems.AddOrUpdate(added, 1, (_, count) => count + 1);
        }
    }

    internal long[] DueWebifications(int? system, long now)
    {
        lock (_webificationDeadlineGate)
        {
            if (system is int id)
            {
                return _webificationEnds.TryGetValue(id, out var due) && due.Min.End <= now ? ReadDue(due, now) : [];
            }
            List<long>? targets = null;
            foreach (var deadlines in _webificationEnds.Values)
            {
                if (deadlines.Min.End <= now)
                {
                    (targets ??= []).AddRange(ReadDue(deadlines, now));
                }
            }
            return targets?.ToArray() ?? [];
        }

        static long[] ReadDue(SortedSet<(long End, long Target)> deadlines, long time) =>
            deadlines.TakeWhile(row => row.End <= time).Select(row => row.Target).ToArray();
    }

    private void WebificationChanged(WebificationRow? before, WebificationRow? after)
    {
        lock (_webificationDeadlineGate)
        {
            if (before is not null && _webificationEnds.TryGetValue(before.SystemId, out var previous))
            {
                previous.Remove((before.ExpiresAt, before.TargetId));
                if (previous.Count == 0)
                {
                    _webificationEnds.Remove(before.SystemId);
                }
            }
            if (after is not null)
            {
                if (!_webificationEnds.TryGetValue(after.SystemId, out var current))
                {
                    _webificationEnds.Add(after.SystemId, current = []);
                }
                current.Add((after.ExpiresAt, after.TargetId));
            }
        }
        RevisePlayerEwarTarget((after ?? before!).TargetId, checked(++_effectRevision));
    }

    private void RegisterWebifications() =>
        Register(
            new EconomyTable<SavedWebification, WebificationRow>(
                "SavedWebification",
                row => new(row.TargetId),
                row =>
                    new(
                        row.TargetId,
                        row.TargetKind,
                        row.ProbeId,
                        row.PilotId,
                        row.SourceShipId,
                        row.SystemId,
                        row.SpeedFactor,
                        row.Radius,
                        row.StartedAt,
                        row.ExpiresAt
                    ),
                row => new SavedWebification
                {
                    TargetId = row.TargetId,
                    TargetKind = row.TargetKind,
                    ProbeId = row.ProbeId,
                    PilotId = row.PilotId,
                    SourceShipId = row.SourceShipId,
                    SystemId = row.SystemId,
                    SpeedFactor = row.SpeedFactor,
                    Radius = row.Radius,
                    StartedAt = row.StartedAt,
                    ExpiresAt = row.ExpiresAt,
                },
                ProjectWebifications,
                "TargetId,TargetKind,ProbeId,PilotId,SourceShipId,SystemId,SpeedFactor,Radius,StartedAt,ExpiresAt",
                reader =>
                    new(
                        reader.GetInt64(1),
                        (TackleTargetKind)reader.GetInt32(2),
                        reader.GetInt64(3),
                        reader.GetInt64(4),
                        reader.GetInt64(5),
                        reader.GetInt32(6),
                        reader.GetDouble(7),
                        reader.GetDouble(8),
                        reader.GetInt64(9),
                        reader.GetInt64(10)
                    ),
                row => new(row.TargetId),
                changed: WebificationChanged,
                primaryColumn: "TargetId",
                rowIdIsKey: true
            )
        );

    private static void ProjectWebifications(WorldDbContext world, IReadOnlyList<EconomyChange<WebificationRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(row => row.Value is null).Select(row => row.Key.Id));
            string values = JsonSerializer.Serialize(batch.Where(row => row.Value is not null).Select(row => row.Value));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM SavedWebification WHERE TargetId IN (SELECT value FROM json_each({removed}));
                INSERT INTO SavedWebification(
                    TargetId,TargetKind,ProbeId,PilotId,SourceShipId,SystemId,SpeedFactor,Radius,StartedAt,ExpiresAt
                )
                SELECT value->>'TargetId',value->>'TargetKind',value->>'ProbeId',value->>'PilotId',value->>'SourceShipId',
                    value->>'SystemId',value->>'SpeedFactor',value->>'Radius',value->>'StartedAt',value->>'ExpiresAt'
                FROM json_each({values}) WHERE 1
                ON CONFLICT(TargetId) DO UPDATE SET TargetKind=excluded.TargetKind,ProbeId=excluded.ProbeId,PilotId=excluded.PilotId,
                    SourceShipId=excluded.SourceShipId,SystemId=excluded.SystemId,SpeedFactor=excluded.SpeedFactor,
                    Radius=excluded.Radius,StartedAt=excluded.StartedAt,ExpiresAt=excluded.ExpiresAt;
                """
            );
        }
    }
}
