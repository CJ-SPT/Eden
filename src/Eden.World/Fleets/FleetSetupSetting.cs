using System.Globalization;
using System.Text;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Eden.World.Fleets;

internal static class FleetSetupSetting
{
    // FleetSvc.SaveSetupOnServer uses PyYAML safe_dump on the per-character setup list.
    internal const string Key = "fleetSetups";
    private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    internal static FleetSetup Read(string name, CharacterSetting? setting)
    {
        if (!FleetSetup.IsValidName(name))
        {
            throw new InvalidDataException("Choose a valid fleet setup name.");
        }
        FleetSetup? result = null;
        if (setting is not null)
        {
            CharacterSettingsRules.Check(setting);
            try
            {
                string yaml = setting.Value switch
                {
                    CharacterSettingValue.Text text => text.Value,
                    CharacterSettingValue.Binary binary => Utf8.GetString(binary.Value),
                    _ => throw new InvalidDataException("Expected a text fleet setup setting."),
                };
                using StringReader input = new(yaml);
                Parser parser = new(input);
                parser.Consume<StreamStart>();
                parser.Consume<DocumentStart>();
                ReadNode<SequenceStart>(parser);
                while (!parser.TryConsume<SequenceEnd>(out _))
                {
                    var setup = ReadSetup(parser);
                    if (setup.Name == name)
                    {
                        result = setup;
                    }
                }
                parser.Consume<DocumentEnd>();
                parser.Consume<StreamEnd>();
            }
            catch (Exception error) when (error is YamlException or DecoderFallbackException)
            {
                throw new InvalidDataException("The saved fleet setup is not valid YAML.", error);
            }
        }
        return result ?? throw new InvalidDataException("That fleet setup is not saved for this pilot.");
    }

    private static FleetSetup ReadSetup(IParser parser)
    {
        string? name = null;
        IReadOnlyList<FleetSetupWing>? wings = null;
        string? motd = null;
        bool? freeMove = null;
        int? size = null;
        FleetSetupSquad? defaultSquad = null;
        ReadMap(
            parser,
            key =>
            {
                switch (key)
                {
                    case "setupName":
                        name = ReadText(parser);
                        break;
                    case "wingsInfo":
                        wings = ReadWings(parser);
                        break;
                    case "motd":
                        motd = ReadText(parser);
                        break;
                    case "isFreeMove":
                        freeMove = ReadText(parser) switch
                        {
                            "true" => true,
                            "false" => false,
                            _ => throw new InvalidDataException("Expected a fleet free-move setting."),
                        };
                        break;
                    case "maxFleetSize":
                        size = ReadInteger(parser);
                        break;
                    case "defaultSquad":
                        ReadNode<SequenceStart>(parser);
                        defaultSquad = new(ReadText(parser), ReadInteger(parser), ReadText(parser));
                        parser.Consume<SequenceEnd>();
                        break;
                    default:
                        throw new InvalidDataException("Unknown fleet setup field.");
                }
            }
        );
        if (name is null || wings is null)
        {
            throw new InvalidDataException("A fleet setup needs a name and wings.");
        }
        return new(name, wings, motd, freeMove, size, defaultSquad);
    }

    private static IReadOnlyList<FleetSetupWing> ReadWings(IParser parser)
    {
        SortedDictionary<int, FleetSetupWing> wings = [];
        ReadMap(
            parser,
            _wingKey =>
            {
                string? name = null;
                int index = -1;
                List<string>? squads = null;
                ReadMap(
                    parser,
                    field =>
                    {
                        switch (field)
                        {
                            case "wingName":
                                name = ReadText(parser);
                                break;
                            case "wingIdx":
                                index = ReadInteger(parser);
                                break;
                            case "squadNames":
                                squads = [];
                                ReadNode<SequenceStart>(parser);
                                while (!parser.TryConsume<SequenceEnd>(out _))
                                {
                                    if (squads.Count >= FleetRules.MaximumSquads)
                                    {
                                        throw new InvalidDataException("Too many squads in a fleet setup.");
                                    }
                                    squads.Add(ReadText(parser));
                                }
                                break;
                            default:
                                throw new InvalidDataException("Unknown fleet setup wing field.");
                        }
                    }
                );
                if (
                    name is null
                    || squads is null
                    || index is < 0 or >= FleetRules.MaximumWings
                    || !wings.TryAdd(index, new(name, squads.AsReadOnly()))
                )
                {
                    throw new InvalidDataException("Invalid fleet setup wing.");
                }
            }
        );
        return Array.AsReadOnly(wings.Values.ToArray());
    }

    private static void ReadMap(IParser parser, Action<string> readField)
    {
        ReadNode<MappingStart>(parser);
        HashSet<string> seen = new(StringComparer.Ordinal);
        while (!parser.TryConsume<MappingEnd>(out _))
        {
            string field = ReadText(parser);
            if (!seen.Add(field))
            {
                throw new InvalidDataException("Duplicate fleet setup field.");
            }
            readField(field);
        }
    }

    private static string ReadText(IParser parser) => ReadNode<Scalar>(parser).Value;

    private static int ReadInteger(IParser parser) =>
        int.TryParse(ReadText(parser), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw new InvalidDataException("Expected a fleet setup integer.");

    private static T ReadNode<T>(IParser parser)
        where T : NodeEvent
    {
        var node = parser.Consume<T>();
        // Read only the fixed scalar/map/sequence schema. Aliases and custom tags cannot expand it.
        if (!node.Tag.IsEmpty || !node.Anchor.IsEmpty)
        {
            throw new InvalidDataException("Unsupported fleet setup YAML tag or anchor.");
        }
        return node;
    }
}
