using Eden.Gameplay.Support;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Support;

internal static class LocalPetitionCategories
{
    private const long CategoryGroup = 1000;
    private const string English = "en-us";

    // Build 3662168 client/petitionproperties IDs and their native label IDs.
    internal const int CharacterPicker = 7;
    internal const int OwnedCharacter = 8;
    internal const int CharacterPickerLabel = 62184;
    internal const int OwnedCharacterLabel = 62185;

    internal static readonly BlueModel Categories = new BlueList<PetitionCategoryRow>([
        new(PetitionCategory.Gameplay, "Gameplay help"),
        new(PetitionCategory.Account, "Eden account help"),
    ]);

    internal static readonly BlueModel Hierarchy = new PetitionCategoryTree();

    private sealed record PetitionCategoryTree : BlueModel
    {
        public override object ToBlue() =>
            new object?[]
            {
                new BlueMap<long, object?[]>(
                    new Dictionary<long, object?[]> { [CategoryGroup] = [new BlueUnicode("Eden support"), English] }
                ),
                new BlueMap<long, BlueModel>(
                    new Dictionary<long, BlueModel>
                    {
                        [CategoryGroup] = new BlueMap<PetitionCategory, object?[]>(
                            new Dictionary<PetitionCategory, object?[]>
                            {
                                [PetitionCategory.Gameplay] = [new BlueUnicode("Gameplay help"), English],
                                [PetitionCategory.Account] = [new BlueUnicode("Eden account help"), English],
                            }
                        ),
                    }
                ),
                new BlueMap<PetitionCategory, BlueUnicode>(
                    new Dictionary<PetitionCategory, BlueUnicode>
                    {
                        [PetitionCategory.Gameplay] = new("Describe the issue you encountered in the hosted world."),
                        [PetitionCategory.Account] = new(
                            "Choose an owned pilot and describe the local account issue. Omit passwords and access codes."
                        ),
                    }
                ),
                BlueEmpty.IndexedDictionary,
            };
    }

    private sealed record PetitionCategoryRow(PetitionCategory Category, string Name) : BlueModel
    {
        public override object ToBlue() =>
            new BlueInstance(
                "utillib.KeyVal",
                new Dictionary<string, object?> { ["categoryID"] = (int)Category, ["displayName"] = new BlueUnicode(Name) }
            );
    }
}

internal sealed record PetitionRow(SupportPetition Value) : BlueModel
{
    public override object ToBlue()
    {
        var content = Value.Content;
        var rating = content.Rating;
        return new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["petitionID"] = Value.Id,
                ["petitionerID"] = Value.PetitionerId,
                ["categoryID"] = (int)content.Category,
                ["subject"] = PetitionText.Plain(content.Subject),
                ["petition"] = PetitionText.Plain(content.Text),
                ["email"] = "",
                ["createDate"] = Value.CreatedAt,
                ["touchDate"] = Value.ModifiedAt,
                ["claimed"] = Value.AssigneeId.HasValue ? 1 : 0,
                ["closed"] = Value.Status == PetitionStatus.Open ? 0 : 1,
                ["deleted"] = Value.Status == PetitionStatus.Deleted ? 1 : 0,
                ["updated"] = content.Messages.LastOrDefault(message => !message.Comment)?.Staff == true ? 1 : 0,
                ["escalatesTo"] = Value.Queue == PetitionQueue.General ? (int)PetitionQueue.Escalated : null,
                ["rateable"] = Value.Status == PetitionStatus.Closed && Value.AssigneeId.HasValue ? 1 : 0,
                ["responseTimeRating"] = rating?.Response,
                ["helpfulnessRating"] = rating?.Helpfulness,
                ["attitudeRating"] = rating?.Attitude,
                ["ratingComment"] = PetitionText.Plain(rating?.Comment ?? ""),
                ["ratingDateTime"] = rating?.At,
                ["properties"] = content.Property is { } property
                    ? new BlueMap<int, BlueModel>(
                        new Dictionary<int, BlueModel>
                        {
                            [property.LabelId] = new BlueMap<int, BlueUnicode>(
                                new Dictionary<int, BlueUnicode> { [1] = PetitionText.Plain(property.DisplayValue) }
                            ),
                        }
                    )
                    : null,
            }
        );
    }
}

internal sealed record PetitionMessageRow(PetitionMessage Value) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["petitionID"] = Value.PetitionId,
                ["messageID"] = Value.Id,
                ["senderID"] = Value.SenderId,
                ["sentDate"] = Value.SentAt,
                ["text"] = PetitionText.Plain(Value.Text),
                ["comment"] = Value.Comment ? 1 : 0,
            }
        );
}

internal sealed record PetitionLogRow(PetitionLog Value) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["logDateTime"] = Value.At,
                ["characterID"] = Value.PilotId,
                ["userName"] = new BlueUnicode(""),
                ["eventID"] = (int)Value.Event,
            }
        );
}

internal sealed record PetitionQueueRow(PetitionQueue Queue, string Name) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?> { ["queueID"] = (int)Queue, ["queueName"] = new BlueUnicode(Name) }
        );
}

internal sealed record PetitionPickerRow(long Id, string Name, bool LabelFirst) : BlueModel
{
    public override object ToBlue() =>
        LabelFirst ? new object?[] { PetitionText.Plain(Name), Id } : new object?[] { Id, PetitionText.Plain(Name) };
}

internal static class PetitionText
{
    // The client inserts stored text into rich text controls and adds its own line breaks.
    internal static BlueUnicode Plain(string text) =>
        new(
            text.Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal)
        );
}
