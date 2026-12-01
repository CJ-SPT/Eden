using Eden.Gameplay.Characters;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

internal sealed record CharacterAppearanceSaveRequest(
    long CharacterId,
    object Doll,
    byte[] Portrait,
    bool Full,
    IReadOnlyList<long> ModifierResources,
    long? BackgroundResource
)
{
    private const string RowNamespace = "eve.common.script.paperDoll.paperDollDefinitions.";

    // Build 3662168 character_colorlocations.fsdbinary, color key "skintone".
    private const long SkinToneColorId = 5;

    internal static CharacterAppearanceSaveRequest Read(object?[] arguments, Dictionary<string, object?>? keywords, bool full)
    {
        if (
            BlueRead.Tuple(arguments, 4) is not [long and > 0 and var characterId, { } doll, { } portrait, bool]
            || (keywords is { Count: > 0 } && !(full && keywords.Count == 1 && keywords.GetValueOrDefault("flush") is bool))
        )
        {
            throw new InvalidDataException("Invalid character appearance update arguments.");
        }

        var dollFields = Fields(doll);
        var portraitFields = Fields(portrait);
        ValidateDoll(dollFields);
        ValidatePortrait(portraitFields);
        var modifiers = Rows(dollFields, "modifiers").Cast<PaperDollRow>().Select(row => (long)row.Fields[1]!).ToArray();
        return new(characterId, doll, AvatarWire.Encode(portrait), full, modifiers, (long?)portraitFields["backgroundID"]);
    }

    internal CharacterAppearanceEdit Edit(CharacterPortraitSource? previous, int? gender) =>
        new(
            AvatarWire.Encode(Full ? Doll : CosmeticDoll(previous)),
            Portrait,
            previous?.Appearance,
            Full,
            Full ? gender : null,
            ModifierResources,
            BackgroundResource
        );

    private object CosmeticDoll(CharacterPortraitSource? previous)
    {
        var fields = new Dictionary<string, object?>(Fields(Doll));
        var saved =
            previous?.Appearance is { } stored ? BlueMarshal.Decode(stored)
            : previous is not null ? new CharacterDollReply(previous).ToBlue()
            : null;
        var prior = saved is BlueInstance { State: Dictionary<string, object?> state } ? state : null;
        // The native limited call deliberately omits the sculpt rows. The stored
        // skin tone also belongs to the certificate-backed editor.
        fields["sculpts"] = prior?.GetValueOrDefault("sculpts") as List<object?> ?? [];
        var colors = Rows(fields, "colors").Where(row => !SkinTone(row));
        var priorColors = prior?.GetValueOrDefault("colors") as List<object?> ?? [];
        fields["colors"] = colors.Concat(priorColors.Where(SkinTone)).ToList();
        return new BlueInstance("utillib.KeyVal", fields);
    }

    private static bool SkinTone(object? row) =>
        row is PaperDollRow { Name: RowNamespace + "ColorSelectionRow", Fields: [SkinToneColorId, ..] };

    private static void ValidateDoll(Dictionary<string, object?> fields)
    {
        if (
            fields.Count != 4
            || fields.GetValueOrDefault("appearance") is not PaperDollRow { Name: RowNamespace + "AppearanceRow", Fields: [var hair] }
            || !Number(hair)
            || Rows(fields, "modifiers")
                .Any(row =>
                    row
                        is not PaperDollRow
                        {
                            Name: RowNamespace + "ModifierRow",
                            Fields: [long and > 0, long and > 0, null or (long and >= 0)]
                        }
                )
            || Rows(fields, "sculpts")
                .Any(row =>
                    row is not PaperDollRow { Name: RowNamespace + "SculptingRow", Fields: [long and > 0, var x, var y, var z] }
                    || !(x is null || Number(x))
                    || !(y is null || Number(y))
                    || !(z is null || Number(z))
                )
            || Rows(fields, "colors")
                .Any(row =>
                    row
                        is not PaperDollRow
                        {
                            Name: RowNamespace + "ColorSelectionRow",
                            Fields: [long and > 0, long and >= 0, long and >= 0, var weight, var gloss]
                        }
                    || !Number(weight)
                    || !Number(gloss)
                )
        )
        {
            throw new InvalidDataException("Invalid character appearance rows.");
        }
    }

    private static void ValidatePortrait(Dictionary<string, object?> fields)
    {
        if (
            !Vector(fields, "cameraPosition")
            || !Vector(fields, "cameraPoi")
            || !Number(fields.GetValueOrDefault("cameraFieldOfView"))
            || !fields.TryGetValue("backgroundID", out var background)
            || background is not (null or long)
            || fields.GetValueOrDefault("lightID") is not long
            || fields.GetValueOrDefault("lightColorID") is not long
            || !Number(fields.GetValueOrDefault("lightIntensity"))
            || fields.GetValueOrDefault("poseData") is not Dictionary<string, object?>
        )
        {
            throw new InvalidDataException("Invalid character portrait settings.");
        }
    }

    private static Dictionary<string, object?> Fields(object? value) =>
        value is BlueInstance { Name: "utillib.KeyVal", State: var fields }
            ? BlueRead.Fields(fields)
            : throw new InvalidDataException("Invalid character appearance or portrait.");

    private static List<object?> Rows(Dictionary<string, object?> fields, string key) =>
        fields.GetValueOrDefault(key) as List<object?> ?? throw new InvalidDataException("Invalid character appearance row list.");

    private static bool Number(object? value) => value is long || value is double number && double.IsFinite(number);

    private static bool Vector(Dictionary<string, object?> fields, string key) =>
        BlueRead.Tuple(fields.GetValueOrDefault(key), 3).All(Number);
}
