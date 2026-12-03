using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Chat;

[Injectable]
internal sealed class BannedWordsHandler(ChatWordPolicy policy) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "bannedwords" || method is not ("fetch_regexes" or "check_words_allowed" or "check_search_words_allowed"))
        {
            return PilotCallResult.Unsupported;
        }
        if (arguments is not object?[] args)
        {
            return new PilotCallResult.Failure("Invalid word policy arguments.");
        }
        try
        {
            return method == "fetch_regexes"
                ? Fetch(args, keywords)
                : Check(method == "check_search_words_allowed" ? ChatWordPolicyKind.Search : ChatWordPolicyKind.Text, args, keywords);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Fetch(object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [var selector] || keywords is { Count: > 0 })
        {
            throw new InvalidDataException("Choose a word policy list.");
        }
        var kind = BlueRead.Text(selector) switch
        {
            "blocked" => ChatWordPolicyKind.Text,
            "intercepted" => ChatWordPolicyKind.Search,
            _ => throw new InvalidDataException("Unknown word policy list."),
        };
        return new BlueList<WordPattern>(policy.Terms(kind).Select(term => new WordPattern("(?iu)" + Regex.Escape(term))).ToArray());
    }

    private PilotCallResult Check(ChatWordPolicyKind kind, object?[] args, Dictionary<string, object?>? keywords)
    {
        string error = kind == ChatWordPolicyKind.Search ? "SearchStringContainsBannedWord" : "LocationNameInvalidBannedWord";
        if (keywords is { Count: > 0 })
        {
            if (keywords.Count != 1 || !keywords.TryGetValue("err_message", out var name))
            {
                throw new InvalidDataException("Invalid word policy options.");
            }
            string requested = BlueRead.Text(name);
            if (requested is not ("SearchStringContainsBannedWord" or "LocationNameInvalidBannedWord" or "ChatContentInvalidBannedWords"))
            {
                throw new InvalidDataException("Unknown word policy message.");
            }
            error = requested;
        }
        var texts = args.Select(BlueRead.Text).ToArray();
        return texts.All(text => policy.Allows(kind, text))
            ? PilotCallResult.None
            : new PilotCallResult.NamedFailure(error, BlueEmpty.Dictionary);
    }
}

internal sealed record WordPattern(string Pattern) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["regex"] = new BlueUnicode(Pattern),
            ["hash"] = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Pattern))).ToLowerInvariant(),
        };
}
