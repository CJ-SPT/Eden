namespace Eden.Gameplay.Flight;

public enum SafeLogoffBlocker
{
    AlreadyInProgress,
    NotInSpace,
    WeaponsTimer,
    PvpTimer,
    PveTimer,
    Fleet,
    Cloaked,
    ActiveModules,
    ActiveProbes,
    Drones,
    Fighters,
    Targeted,
    Targeting,
    Moving,
    Warping,
    SelfDestruct,
    Invulnerable,
    Abyssal,
    Activity,
    Jettison,
    CargoScooped,
    Launching,
    LeavingSystem,
}

public static class SafeLogoffRules
{
    public const long CountdownTicks = 30 * TimeSpan.TicksPerSecond;
}
