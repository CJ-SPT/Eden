using Eden.Gameplay.Structures;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

internal sealed record StarbasePermissionsReply(long TowerId, StarbasePermissions Permissions) : BlueModel
{
    private static readonly string[] s_columns = ["structureID", "viewput", "viewputtake", "use"];

    public override object ToBlue() =>
        new object?[]
        {
            new Dictionary<string, object?>
            {
                ["anchor"] = (int)Permissions.Anchor,
                ["unanchor"] = (int)Permissions.Unanchor,
                ["online"] = (int)Permissions.Online,
                ["offline"] = (int)Permissions.Offline,
            },
            // The native Access panel edits each Rowset line in place before sending it back.
            new BlueInstance(
                "util.Rowset",
                new Dictionary<string, object?>
                {
                    ["header"] = s_columns.Cast<object?>().ToList(),
                    ["lines"] = new List<object?>
                    {
                        new List<object?>
                        {
                            TowerId,
                            (int)Permissions.ReadOrDeposit,
                            (int)Permissions.Withdraw,
                            (int)StarbaseAccessLevel.ConfigurationRole,
                        },
                    },
                }
            ),
        };

    internal static StarbasePermissions Read(long towerId, object? deploy, object? usage)
    {
        var levels = BlueRead.Fields(deploy);
        if (levels.Count != 4 || usage is not BlueInstance { Name: "util.Rowset" or "eve.common.script.sys.rowset.Rowset" } rowset)
        {
            throw new InvalidDataException("Choose deployment settings and the control tower's usage row.");
        }
        var fields = BlueRead.Fields(rowset.State);
        if (
            fields.GetValueOrDefault("header") is not List<object?> header
            || !header.Select(BlueRead.Text).SequenceEqual(s_columns)
            || fields.GetValueOrDefault("lines") is not List<object?> { Count: 1 } lines
        )
        {
            throw new InvalidDataException("Choose exactly one native control tower usage row.");
        }
        var row = lines[0] switch
        {
            List<object?> list => list.ToArray(),
            object?[] tuple => tuple,
            _ => throw new InvalidDataException("Choose a valid control tower usage row."),
        };
        if (row is not [long id, _, _, (long)StarbaseAccessLevel.ConfigurationRole] || id != towerId)
        {
            throw new InvalidDataException("This usage row must belong to the selected control tower.");
        }
        return new(
            AccessLevel(levels.GetValueOrDefault("anchor")),
            AccessLevel(levels.GetValueOrDefault("unanchor")),
            AccessLevel(levels.GetValueOrDefault("online")),
            AccessLevel(levels.GetValueOrDefault("offline")),
            AccessLevel(row[1]),
            AccessLevel(row[2])
        );
    }

    private static StarbaseAccessLevel AccessLevel(object? input) =>
        input is long value && value is >= (long)StarbaseAccessLevel.ConfigurationRole and <= (long)StarbaseAccessLevel.FuelTechnician
            ? (StarbaseAccessLevel)value
            : throw new InvalidDataException("Choose a valid starbase access level.");
}
