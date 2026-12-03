using System.Globalization;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Chat;

[Injectable]
internal sealed class PlayerAbuseReportHandler(IPlayerAbuseReports reports) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        PlayerAbuseKind? kind = (service, method) switch
        {
            ("ingamereport", "report_exploit_abuse") => PlayerAbuseKind.ExploitAbuse,
            ("ingamereport", "report_gambling") => PlayerAbuseKind.Gambling,
            ("ingamereport", "report_inappropriate_character_name") => PlayerAbuseKind.InappropriateCharacterName,
            ("ingamereport", "report_inappropriate_language") => PlayerAbuseKind.InappropriateLanguage,
            ("ingamereport", "report_macro_use") => PlayerAbuseKind.MacroUse,
            ("ingamereport", "report_offensive_mail") => PlayerAbuseKind.OffensiveMail,
            ("ingamereport", "report_other") => PlayerAbuseKind.Other,
            ("ingamereport", "report_questionable_transaction") => PlayerAbuseKind.QuestionableTransaction,
            ("userSvc", "ReportBot") => PlayerAbuseKind.Botting,
            ("userSvc", "ReportISKSpammer") => PlayerAbuseKind.IskSpam,
            _ => null,
        };
        if (kind is null)
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Player reports do not accept keywords.");
            }
            reports.File(context.AccountId, context.Pilot.PilotId, Read(kind.Value, args));
            return service == "userSvc" ? true : PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    // Build 3662168 reportSvc, infoContentBase and chat_service send three distinct evidence shapes.
    private static PlayerAbuseSubmission Read(PlayerAbuseKind kind, object?[] args) =>
        (kind, args) switch
        {
            (PlayerAbuseKind.InappropriateLanguage, [long target, var comments, var time, var channel, var content]) => new(
                target,
                kind,
                BlueRead.Text(comments),
                new(BlueRead.Text(channel), BlueRead.Text(time), LatestEvidence(BlueRead.Text(content)))
            ),
            (
                PlayerAbuseKind.IskSpam,
                [long target, var channel, List<object?> { Count: <= PlayerAbuseReportRules.MaximumSpamLines } lines]
            ) => new(target, kind, "", new(Channel(channel), null, SpamEvidence(lines))),
            (PlayerAbuseKind.Botting, [long target]) => new(target, kind, ""),
            (
                not (PlayerAbuseKind.InappropriateLanguage or PlayerAbuseKind.IskSpam or PlayerAbuseKind.Botting),
                [long target, var comments]
            ) => new(target, kind, BlueRead.Text(comments)),
            _ => throw new InvalidDataException("Choose a player and the report details supplied by the client."),
        };

    private static string Channel(object? value) =>
        value switch
        {
            long number => number.ToString(CultureInfo.InvariantCulture),
            object?[] { Length: 2 } fields when fields[0] is string or byte[] && fields[1] is long number => string.Create(
                CultureInfo.InvariantCulture,
                $"{BlueRead.Text(fields[0])}:{number}"
            ),
            object?[] { Length: 1 } fields when fields[0] is object?[] { Length: 2 } pair => Channel(pair),
            _ => BlueRead.Text(value),
        };

    private static string LatestEvidence(string content)
    {
        int start = content.Length - PlayerAbuseReportRules.MaximumEvidence;
        if (start <= 0)
        {
            return content;
        }
        return content[(start + (char.IsLowSurrogate(content[start]) ? 1 : 0))..];
    }

    private static string SpamEvidence(List<object?> lines)
    {
        // The native spam client sends the newest line first. Validate every element and keep that ordering.
        string evidence = string.Join('\n', lines.Select(BlueRead.Text).Select(FirstEvidence));
        return FirstEvidence(evidence);
    }

    private static string FirstEvidence(string content)
    {
        int end = PlayerAbuseReportRules.MaximumEvidence;
        if (content.Length <= end)
        {
            return content;
        }
        return content[..(end - (char.IsHighSurrogate(content[end - 1]) ? 1 : 0))];
    }
}
