using System.Text.Json;

namespace Eden.Gameplay.Chat;

public enum ChatWordPolicyKind
{
    Text,
    Search,
}

public sealed class ChatWordPolicy
{
    private readonly IReadOnlyList<string> _text;
    private readonly IReadOnlyList<string> _search;

    private ChatWordPolicy(IReadOnlyList<string> text, IReadOnlyList<string> search)
    {
        _text = text;
        _search = search;
    }

    public IReadOnlyList<string> Terms(ChatWordPolicyKind kind) => kind == ChatWordPolicyKind.Search ? _search : _text;

    public bool Allows(ChatWordPolicyKind kind, string text) =>
        !Terms(kind).Any(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));

    public static ChatWordPolicy Read(string? blocked, string? search) => new(ReadTerms(blocked), ReadTerms(search));

    private static IReadOnlyList<string> ReadTerms(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }
        var terms = JsonSerializer.Deserialize<string?[]>(json);
        if (terms is null || terms.Any(term => string.IsNullOrWhiteSpace(term) || term.Any(char.IsControl)))
        {
            throw new InvalidDataException("The word policy must contain a JSON array of nonempty text terms.");
        }
        return terms.Select(term => term!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
