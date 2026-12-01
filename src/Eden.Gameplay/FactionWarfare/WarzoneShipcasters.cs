using System.Collections.Immutable;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;

namespace Eden.Gameplay.FactionWarfare;

public sealed record ShipcasterLandingPad(long Id, int SystemId, MilitiaFaction Faction, long? LinkedAt, bool Disrupted);

public sealed record ShipcasterWindow(ShipcasterLandingPad? Pad, long StartsAt, long EndsAt);

public enum ShipcasterPadState
{
    Linked,
    Disrupted,
}

public sealed record ShipcasterContact(
    ImmutableArray<ShipcasterWindow> Windows,
    ShipcasterLandingPad? ActivePad,
    ShipcasterPadState? PadState
)
{
    public bool SameState(ShipcasterContact other) =>
        ActivePad == other.ActivePad && PadState == other.PadState && Windows.SequenceEqual(other.Windows);
}

public readonly record struct ShipcasterJump(long LauncherId, int DestinationSystemId, long LandingPadId);

public sealed record ShipcasterTransit(
    ShipcasterJump Jump,
    StaticSpaceObject LandingPad,
    FlightSystem System,
    ShipcasterWindow Window,
    long RequestedAt
);

public interface IWarzoneShipcasters
{
    IReadOnlyList<MilitiaFaction> Factions();
    IReadOnlyList<ShipcasterLandingPad> LandingPads(MilitiaFaction? faction);
    IReadOnlyList<StaticSpaceObject> Contacts(int systemId);
    ShipcasterTransit Prepare(long pilotId, long shipId, ShipcasterJump jump);
    DockedPilot Transfer(long pilotId, long shipId, ShipcasterTransit transit);
}

public static class WarzoneShipcasterRules
{
    // Build 3662168 shipcaster.shipcasterConst and inventorycommon.const.
    public const double ActivationRange = 5_000;
    public const int LauncherGroup = 4549;
    public const int LandingPadGroup = 4547;
    public const int MaximumLinks = 3;
    public const long ActiveDuration = 60 * TimeSpan.TicksPerSecond;
    public const long IdleDuration = 60 * TimeSpan.TicksPerSecond;

    public static ImmutableArray<ShipcasterWindow> Windows(IReadOnlyList<ShipcasterLandingPad> pads, long now)
    {
        if (pads.Count == 0)
        {
            return [new(null, 0, long.MaxValue)];
        }
        const long slot = ActiveDuration + IdleDuration;
        long current = now / slot;
        if (now >= current * slot + ActiveDuration)
        {
            current++;
        }
        var windows = ImmutableArray.CreateBuilder<ShipcasterWindow>(pads.Count);
        for (int offset = 0; offset < pads.Count; offset++)
        {
            long sequence = current + offset;
            long start = sequence * slot;
            windows.Add(new(pads[(int)(sequence % pads.Count)], start, start + ActiveDuration));
        }
        return windows.MoveToImmutable();
    }

    // The pinned launcher selects targets strictly between its advertised wall-clock boundaries.
    public static ShipcasterWindow? ActiveWindow(ImmutableArray<ShipcasterWindow> windows, long now) =>
        windows.FirstOrDefault(window => window.Pad is not null && IsOpen(window, now));

    public static bool IsOpen(ShipcasterWindow window, long now) => window.StartsAt < now && now < window.EndsAt;
}
