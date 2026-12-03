using System.Text.Json.Serialization;

namespace Eden.Modding;

public sealed record ModSystemSecurity([property: JsonRequired] int SystemId, [property: JsonRequired] double Security)
{
    public const string PackagePath = "system-security.json";
    public const int MaximumSystems = 1024;
    private const int KnownSystemStart = 30_000_000;
    private const int WormholeSystemStart = 31_000_000;
    private const double MinimumSecurity = -1;
    private const double MaximumSecurity = 1;

    public static void Validate(IReadOnlyList<ModSystemSecurity> changes)
    {
        if (changes.Count is < 1 or > MaximumSystems)
        {
            throw new InvalidDataException($"Specify from 1 to {MaximumSystems} system security changes in a mod package.");
        }
        HashSet<int> systems = [];
        foreach (var change in changes)
        {
            if (
                change is null
                || change.SystemId is < KnownSystemStart or >= WormholeSystemStart
                || !double.IsFinite(change.Security)
                || change.Security is < MinimumSecurity or > MaximumSecurity
                || !systems.Add(change.SystemId)
            )
            {
                throw new InvalidDataException("Each known-space system must have one finite security value from -1 through 1.");
            }
        }
    }
}
