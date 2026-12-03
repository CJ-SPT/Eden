namespace Eden.Gameplay.Localization;

public sealed record LocalizationTextOptions(string? Path);

public sealed record LocalizationTextPatch(
    IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>> Messages,
    IReadOnlyDictionary<string, int> Labels
);

public interface ILocalizationText
{
    LocalizationTextPatch? Read(IReadOnlyDictionary<string, string> sourceHashes);
    bool Reload();
}
