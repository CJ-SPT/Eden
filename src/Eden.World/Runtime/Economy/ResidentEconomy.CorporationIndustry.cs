using Eden.Gameplay.Industry;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private const int MaximumCorporationJobUpdates = 1_024;
    private readonly Dictionary<int, Queue<(long? Actor, CorporationIndustryJobUpdate Job)>> _corporationJobUpdates = [];
    private long _corporationJobRevision;
    internal long CorporationJobRevision => _corporationJobRevision;

    private void RecordCorporationJobChange(EconomyIndustryJob? before, EconomyIndustryJob? after)
    {
        if (
            _live is null
            || after?.CorporationId is not int corporation
            || before is not null && before.Status == after.Status && before.SuspendedAt.HasValue == after.SuspendedAt.HasValue
        )
        {
            return;
        }
        if (!_corporationJobUpdates.TryGetValue(corporation, out var updates))
        {
            updates = new();
            _corporationJobUpdates.Add(corporation, updates);
        }
        if (updates.Count == MaximumCorporationJobUpdates)
        {
            updates.Dequeue();
        }
        var status = after.Status == IndustryJobStatus.Installed && after.SuspendedAt.HasValue ? IndustryJobStatus.Paused : after.Status;
        int? successful = status == IndustryJobStatus.Delivered ? after.SuccessfulRuns ?? after.Runs : null;
        updates.Enqueue(
            (
                before is null ? after.PilotId : after.CompletedBy,
                new(++_corporationJobRevision, after.Id, corporation, after.BlueprintId, after.PilotId, status, successful)
            )
        );
    }

    internal CorporationIndustryJobUpdates CorporationJobUpdates(int corporation, long pilot, long? after) =>
        new(
            _corporationJobRevision,
            after is not long revision
            || revision == _corporationJobRevision
            || !_corporationJobUpdates.TryGetValue(corporation, out var rows)
                ? []
                : rows.Where(row => row.Job.Revision > revision && row.Actor != pilot).Select(row => row.Job).ToArray()
        );
}
