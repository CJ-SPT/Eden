using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

[Injectable]
internal sealed class LegacyLookupHandler(
    IUniversalSearch search,
    INpcCorporationDirectory npcs,
    IPlayerCorporationDirectory corporations,
    ISystemObjects systems
) : ISelectedPilotCallHandler
{
    // Build 3662168 invconst.groupSolarSystem and invconst.typeSolarSystem.
    internal const int SolarSystemGroup = 5;
    internal const int SolarSystemType = 5;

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
            || method
                is not (
                    "LookupCorporations"
                    or "LookupFactions"
                    or "LookupOwners"
                    or "LookupLocationsByGroup"
                    or "LookupKnownLocationsByGroup"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Legacy lookups do not accept keywords.");
            }
            if (method == "LookupLocationsByGroup")
            {
                return Locations(args);
            }
            if (method == "LookupKnownLocationsByGroup")
            {
                return KnownLocations(args);
            }

            var query = ReadQuery(args);
            return method switch
            {
                "LookupCorporations" => Corporations(query),
                "LookupFactions" => new BlueList<FactionLookupRow>(
                    Find(query, SearchCategory.Faction).Select(entry => new FactionLookupRow(entry)).ToArray()
                ),
                _ => Owners(query),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Locations(object?[] args)
    {
        if (args is not [long and > 0 and <= int.MaxValue and var group, ..])
        {
            throw new InvalidDataException("Choose an inventory group to search.");
        }
        var query = ReadQuery(args.AsSpan(1));
        return group == SolarSystemGroup
            ? new BlueList<LocationLookupRow>(
                Find(query, SearchCategory.SolarSystem)
                    .Select(entry => new LocationLookupRow(entry.Name, systems.GetSystem((int)entry.Id)))
                    .ToArray()
            )
            : PilotCallResult.Unsupported;
    }

    private BlueList<LocationLookupRow> KnownLocations(object?[] args)
    {
        if (args is not [long and > 0 and <= int.MaxValue and var group, var name])
        {
            throw new InvalidDataException("Choose a celestial group and a search name.");
        }
        // Build 3662168 searchOld.__Search passes only the group and text to this route.
        CharacterSearchQuery query = new(BlueRead.Text(name), CharacterSearchMatch.PartialTerms);
        return new(search.KnownLocations((int)group, query).Select(result => new LocationLookupRow(result)).ToArray());
    }

    private BlueList<CorporationLookupRow> Corporations(CharacterSearchQuery query)
    {
        var entries = Find(query, SearchCategory.Corporation);
        var npcIds = entries.Where(entry => entry.IsNpc).Select(entry => (int)entry.Id).ToArray();
        var npcDetails = npcIds.Length == 0 ? new Dictionary<int, NpcCorporationInfo>() : npcs.Read(npcIds).ToDictionary(entry => entry.Id);
        var playerNames = corporations
            .Read(entries.Where(entry => !entry.IsNpc).Select(entry => (int)entry.Id).ToArray())
            .ToDictionary(e => e.Id);
        return new(
            entries
                .Select(entry =>
                {
                    var npc = npcDetails.GetValueOrDefault((int)entry.Id);
                    var player = playerNames.GetValueOrDefault((int)entry.Id);
                    return new CorporationLookupRow(entry, npc?.Ticker ?? player?.Ticker, npc?.FactionId ?? 0);
                })
                .ToArray()
        );
    }

    private BlueList<OwnerLookupRow> Owners(CharacterSearchQuery query) =>
        new(
            Find(query, SearchCategory.Character, SearchCategory.Corporation, SearchCategory.Alliance, SearchCategory.Faction)
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Id)
                .Take(CharacterSearchRules.MaximumResults)
                .Select(entry => new OwnerLookupRow(entry))
                .ToArray()
        );

    private IReadOnlyList<SearchEntry> Find(CharacterSearchQuery query, params SearchCategory[] categories) =>
        search.SearchEntries(new(query.Name.Normalized, categories, query.Match));

    private static CharacterSearchQuery ReadQuery(ReadOnlySpan<object?> args) =>
        args switch
        {
            [var query] => new(BlueRead.Text(query), CharacterSearchMatch.PartialTerms),
            [var query, long and >= 0 and <= 3 and var mode] => new(BlueRead.Text(query), (CharacterSearchMatch)mode),
            _ => throw new InvalidDataException("Choose a lookup name and an optional matching mode."),
        };
}

internal sealed record CorporationLookupRow(SearchEntry Owner, string? Ticker, long FactionId) : BlueModel
{
    public override object ToBlue()
    {
        var fields = OwnerLookupRow.Fields(Owner);
        fields["corporationID"] = Owner.Id;
        fields["corporationName"] = new BlueUnicode(Owner.Name);
        fields["tickerName"] = string.IsNullOrEmpty(Ticker) ? null : Ticker;
        fields["factionID"] = FactionId;
        fields["isNPC"] = Owner.IsNpc;
        return new BlueInstance("utillib.KeyVal", fields);
    }
}

internal sealed record FactionLookupRow(SearchEntry Owner) : BlueModel
{
    public override object ToBlue()
    {
        var fields = OwnerLookupRow.Fields(Owner);
        fields["factionID"] = Owner.Id;
        fields["factionName"] = new BlueUnicode(Owner.Name);
        return new BlueInstance("utillib.KeyVal", fields);
    }
}

internal sealed record LocationLookupRow(KnownLocationSearchResult Location) : BlueModel
{
    internal LocationLookupRow(string name, FlightSystem system)
        : this(
            new KnownLocationSearchResult(
                system.Id,
                name,
                LegacyLookupHandler.SolarSystemType,
                LegacyLookupHandler.SolarSystemGroup,
                system.Id,
                system.ConstellationId,
                system.RegionId
            )
        ) { }

    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["itemID"] = Location.Id,
                ["itemName"] = new BlueUnicode(Location.Name),
                ["typeID"] = Location.TypeId,
                ["groupID"] = Location.GroupId,
                ["solarSystemID"] = Location.SystemId,
                ["constellationID"] = Location.ConstellationId,
                ["regionID"] = Location.RegionId,
            }
        );
}
