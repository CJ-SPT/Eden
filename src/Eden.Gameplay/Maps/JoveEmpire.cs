namespace Eden.Gameplay.Maps;

public static class JoveEmpire
{
    // Region identities in the build 3662168 map catalog.
    private const int UuaF4 = 10000004;
    private const int J7hzF = 10000017;
    private const int A821A = 10000019;

    public static bool ContainsRegion(int regionId) => regionId is UuaF4 or J7hzF or A821A;
}
