namespace Eden.Gameplay.Structures;

public sealed record UpwellMarketFee(long GroupId, long BasisPoints);

public interface IUpwellMarketFees
{
    // Build 3662168 structures.settings stores market tax as 0–11.5 percentage points.
    const long MaximumBasisPoints = 1150;
    const int BasisPointsPerPercent = 100;
    IReadOnlyList<UpwellMarketFee> Read(long pilotId, long profileId);
    IReadOnlyDictionary<long, decimal> Quotes(long pilotId, IReadOnlyList<long> structureIds);
    decimal? Quote(long pilotId, long structureId);
}
