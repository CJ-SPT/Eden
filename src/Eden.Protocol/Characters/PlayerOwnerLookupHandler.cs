using Eden.Gameplay.Alliances;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

[Injectable]
internal sealed class PlayerOwnerLookupHandler(ILocalCharacterSearch search, ICharacterDirectory directory, IUniversalSearch organizations)
    : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "lookupSvc"
            || method is not ("LookupPCOwners" or "LookupNoneNPCAccountOwners" or "LookupEvePlayerCharacters" or "LookupCharacters")
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 } || args is not [var query, long mode] || query is not (string or byte[]) || mode is < 0 or > 3)
            {
                throw new InvalidDataException("Invalid player-owner lookup arguments.");
            }
            string name = BlueRead.Text(query);
            var match = (CharacterSearchMatch)mode;
            var ids = search.Search(name, match);
            var pilots = directory.Read(ids).Where(p => !p.IsNpc);
            if (method is "LookupEvePlayerCharacters" or "LookupCharacters")
            {
                var characters = pilots
                    .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(p => p.Id)
                    .Take(CharacterSearchRules.MaximumResults)
                    .ToArray();
                var affiliations = directory.Affiliations(characters.Select(p => p.Id).ToArray());
                return new BlueList<PlayerCharacterLookupRow>(
                    characters.Select(p => new PlayerCharacterLookupRow(p, affiliations.GetValueOrDefault(p.Id))).ToArray()
                );
            }
            var groups = organizations.PlayerOrganizations(new(name, match));
            return new BlueList<OwnerLookupRow>(
                pilots
                    .Select(p => new SearchEntry(SearchCategory.Character, p.Id, p.Name))
                    .Concat(method == "LookupNoneNPCAccountOwners" ? groups.Where(g => g.Category == SearchCategory.Corporation) : groups)
                    .OrderBy(owner => owner.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(owner => owner.Id)
                    .Take(CharacterSearchRules.MaximumResults)
                    .Select(owner => new OwnerLookupRow(owner))
                    .ToArray()
            );
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record OwnerLookupRow(SearchEntry Owner) : BlueModel
{
    // Build 3662168 inventorycommon.const and the existing owner-table adapter.
    internal const int CharacterGroup = 1;
    internal const int CharacterType = 1373;
    private const int CorporationGroup = 2;
    private const int FactionGroup = 19;
    private const int FactionType = 30;
    private const int AllianceGroup = 32;

    internal static Dictionary<string, object?> Fields(SearchEntry owner)
    {
        var (type, group) = owner.Category switch
        {
            SearchCategory.Corporation => (CorporationRules.CorporationType, CorporationGroup),
            SearchCategory.Alliance => (AllianceRules.AllianceTypeId, AllianceGroup),
            SearchCategory.Faction => (FactionType, FactionGroup),
            _ => (CharacterType, CharacterGroup),
        };
        return new()
        {
            ["ownerID"] = owner.Id,
            ["ownerName"] = new BlueUnicode(owner.Name),
            ["typeID"] = type,
            ["groupID"] = group,
        };
    }

    public override object ToBlue() => new BlueInstance("utillib.KeyVal", Fields(Owner));
}

internal sealed record PlayerCharacterLookupRow(CharacterIdentity Character, CharacterAffiliation Affiliation) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["characterID"] = Character.Id,
                ["characterName"] = new BlueUnicode(Character.Name),
                ["ownerID"] = Character.Id,
                ["ownerName"] = new BlueUnicode(Character.Name),
                ["typeID"] = OwnerLookupRow.CharacterType,
                ["groupID"] = OwnerLookupRow.CharacterGroup,
                ["corporationID"] = Affiliation.CorporationId,
                ["allianceID"] = Affiliation.AllianceId,
            }
        );
}
