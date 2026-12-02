using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

internal static class StructureProfileHandler
{
    internal static PilotCallResult Call(
        IStructureAccessProfiles profiles,
        PilotCallContext context,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords
    )
    {
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected structure profile arguments.");
            }
            long pilot = context.Pilot.PilotId;
            switch (method, args)
            {
                case ("GetProfiles", []):
                    return new BlueList<StructureAccessProfileReply>(
                        profiles.List(pilot).Select(profile => new StructureAccessProfileReply(profile)).ToArray()
                    );
                case ("GetProfileSettings", [long id]):
                    return new StructureProfileSettingsReply(profiles.Settings(pilot, id));
                case ("CreateProfile", [string or byte[], string or byte[]]):
                    return Created(profiles.Create(pilot, BlueMarshal.Text(args[0]), BlueMarshal.Text(args[1])));
                case ("DuplicateProfile", [long id]):
                    return Created(profiles.Duplicate(pilot, id));
                case ("UpdateProfile", [long id, string or byte[], string or byte[]]):
                    profiles.Update(pilot, id, BlueMarshal.Text(args[1]), BlueMarshal.Text(args[2]));
                    Changed([id]);
                    break;
                case ("DeleteProfile", [long id]):
                    profiles.Delete(pilot, id);
                    Changed(profiles.List(pilot).Select(profile => profile.Id).Append(id).ToArray());
                    context.Notifications.Add(new StructureCorporationDirectoryChanged());
                    break;
                case ("SetDefaultProfile", [long id]):
                    profiles.SetDefault(pilot, id);
                    Changed(profiles.List(pilot).Select(profile => profile.Id).ToArray());
                    break;
                case ("ChangeProfiles", [List<object?> ids, long id]) when ids.All(value => value is long and > 0):
                    profiles.Assign(pilot, id, ids.Cast<long>().ToArray());
                    context.Notifications.Add(new StructureCorporationDirectoryChanged());
                    break;
                case ("SaveProfileSettings", [long id, List<object?> entries]):
                    profiles.SaveSettings(pilot, id, entries.Select(ReadRule).ToArray());
                    Changed([id]);
                    break;
                default:
                    return PilotCallResult.Unsupported;
            }
            return PilotCallResult.None;
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }

        PilotCallResult Created(long id)
        {
            Changed([id]);
            return id;
        }

        void Changed(IReadOnlyList<long> ids) => context.Notifications.Add(new StructureProfileSettingsChanged(ids));
    }

    private static StructureProfileRule ReadRule(object? value)
    {
        if (BlueRead.Tuple(value, 3) is not [long and > 0 and <= int.MaxValue and var raw, var input, long group])
        {
            throw new InvalidDataException("Supply profile rules as (setting, value, access group).");
        }
        var setting = (StructureSetting)raw;
        double number = BlueRead.Number(input);
        double scaled = StructureProfileRules.Percentage(setting) ? Math.Round(number * 100) : number;
        if (!double.IsFinite(scaled) || scaled < 0 || scaled != Math.Truncate(scaled) || scaled > StructureProfileRules.Maximum(setting))
        {
            throw new InvalidDataException("Choose a value within the structure setting's supported range.");
        }
        return new(setting, group, checked((long)scaled));
    }
}

internal sealed record StructureAccessProfileReply(StructureAccessProfile Profile) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["profileID"] = Profile.Id,
                ["name"] = new BlueUnicode(Profile.Name),
                ["description"] = new BlueUnicode(Profile.Description),
                ["isDefault"] = Profile.IsDefault,
            }
        );
}

internal sealed record StructureProfileSettingsReply(IReadOnlyList<StructureProfileRule> Rules) : BlueModel
{
    public override object ToBlue() =>
        Rules
            .GroupBy(rule => (long)rule.Setting)
            .ToDictionary(
                group => group.Key,
                group => (object?)group.Select(rule => (object?)new StructureProfileRuleReply(rule)).ToList()
            );
}

internal sealed record StructureProfileRuleReply(StructureProfileRule Rule) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["groupID"] = Rule.GroupId,
                ["value"] = StructureProfileRules.Percentage(Rule.Setting) ? (object)(Rule.Value / 100d) : Rule.Value,
            }
        );
}

internal sealed record StructureProfileSettingsChanged(IReadOnlyList<long> ProfileIds) : PilotNotification("OnProfileSettingsChange")
{
    public override object?[] Arguments => [new BlueList<long>(ProfileIds)];
}

internal sealed record StructureCorporationDirectoryChanged() : PilotNotification("OnCorporationStructuresUpdated")
{
    public override object?[] Arguments => [];
}
