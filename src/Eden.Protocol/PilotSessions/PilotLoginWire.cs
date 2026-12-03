using System.Security.Cryptography;
using Eden.Gameplay.Chat;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;

namespace Eden.Protocol.PilotSessions;

internal static class PilotLoginWire
{
    public static void ValidateCommand(byte[] command)
    {
        var fields = BlueRead.Tuple(BlueMarshal.Decode(command), 3);
        if (fields[0] is not null || BlueMarshal.Text(fields[1]) != "VK")
        {
            throw new InvalidDataException("Expected a local login request.");
        }
    }

    public static byte[] HashArgument(byte[] value) => SHA256.HashData(BlueMarshal.Encode(new object?[] { value }));
}

internal sealed record LoginKeyExchange(byte[] SessionKey, byte[] SessionIv)
{
    public static LoginKeyExchange Read(object? value)
    {
        var exchange = BlueRead.Tuple(value, 2);
        var keys = BlueRead.Fields(exchange[1]);
        return new(BlueRead.Bytes(keys["crypting_sessionkey"]), BlueRead.Bytes(keys["crypting_sessioniv"]));
    }
}

internal sealed record LoginCredentials(byte[] Challenge, string Ticket, string LanguageId)
{
    public static LoginCredentials Read(object? value)
    {
        var fields = BlueRead.Tuple(value, 2);
        var credentials = BlueRead.Fields(fields[1]);
        return new(
            BlueRead.Bytes(fields[0]),
            BlueMarshal.Text(credentials["user_sso_token"]),
            SessionLanguage.Read(credentials.GetValueOrDefault("user_languageid")) ?? SessionLanguage.DefaultId
        );
    }
}

internal sealed record LoginProof(byte[] ResponseHash)
{
    public static LoginProof Read(object? value) => new(BlueRead.Bytes(BlueRead.Tuple(value, 3)[0]));
}

internal sealed record LoginChallenge(
    byte[] Challenge,
    SignedSettings Expression,
    byte[] ResponseHash,
    bool PlayerBounties = false,
    bool Ess = false,
    ChatWordPolicy? WordPolicy = null,
    bool EssReserve = false,
    bool? MissionDialogStyle = null
) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            Challenge,
            Expression,
            new Dictionary<string, object?>(),
            new Dictionary<string, object?>
            {
                ["challenge_responsehash"] = ResponseHash,
                ["macho_version"] = 496,
                ["boot_version"] = CompatibilityHandshake.BootVersion,
                ["boot_build"] = CompatibilityHandshake.Build,
                ["boot_codename"] = "V24.01",
                ["boot_region"] = "ccp",
                ["cluster_usercount"] = 1,
                ["proxy_nodeid"] = PilotLogin.NodeId,
                ["user_logonqueueposition"] = 0,
                ["config_vals"] = new ClientGlobalConfiguration(PlayerBounties, Ess, WordPolicy, EssReserve, MissionDialogStyle),
            },
        };
}

internal sealed record ClientGlobalConfiguration(
    bool PlayerBounties = false,
    bool Ess = false,
    ChatWordPolicy? WordPolicy = null,
    bool EssReserve = false,
    bool? MissionDialogStyle = null
) : BlueModel
{
    // Build 3662168 defaults this flag off. Publish Eden's host policy during login so
    // both the Bounty Office window and the old bounty actions honor the suspension.
    public override object ToBlue()
    {
        Dictionary<string, object?> settings = new()
        {
            ["hide_player_bounties"] = PlayerBounties ? 0 : 1,
            ["ess_disabled"] = !Ess,
            ["ess_reserve_disabled"] = !Ess || !EssReserve,
            ["banned_words_enabled"] = WordPolicy?.Terms(ChatWordPolicyKind.Text).Count > 0,
            ["banned_words_search_enabled"] = WordPolicy?.Terms(ChatWordPolicyKind.Search).Count > 0,
        };
        if (MissionDialogStyle is bool enabled)
        {
            settings[MissionDialogStyleHandler.SettingName] = enabled ? "1" : "0";
        }
        return settings;
    }
}

internal sealed record ServerVersionAndBuild : BlueModel
{
    public override object ToBlue() => new object[] { CompatibilityHandshake.BootVersion, CompatibilityHandshake.Build };
}

internal sealed record LoginSession(
    long AccountId,
    long ClientId,
    long Roles = (long)PilotRole.Player,
    string LanguageId = SessionLanguage.DefaultId,
    string ComputerHash = ""
) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["session_init"] = new AccountSessionState(AccountId, Roles, LanguageId),
            ["session_id"] = ClientId,
            ["sessionID"] = ClientId,
            ["clientID"] = ClientId,
            ["access_token"] = "",
            ["computer_hash"] = ComputerHash,
            ["client_hash"] = "Unknown",
        };
}
