using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

internal static class SessionLanguage
{
    internal const string DefaultId = "EN";

    internal static string? Read(object? value)
    {
        if (value is not (string or byte[]))
        {
            return null;
        }
        string id = BlueRead.Text(value).Trim().ToUpperInvariant();
        // Build 3662168 langutils.langconst defines these languages. The MLS IDs are the uppercase short codes.
        return id switch
        {
            "EN-US" => DefaultId,
            "DE" or DefaultId or "ES" or "FR" or "IT" or "JA" or "KO" or "PT" or "RU" or "ZH" => id,
            _ => null,
        };
    }
}
