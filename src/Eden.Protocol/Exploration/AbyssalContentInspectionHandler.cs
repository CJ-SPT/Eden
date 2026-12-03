using System.Globalization;
using System.Text.Json;
using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class AbyssalContentInspectionHandler(
    IAbyssalContentInspection inspection,
    IAbyssalSpawnReports reports,
    IAbyssalPlaytest? playtest = null
) : ISelectedPilotCallHandler
{
    internal const string BoundService = "@abyssal_content_manager";

    // Build 3662168 insider.QAMenu exposes the Abyssal Content Tool.
    internal static bool CanInspect(PilotCallContext context) => (context.Roles & (long)PilotRole.QualityAssurance) != 0;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service == "abyssal_content_manager" && method == "generate_abyss_npc_spawn_report")
        {
            if (!CanInspect(context) || args is not [long tier, var rawTable, var rawRepetitions] || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Supply the tier, spawn table and repetitions as QA.");
            }
            try
            {
                long table = BlueRead.PositiveInteger(rawTable);
                long repetitions = BlueRead.PositiveInteger(rawRepetitions);
                if (
                    tier is < 0 or > AbyssalSpawnReportRequest.MaxTier
                    || table > int.MaxValue
                    || repetitions > AbyssalSpawnReportRequest.MaxRepetitions
                )
                {
                    throw new InvalidDataException("Supply a valid Abyssal spawn table, tier from 0 to 6 and sample count from 1 to 50.");
                }
                return new AbyssalSpawnReportReply(reports.ReadSpawnReport(new((int)tier, (AbyssalSpawnTable)table, (int)repetitions)));
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        if (service is not ("abyssal_content_manager" or BoundService) || method != "GetContentDetailsForShipLocation")
        {
            return PilotCallResult.Unsupported;
        }
        if (service != BoundService || !CanInspect(context) || args.Length != 0 || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Bind the Abyssal Content Tool as QA and query without arguments.");
        }
        var pilot = context.Pilot;
        if (pilot.SystemId == AbyssalPlaytestRules.SystemId && playtest?.Read(AbyssalPlaytestHandler.Pilot(context)) is { } preview)
        {
            return new AbyssalPlaytestPreviewReply(preview);
        }
        return pilot.Position is not null && inspection.ReadAtShip(pilot.PilotId, pilot.ShipId, pilot.SystemId) is { } plan
            ? new AbyssalContentDetailsReply(plan)
            : PilotCallResult.None;
    }
}

internal sealed record AbyssalContentDetailsReply(AbyssalContentPlan Plan) : BlueModel
{
    // Export coordinates, without the computed SpacePosition.Unit and Length properties.
    private static readonly JsonSerializerOptions s_planFormat = new(JsonSerializerDefaults.Web)
    {
        IgnoreReadOnlyProperties = true,
        WriteIndented = true,
    };

    // The stock tool treats the serialized plan as text. Normal room arrival uses coordinates, with no entry object.
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["content_id"] = Plan.RunId.ToString(CultureInfo.InvariantCulture),
            ["plan"] = JsonSerializer.Serialize(Plan, s_planFormat),
            ["entry_item_ids_by_location_id"] = BlueEmpty.Dictionary,
        };
}
