using Eden.Gameplay.Capsuleers;
using Eden.Infrastructure.Diagnostics;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerScheduler
{
    private const int MaximumSubwarpWorkers = 4;

    private readonly record struct SubwarpPreparation(
        CapsuleerJob Job,
        long At,
        int System,
        CapsuleerMiner Miner,
        CapsuleerMiner.SubwarpInput Input
    );

    private sealed class SubwarpBatch(List<SubwarpPreparation> work)
    {
        internal List<SubwarpPreparation> Work { get; } = work;
        internal CapsuleerMiner.SubwarpResult?[] Results { get; } = new CapsuleerMiner.SubwarpResult?[work.Count];
    }

    internal long ParallelSubwarpBatches { get; private set; }
    internal long ParallelSubwarpSamples { get; private set; }

    private SubwarpBatch? CaptureSubwarpBatch(HumanActivitySnapshot activity, int backgroundActions)
    {
        if (!activity.Active || _queue.NextJob?.Action != CapsuleerAction.Arrival || Environment.ProcessorCount < 2)
        {
            return null;
        }
        int limit = Math.Min(Math.Min(MaximumSubwarpWorkers, Environment.ProcessorCount), backgroundActions);
        SubwarpPreparation? first = null;
        List<SubwarpPreparation>? work = null;
        int examined = 0;
        foreach (var (job, at) in _queue.DueSafetyChecks(activity.ElapsedTicks))
        {
            if (examined++ == limit)
            {
                break;
            }
            if (
                job.Action != CapsuleerAction.Arrival
                || !_locations.TryGetValue(job.PilotId, out int system)
                || activity.ActiveSystems.Contains(system)
                || first?.System == system
                || work?.Exists(item => item.System == system) == true
                || !_miners.TryGetValue(job.PilotId, out var miner)
                || miner.CaptureSubwarp(at) is not { } input
            )
            {
                continue;
            }
            SubwarpPreparation candidate = new(job, at, system, miner, input);
            if (first is { } captured)
            {
                work ??= new(limit) { captured };
                work.Add(candidate);
            }
            else
            {
                first = candidate;
            }
        }
        return work is null ? null : new(work);
    }

    private CapsuleerBatch RunPreparedSubwarp(
        SubwarpBatch batch,
        int destinyStamp,
        int maximumActions,
        long started,
        CancellationToken token
    )
    {
        using (SessionPerformance.Phase("traffic.prepareSubwarp"))
        {
            // Only immutable motion inputs cross threads. Publication still runs in deadline order under the owner.
            using var flow = ExecutionContext.IsFlowSuppressed() ? (AsyncFlowControl?)null : ExecutionContext.SuppressFlow();
            Parallel.For(
                0,
                batch.Work.Count,
                new ParallelOptions { MaxDegreeOfParallelism = batch.Work.Count, CancellationToken = token },
                index =>
                {
                    try
                    {
                        batch.Results[index] = CapsuleerMiner.CalculateSubwarp(batch.Work[index].Input);
                    }
                    catch (Exception error)
                        when (error is InvalidDataException or InvalidOperationException or ArgumentException or OverflowException)
                    {
                        // The ordinary safety check owns error handling if this input is still current.
                    }
                }
            );
        }
        token.ThrowIfCancellationRequested();
        using var owner = synchronization.Enter("traffic maintenance");
        token.ThrowIfCancellationRequested();
        ParallelSubwarpBatches++;
        return RunCore(
            destinyStamp,
            maximumActions,
            PrepareMembership(),
            turnStarted: started,
            mayExecute: static _ => false,
            preparedSubwarp: batch
        );
    }

    private bool? ApplyPreparedSubwarp(SubwarpBatch? batch, CapsuleerJob job, long at, int system, CapsuleerMiner miner)
    {
        if (batch is null)
        {
            return null;
        }
        for (int index = 0; index < batch.Work.Count; index++)
        {
            var work = batch.Work[index];
            if (
                work.Job == job
                && work.At == at
                && work.System == system
                && ReferenceEquals(work.Miner, miner)
                && batch.Results[index] is { } result
            )
            {
                using var owner = Live?.Enter("prepared miner movement", system);
                if (!miner.SubwarpIsQuiet(at))
                {
                    return false;
                }
                bool? published = miner.ApplySubwarp(work.Input, result);
                if (published is true)
                {
                    ParallelSubwarpSamples++;
                }
                return published ?? miner.Sample(at);
            }
        }
        return null;
    }
}
