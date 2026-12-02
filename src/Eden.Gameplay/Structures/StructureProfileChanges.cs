namespace Eden.Gameplay.Structures;

public sealed record StructureProfileChange(
    long ActorId,
    int CorporationId,
    IReadOnlyList<long> ProfileIds,
    IReadOnlyList<int> AffectedSystems,
    bool DirectoryChanged
);

public interface IStructureProfileChangeEvents
{
    void Publish(StructureProfileChange change);
}
