namespace Eden.Protocol.PilotSessions;

// Build 3662168 carbon/common/script/sys/serviceConst.pyj. These are account roles, not corporation roles.
[Flags]
public enum PilotRole : long
{
    Centurion = 1L << 11,
    WorldMod = 1L << 12,
    Legioneer = 1L << 18,
    ChatAdministrator = 1L << 21,
    Tournament = 1L << 36,
    GameMasterSenior = 1L << 38,
    Programmer = 1L << 51,
    QualityAssurance = 1L << 52,
    GameMasterHigh = 1L << 53,
    GameMasterLow = 1L << 54,
    Content = 1L << 55,
    Administrator = 1L << 56,
    Player = 1L << 61,
    Developer = Player | WorldMod | Programmer | QualityAssurance | GameMasterHigh | GameMasterLow,
}

internal static class PilotRoleWire
{
    // Build 3662168 petition.py gates the staff tabs on ROLE_PETITIONEE.
    private const long Petitionee = 1L << 8;

    internal static long Advertise(long stored, bool tournamentReferee = false)
    {
        // The launcher stores a fixed developer profile. Expose its catalog editor capability at login.
        long roles = stored == (long)PilotRole.Developer ? stored | (long)PilotRole.Content : stored;
        if (tournamentReferee)
        {
            roles |= (long)PilotRole.Tournament;
        }
        return (roles & (long)(PilotRole.GameMasterLow | PilotRole.GameMasterHigh)) == 0 ? roles : roles | Petitionee;
    }
}
