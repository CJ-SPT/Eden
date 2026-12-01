namespace Eden.Gameplay.Flight;

public interface IMobileObservatoryMaintenance
{
    void Advance(long now);
}

public static class MobileObservatoryRules
{
    // Build 3662168 type/group and the cloak stabilization dbuff collection.
    public const int TypeId = 58904;
    public const int GroupId = 4107;
    public const int CloakStabilizationCollection = 2113;
}
