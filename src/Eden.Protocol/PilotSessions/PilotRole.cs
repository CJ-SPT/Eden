namespace Eden.Protocol.PilotSessions;

// Build 3662168 carbon/common/script/sys/serviceConst.pyj. These are account roles, not corporation roles.
[Flags]
public enum PilotRole : long
{
    WorldMod = 1L << 12,
    ChatAdministrator = 1L << 21,
    Programmer = 1L << 51,
    QualityAssurance = 1L << 52,
    GameMasterHigh = 1L << 53,
    GameMasterLow = 1L << 54,
    Player = 1L << 61,
    Developer = Player | WorldMod | Programmer | QualityAssurance | GameMasterHigh | GameMasterLow,
}

internal static class PilotRoleWire
{
    // Build 3662168 petition.py gates the staff tabs on ROLE_PETITIONEE.
    private const long Petitionee = 1L << 8;

    internal static long Advertise(long stored) =>
        (stored & (long)(PilotRole.GameMasterLow | PilotRole.GameMasterHigh)) == 0 ? stored : stored | Petitionee;
}
