namespace Eden.Gameplay.Inventory;

public enum CargoContainerAnchorState
{
    Unanchored,
    Anchoring,
    Anchored,
    Unanchoring,
}

public static class CargoContainerAnchorRules
{
    // Build 3662168 appConst.maxConfigureDistance and dogma for secure cargo containers.
    public const double ConfigurationRange = 5000;
    public const int AnchoringSkill = 11584;

    // EVE.js cargoContainerRuntime uses displayed security and the same delay for both effects.
    private const double MaximumDisplayedSecurity = 0.7;
    public const long AnchoredLifetime = 30 * TimeSpan.TicksPerDay;
    private const long DefaultTransitionDuration = TimeSpan.TicksPerMinute;

    public static bool IsFixed(CargoContainerAnchorState? state) =>
        state is CargoContainerAnchorState.Anchored or CargoContainerAnchorState.Unanchoring;

    public static bool CanConfigure(double security) =>
        double.IsFinite(security) && Math.Round(security, 1, MidpointRounding.AwayFromZero) <= MaximumDisplayedSecurity;

    public static long Duration(double milliseconds) =>
        double.IsFinite(milliseconds) && milliseconds >= 1
            ? checked((long)milliseconds * TimeSpan.TicksPerMillisecond)
            : DefaultTransitionDuration;
}
