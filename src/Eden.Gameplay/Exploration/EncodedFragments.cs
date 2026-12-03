namespace Eden.Gameplay.Exploration;

public interface IEncodedFragmentInventory
{
    int? FindReadableType(long pilotId, long itemId);
}

public interface IEncodedFragmentMedia
{
    bool Enabled { get; }
    string? Address(int typeId);
}
