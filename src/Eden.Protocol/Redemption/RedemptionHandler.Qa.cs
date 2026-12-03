using Eden.Gameplay.Redemption;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Redemption;

internal sealed partial class RedemptionHandler
{
    private const int QaGrantContext = 1;
    private const long QaGrantRoles = (long)(PilotRole.QualityAssurance | PilotRole.GameMasterLow | PilotRole.GameMasterHigh);
    private static readonly HashSet<string> s_qaKeywords =
    [
        "userID",
        "typeID",
        "quantity",
        "blueprintRuns",
        "blueprintMaterialLevel",
        "blueprintProductivityLevel",
        "expiry",
        "label",
        "description",
        "addedByContext",
        "addedByExtra",
        "available",
        "soulbound",
    ];

    private PilotCallResult CreateQa(PilotCallContext context, object?[] args, Dictionary<string, object?>? options)
    {
        if ((context.Roles & QaGrantRoles) == 0)
        {
            return new PilotCallResult.Failure("Creating QA redeem tokens requires a testing or game master role.");
        }
        if (
            args.Length != 0
            || options is null
            || options.Keys.Any(key => !s_qaKeywords.Contains(key))
            || !Equals(options.GetValueOrDefault("userID"), context.AccountId)
            || options.GetValueOrDefault("typeID") is not (long and > 0 and <= int.MaxValue and var typeId)
            || Integer(options, "addedByContext", QaGrantContext) != QaGrantContext
            || options.GetValueOrDefault("addedByExtra") is not null
        )
        {
            throw new InvalidDataException("Choose a QA reward for your own account.");
        }
        int runs = Integer(options, "blueprintRuns", 0);
        int material = Integer(options, "blueprintMaterialLevel", 0);
        int time = Integer(options, "blueprintProductivityLevel", 0);
        RedeemBlueprint? blueprint = (runs, material, time) == (0, 0, 0) ? null : new(runs == 0 ? -1 : runs, material, time);
        var token = redemption.Grant(
            new(
                context.AccountId,
                $"qa/{Guid.NewGuid():N}",
                (int)typeId,
                Integer(options, "quantity", 1),
                options.TryGetValue("label", out var label) ? BlueRead.Text(label) : "",
                options.TryGetValue("description", out var description) ? BlueRead.Text(description) : "TEST TOKEN",
                ExpiresAt: FileTime(options, "expiry")
            )
            {
                QaOptions = new(
                    FileTime(options, "available"),
                    blueprint,
                    options.TryGetValue("soulbound", out var bound) && BlueRead.Boolean(bound)
                ),
            }
        );
        Changed(context);
        return new RedeemTokenRow(token);
    }

    private static int Integer(Dictionary<string, object?> fields, string key, int fallback) =>
        fields.TryGetValue(key, out var value)
            ? value is long and >= int.MinValue and <= int.MaxValue and var number
                ? (int)number
                : throw new InvalidDataException($"Supply a valid integer for {key}.")
            : fallback;

    private static long? FileTime(Dictionary<string, object?> fields, string key) =>
        fields.GetValueOrDefault(key) switch
        {
            null => null,
            long time when time > 0 => time,
            _ => throw new InvalidDataException($"Supply a valid timestamp for {key}."),
        };
}
