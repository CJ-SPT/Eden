using Eden.Gameplay.Corporations;
using Eden.Protocol.Gateway.CelestialResources;
using Eden.Protocol.Gateway.Freelance.ContributionmethodDefinition;
using Eden.Protocol.Gateway.Freelance.ContributionmethodDefinitionApi;
using TextId = Eden.Protocol.Gateway.PlexVault.Localization.Messages.Identifier;

namespace Eden.Protocol.Gateway;

internal static class FreelanceProjectDefinitions
{
    // Build 3662168 sde/freelanceJobSchemas and client/localization_fsd_en-us.
    private static readonly (string Name, ProjectContributionKind Kind, Attributes Attributes)[] s_methods =
    [
        (
            "BoostShield",
            ProjectContributionKind.RepairShield,
            new()
            {
                Title = Text(665431),
                Description = Text(665432),
                ProgressDescription = Text(696249),
                TargetDescription = Text(695573),
                RewardDescription = Text(695572),
                Icon = Icon("shields"),
                ContentTags = { Tags(["career_path_soldier_of_fortune", "activity_logistics"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 676948, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("boosted_ship", "ship_type", "spaceship_command", 659206, 676949, true, 10, ["ship_type", "ship_class"]),
                    Matcher(
                        "boosted_identity",
                        "identity",
                        "pilot_or_organization",
                        676930,
                        679027,
                        true,
                        10,
                        ["character", "corporation", "alliance", "faction"]
                    ),
                },
            }
        ),
        (
            "CaptureFWComplex",
            ProjectContributionKind.CaptureComplex,
            new()
            {
                Title = Text(665425),
                Description = Text(665426),
                ProgressDescription = Text(696248),
                TargetDescription = Text(695575),
                RewardDescription = Text(695574),
                Icon = Icon("attack_fw_complex"),
                ContentTags = { Tags(["career_path_soldier_of_fortune", "activity_combat", "feature_factional_warfare"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 1014952, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("fw_complex_type", "factional_warfare_complex_type", "fw_complex_type", 676941, 676942, true, 4, ["archetype"]),
                    Matcher("empire_faction", "empire_faction", "mining", 676937, 676939, true, 4, ["faction"]),
                },
            }
        ),
        (
            "DamageShip",
            ProjectContributionKind.DamageShip,
            new()
            {
                Title = Text(659201),
                Description = Text(659202),
                ProgressDescription = Text(696243),
                TargetDescription = Text(695564),
                RewardDescription = Text(695563),
                Icon = Icon("damage"),
                ContentTags = { Tags(["career_path_soldier_of_fortune", "activity_combat"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 659204, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("damaged_ship", "ship_type", "spaceship_command", 659206, 659209, true, 10, ["ship_type", "ship_class"]),
                    Matcher(
                        "damaged_identity",
                        "identity",
                        "pilot_or_organization",
                        676930,
                        659214,
                        true,
                        10,
                        ["character", "corporation", "alliance", "faction"]
                    ),
                },
            }
        ),
        (
            "DefendFWComplex",
            ProjectContributionKind.DefendComplex,
            new()
            {
                Title = Text(665427),
                Description = Text(665428),
                ProgressDescription = Text(696250),
                TargetDescription = Text(695577),
                RewardDescription = Text(695576),
                Icon = Icon("defend_fw_complex"),
                ContentTags = { Tags(["career_path_soldier_of_fortune", "activity_combat", "feature_factional_warfare"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 1014951, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("fw_complex_type", "factional_warfare_complex_type", "fw_complex_type", 676941, 676947, true, 4, ["archetype"]),
                    Matcher("empire_faction", "empire_faction", "mining", 676943, 676944, true, 4, ["faction"]),
                },
            }
        ),
        (
            "DeliverItem",
            ProjectContributionKind.DeliverItem,
            new()
            {
                Title = Text(659185),
                Description = Text(1016570),
                ProgressDescription = Text(696244),
                TargetDescription = Text(695453),
                RewardDescription = Text(695454),
                Icon = Icon("delivery"),
                ContentTags = { Tags(["career_path_industrialist", "activity_hauling"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    new Parameter
                    {
                        CorporationItemDelivery = new()
                        {
                            Key = "corporation_item_delivery",
                            Icon = Icon("inventory"),
                            Title = Text(1016567),
                            Description = Text(1016568),
                            InventoryType = new()
                            {
                                Icon = Icon("inventory"),
                                Title = Text(1016567),
                                Description = Text(1016568),
                                UnsetDescription = Text(657073),
                                AcceptedValueTypes = { new string[] { "item_type", "item_group" } },
                            },
                            DeliveryLocation = new()
                            {
                                Icon = Icon("location"),
                                Title = Text(659193),
                                Description = Text(1016569),
                                UnsetDescription = Text(657073),
                                AcceptedValueTypes = { new string[] { "station", "structure" } },
                                MaxEntries = 10,
                            },
                        },
                    },
                },
            }
        ),
        (
            "KillCapsuleer",
            ProjectContributionKind.DestroyPlayerShip,
            new()
            {
                Title = Text(665423),
                Description = Text(665424),
                ProgressDescription = Text(696242),
                TargetDescription = Text(695583),
                RewardDescription = Text(695568),
                Icon = Icon("skull"),
                ContentTags = { Tags(["career_path_soldier_of_fortune", "activity_combat"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 659204, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("destroyed_ship", "ship_type", "spaceship_command", 659206, 676929, true, 10, ["ship_type", "ship_class"]),
                    Matcher(
                        "destroyed_identity",
                        "identity",
                        "pilot_or_organization",
                        676930,
                        676931,
                        true,
                        10,
                        ["character", "corporation", "alliance", "faction"]
                    ),
                },
            }
        ),
        (
            "KillNPC",
            ProjectContributionKind.KillNpc,
            new()
            {
                Title = Text(659195),
                Description = Text(659196),
                ProgressDescription = Text(696251),
                TargetDescription = Text(695569),
                RewardDescription = Text(695568),
                Icon = Icon("skull"),
                ContentTags = { Tags(["career_path_enforcer", "activity_combat"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 1014953, true, 10, ["solarsystem", "constellation", "region"]),
                },
            }
        ),
        (
            "MineOre",
            ProjectContributionKind.MineOre,
            new()
            {
                Title = Text(659218),
                Description = Text(659219),
                ProgressDescription = Text(696247),
                TargetDescription = Text(695566),
                RewardDescription = Text(695565),
                Icon = Icon("mining"),
                ContentTags = { Tags(["career_path_industrialist", "activity_mining"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 659221, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("ore", "mineable_ore_type", "mining", 659222, 659223, true, 10, ["ore_type", "ore_group"]),
                },
            }
        ),
        (
            "RepairArmor",
            ProjectContributionKind.RepairArmor,
            new()
            {
                Title = Text(665433),
                Description = Text(665434),
                ProgressDescription = Text(696252),
                TargetDescription = Text(695571),
                RewardDescription = Text(695570),
                Icon = Icon("armor"),
                ContentTags = { Tags(["career_path_soldier_of_fortune", "activity_logistics"]) },
                ContributionMultiplierDisabled = true,
                MaxContributionsPerParticipantDisabled = true,
                MaxProgressPerContributionDisabled = true,
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 676969, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("repaired_ship", "ship_type", "spaceship_command", 659206, 676970, true, 10, ["ship_type", "ship_class"]),
                    Matcher(
                        "repaired_identity",
                        "identity",
                        "pilot_or_organization",
                        676930,
                        676950,
                        true,
                        10,
                        ["character", "corporation", "alliance", "faction"]
                    ),
                },
            }
        ),
        (
            "ShipInsurance",
            ProjectContributionKind.ShipInsurance,
            new()
            {
                Title = Text(871409),
                Description = Text(871847),
                ProgressDescription = Text(871942),
                TargetDescription = Text(871710),
                RewardDescription = Text(871943),
                Icon = Icon("ship_insurance"),
                ContentTags = { Tags(["career_path_soldier_of_fortune", "activity_combat", "activity_fleet", "activity_logistics"]) },
                ContributionMultiplierAllowed = true,
                ContributionMultiplier = new()
                {
                    Representation = Representation("isk", 1014974, 1014917, 1014340),
                    Value = 1,
                    MinimumValue = 0.1,
                    MaximumValue = 2,
                },
                MaxContributionsPerParticipantAllowed = true,
                MaxContributionsPerParticipant = new()
                {
                    Representation = Representation("isk", 1014915, 1014914, 1011368),
                    NoDefaultValue = true,
                },
                MaxProgressPerContributionAllowed = true,
                MaxProgressPerContribution = new()
                {
                    Representation = Representation("isk", 1014973, 1014975, 1011368),
                    NoDefaultValue = true,
                },
                Parameters =
                {
                    Matcher("location", "location", "location", 869418, 871850, true, 10, ["solarsystem", "constellation", "region"]),
                    Matcher("victim_ship", "ship_type", "spaceship_command", 659206, 871852, true, 10, ["ship_type", "ship_class"]),
                    Matcher(
                        "attacker_identity",
                        "identity",
                        "pilot_or_organization",
                        676930,
                        871851,
                        true,
                        10,
                        ["character", "corporation", "alliance", "faction"]
                    ),
                    Boolean("cover_implants", "person", 895171, 895172, 895171, 895291, 895291, 895292, 895292, false),
                    Boolean("require_capsuleer_involvement", "person", 871832, 871849, 871832, 872230, 872230, 872229, 872229, false),
                },
            }
        ),
    ];

    internal static Specification Version() => new() { Major = 1 };

    internal static (ProjectContributionKind Kind, Attributes Attributes) Find(string name)
    {
        foreach (var method in s_methods)
        {
            if (method.Name == name)
            {
                return (method.Kind, method.Attributes);
            }
        }
        throw new InvalidDataException("Unknown freelance contribution method.");
    }

    internal static GetAllLatestResponse Latest(GetAllLatestRequest request)
    {
        var response = new GetAllLatestResponse { Version = Version() };
        if (!Version().Equals(request.KnownVersion))
        {
            response.Definitions.Add(
                s_methods.Select(method => new GetAllLatestResponse.Types.Definition
                {
                    Id = new() { Name = method.Name },
                    Attributes = method.Attributes,
                })
            );
        }
        return response;
    }

    internal static GetAllLatestWithinMajorResponse WithinMajor(GetAllLatestWithinMajorRequest request)
    {
        var response = new GetAllLatestWithinMajorResponse { Version = Version() };
        if (request.Major == 1 && !Version().Equals(request.KnownVersion))
        {
            response.Definitions.Add(
                s_methods.Select(method => new GetAllLatestWithinMajorResponse.Types.Definition
                {
                    Id = new() { Name = method.Name },
                    Attributes = method.Attributes,
                })
            );
        }
        return response;
    }

    private static TextId Text(int id) => new() { Sequential = (uint)id };

    private static Freelance.UiIcon.Identifier Icon(string name) => new() { Name = name };

    private static IEnumerable<Freelance.UiContenttag.Identifier> Tags(string[] names) =>
        names.Select(name => new Freelance.UiContenttag.Identifier { Name = name });

    private static BaseUIRepresentation Representation(string icon, int title, int description, int unset) =>
        new()
        {
            Icon = Icon(icon),
            Title = Text(title),
            Description = Text(description),
            UnsetDescription = Text(unset),
        };

    private static Parameter Matcher(
        string key,
        string type,
        string icon,
        int title,
        int description,
        bool optional,
        uint maxEntries,
        string[] accepted
    ) =>
        new()
        {
            Matcher = new()
            {
                Key = key,
                Type = type,
                Title = Text(title),
                Description = Text(description),
                Icon = Icon(icon),
                UnsetDescription = Text(657073),
                Optional = optional,
                MaxEntries = maxEntries,
                AcceptedValueTypes = { accepted },
            },
        };

    private static Parameter Boolean(
        string key,
        string icon,
        int title,
        int description,
        int choice,
        int trueTitle,
        int trueDescription,
        int falseTitle,
        int falseDescription,
        bool defaultValue
    ) =>
        new()
        {
            Boolean = new()
            {
                Key = key,
                Title = Text(title),
                Description = Text(description),
                Icon = Icon(icon),
                ChoiceLabelId = Text(choice),
                OptionTrue = new() { TitleId = Text(trueTitle), DescriptionId = Text(trueDescription) },
                OptionFalse = new() { TitleId = Text(falseTitle), DescriptionId = Text(falseDescription) },
                Default = defaultValue,
            },
        };
}
