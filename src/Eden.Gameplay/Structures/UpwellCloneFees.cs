namespace Eden.Gameplay.Structures;

public sealed record UpwellCloneFee(long GroupId, long Isk);

public interface IUpwellCloneFees
{
    const long MaximumIsk = 100_000_000;

    IReadOnlyList<UpwellCloneFee> Read(long pilotId, long profileId);
    void Save(long pilotId, long profileId, IReadOnlyList<UpwellCloneFee> fees);
    long? Quote(long pilotId, long structureId);
    IReadOnlyDictionary<long, long> Quotes(long pilotId, IReadOnlyList<long> structureIds);
}
