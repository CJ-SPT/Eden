using System.Globalization;
using System.Runtime.CompilerServices;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;

namespace Eden.World.Exploration;

internal static class ProvingCatalog
{
    private static readonly ConditionalWeakTable<CatalogProvider, Calendar> s_calendars = new();
    private static readonly DateOnly s_firstWeek = new(2026, 11, 30);
    private const int FirstEdenSchedule = 10_000;
    private const int DaysPerWeek = 7;
    private const int EventDays = 4;

    internal static void Prepare(CatalogDbContext catalog) => _ = s_calendars.GetValue(catalog.Definitions, _ => Read(catalog));

    internal static IReadOnlyList<ProvingEvent> Events(CatalogDbContext catalog, long now)
    {
        var calendar = s_calendars.GetValue(catalog.Definitions, _ => Read(catalog));
        if (calendar.Rotation.Count == 0)
        {
            return calendar.Archive;
        }

        int today = DateOnly.FromDateTime(DateTime.FromFileTimeUtc(now)).DayNumber;
        int week = Math.Max(0, (today - s_firstWeek.DayNumber) / DaysPerWeek);
        return [.. calendar.Archive, .. Enumerable.Range(0, week + 2).Select(w => calendar.Repeat(w))];
    }

    internal static int? RewardFilament(CatalogDbContext catalog, long now, int seed)
    {
        var calendar = s_calendars.GetValue(catalog.Definitions, _ => Read(catalog));
        if (calendar.Rotation.Count == 0)
        {
            return null;
        }

        int today = DateOnly.FromDateTime(DateTime.FromFileTimeUtc(now)).DayNumber;
        int week = Math.Max(0, (today - s_firstWeek.DayNumber) / DaysPerWeek);
        var current = calendar.Repeat(week);
        var next = calendar.Repeat(week + 1);
        return (now < current.ClosesAt && seed % 2 == 0 ? current : next).Format.FilamentType;
    }

    private static Calendar Read(CatalogDbContext catalog)
    {
        var formats = catalog
            .Records(CatalogData.Client.Pvpfilamentmatchtypes)
            .Where(pair => pair.Value is { FilamentTypeID: > 0, FleetSize: > 0, NumberOfFleets: > 1, ShipRestrictions: > 0 })
            .ToDictionary(
                pair => (int)pair.Key,
                pair =>
                {
                    var row = pair.Value;
                    return new ProvingFormat(
                        (int)pair.Key,
                        (int)row.FilamentTypeID!.Value,
                        (int)row.FleetSize!.Value,
                        (int)row.NumberOfFleets!.Value,
                        row.ShipRestrictions!.Value,
                        (int)(row.ModuleAndImplantMetaLevelRestrictions ?? 0),
                        (int)(row.MaxOfShipTypeRestriction ?? 0),
                        (int)(row.MaxOfShipGroupRestriction ?? 0),
                        row.BannedModulesTypeListID,
                        row.LimitedAmountOfModulesTypeListID,
                        (int)(row.NumberOfLimitedModules ?? 0),
                        (int)(row.MinimumQueueSizeMultiplier ?? 1),
                        row.ProvingGroundLootTableID ?? 0,
                        new(
                            row.EventNameID ?? 0,
                            row.EventDescriptionID ?? 0,
                            row.FilamentDescriptionID ?? 0,
                            row.RestrictionsDescriptionID ?? 0,
                            row.RewardsHintID ?? 0,
                            row.ShipRestrictionsHintID ?? 0,
                            row.RulesHintID ?? 0
                        ),
                        row.Rewards?.Select(r => new AbyssalReward((int)r.TypeID!.Value, (int)r.Amount!.Value)).ToArray() ?? []
                    );
                }
            );
        List<ProvingEvent> archive = [];
        foreach (var (id, row) in catalog.Records(CatalogData.Client.Pvpfilamenteventdates))
        {
            if (
                row.Region == "ccp"
                && formats.TryGetValue((int)(row.MatchTypeID ?? 0), out var format)
                && DateOnly.TryParseExact(row.StartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                && DateOnly.TryParseExact(row.EndDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
                && start < end
            )
            {
                archive.Add(new(format, (int)id, start, end, row.QA != 0));
            }
        }
        var rotation = archive
            .Where(e => !e.Qa)
            .OrderByDescending(e => e.Starts)
            .ThenByDescending(e => e.ScheduleId)
            .Select(e => e.Format)
            .DistinctBy(f => f.Id)
            .Where(f => catalog.Definitions.Items.GetValueOrDefault(f.FilamentType)?.GroupId == ProvingRules.FilamentGroup)
            .ToArray();
        return new(archive.OrderBy(e => e.Starts).ThenBy(e => e.ScheduleId).ToArray(), rotation);
    }

    private sealed record Calendar(IReadOnlyList<ProvingEvent> Archive, IReadOnlyList<ProvingFormat> Rotation)
    {
        internal ProvingEvent Repeat(int week)
        {
            var date = s_firstWeek.AddDays(week * DaysPerWeek);
            return new(Rotation[week % Rotation.Count], FirstEdenSchedule + week, date, date.AddDays(EventDays), false);
        }
    }
}
