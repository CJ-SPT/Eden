using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class DungeonEditorCatalogHandler(IDungeonEditorCatalog catalog) : ISelectedPilotCallHandler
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
            service != "dungeon"
            || method is not ("DEGetDungeons" or "DEGetArchetypes" or "DEGetFactions" or "DEGetRooms" or "DEGetRoomObjectPaletteData")
        )
        {
            return PilotCallResult.Unsupported;
        }
        if ((context.Roles & (long)PilotRole.Content) == 0)
        {
            return new PilotCallResult.Failure("The dungeon editor requires content author permissions.");
        }

        try
        {
            return (method, args, keywords) switch
            {
                ("DEGetDungeons", [], _) when keywords?.Keys.Any(key => key is not ("dungeonID" or "archetypeID" or "factionID")) != true =>
                    new BlueList<DungeonEditorSiteReply>(
                        catalog
                            .Sites(
                                ReadId(keywords?.GetValueOrDefault("dungeonID")),
                                ReadId(keywords?.GetValueOrDefault("factionID")),
                                ReadId(keywords?.GetValueOrDefault("archetypeID"))
                            )
                            .Select(site => new DungeonEditorSiteReply(site))
                            .ToArray()
                    ),
                ("DEGetRooms", [], { Count: 1 }) when ReadId(keywords.GetValueOrDefault("dungeonID")) is int id => Labels(
                    catalog.Rooms(id),
                    nameFirst: false
                ),
                ("DEGetArchetypes", [], null or { Count: 0 }) => Labels(catalog.Archetypes(), nameFirst: true),
                ("DEGetFactions", [], null or { Count: 0 }) => new BlueList<int>(catalog.Factions()),
                ("DEGetRoomObjectPaletteData", [], null or { Count: 0 }) => new DungeonEditorPaletteReply(catalog.Palette()),
                _ => new PilotCallResult.Failure("Invalid dungeon editor request."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static int? ReadId(object? value) =>
        value switch
        {
            null => null,
            long id when id is > 0 and <= int.MaxValue => (int)id,
            _ => throw new InvalidDataException("Invalid dungeon editor identifier."),
        };

    private static BlueList<DungeonEditorLabelReply> Labels(IReadOnlyList<DungeonEditorLabel> values, bool nameFirst) =>
        new(values.Select(value => new DungeonEditorLabelReply(value, nameFirst)).ToArray());
}

internal sealed record DungeonEditorLabelReply(DungeonEditorLabel Label, bool NameFirst = false) : BlueModel
{
    public override object ToBlue() => NameFirst ? new object?[] { Label.Name, Label.Id } : new object?[] { Label.Id, Label.Name };
}

internal sealed record DungeonEditorSiteReply(DungeonEditorSite Site) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["dungeonID"] = Site.Id,
                ["dungeonNameID"] = Site.NameId,
                ["factionID"] = Site.FactionId,
                ["archetypeID"] = Site.ArchetypeId,
            }
        );
}

internal sealed record DungeonEditorPaletteReply(IReadOnlyList<DungeonEditorPaletteGroup> Groups) : BlueModel
{
    public override object ToBlue() =>
        new BlueDictionary(
            Groups
                .Select(group =>
                    (
                        (object?)new object?[] { group.Id, group.Name },
                        (object?)
                            new BlueList<DungeonEditorLabelReply>(group.Types.Select(type => new DungeonEditorLabelReply(type)).ToArray())
                    )
                )
                .ToArray()
        );
}
