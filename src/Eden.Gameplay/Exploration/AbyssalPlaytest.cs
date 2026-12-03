using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Exploration;

public sealed record AbyssalPlaytestOptions(bool Enabled = false);

public readonly record struct AbyssalPlaytestPilot(long AccountId, long PilotId, long ShipId, long SessionId = 0);

public sealed record AbyssalPlaytestPreview(long ContentId, long EntryId, string Plan);

public interface IAbyssalPlaytest
{
    bool Reserved { get; }
    bool Occupied { get; }
    bool Owns(AbyssalPlaytestPilot pilot);
    AbyssalPlaytestPreview? Read(AbyssalPlaytestPilot pilot);
    DockedPilot Enter(AbyssalPlaytestPilot pilot);
    AbyssalPlaytestPreview Generate(AbyssalPlaytestPilot pilot, string? plan);
    DockedPilot MoveToRoom(AbyssalPlaytestPilot pilot, long markerId);
    DockedPilot? Return(AbyssalPlaytestPilot pilot, bool reset = false);
    DockedPilot? ReadRestored(AbyssalPlaytestPilot pilot);
    void ExpireOffline(bool recovering = false);
    IReadOnlyList<StaticSpaceObject> Objects();
}

public static class AbyssalPlaytestRules
{
    // Build 3662168 AbyssalContentToolWindow.tr_to_abyss_space explicitly selects AD001.
    public const int SystemId = 32_000_001;
    public const long FirstMarkerId = 6_202_000_000_000;
    public const long MarkerLimit = 6_203_000_000_000;
    public const long Duration = 10 * TimeSpan.TicksPerMinute;
    public const int MaximumPlanLength = 4096;

    public static bool IsMarker(long id) => id is >= FirstMarkerId and < MarkerLimit;
}
