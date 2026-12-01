using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Inventory;

internal sealed partial class CargoContainerStore
{
    // The pinned viewer uses 50 rows per page. EVE.js bounds the retained 21-day log to 10,000 entries.
    private const int AuditPageSize = 50;
    private const int MaximumAuditEntries = 10_000;
    private static readonly long AuditRetention = TimeSpan.FromDays(21).Ticks;

    internal sealed record AuditEvent(CargoContainerAuditAction Action, long Argument1 = 0, long Argument2 = 0, bool Succeeded = true);

    public IReadOnlyList<CargoContainerAuditEntry> AuditLog(
        long pilotId,
        long itemId,
        CargoContainerAuditPage page,
        CargoContainerAccess access
    ) =>
        Inspect(
            pilotId,
            itemId,
            (world, catalog, item) =>
            {
                CheckAuditContainer(catalog, item);
                long now = Now;
                RequireContentsAccess(world, catalog, pilotId, item, now);
                var settings = world.Set<SavedCargoContainer>().Find(itemId);
                if (settings?.Configuration.HasFlag(CargoContainerConfiguration.PasswordToViewLog) == true)
                {
                    RequirePassword(settings, CargoContainerPasswordType.General, access);
                }
                var entries = RecentAuditEntries(settings, now).Where(entry => IsOnAuditPage(entry, page));
                return (page.Forward ? entries : entries.Reverse()).Take(AuditPageSize).ToArray();
            }
        );

    private static bool IsOnAuditPage(CargoContainerAuditEntry entry, CargoContainerAuditPage page)
    {
        int position = page.FromDate is long date ? entry.Date.CompareTo(date) : 0;
        if (position == 0)
        {
            if (page.FromId is null)
            {
                return true;
            }
            position = entry.Id.CompareTo(page.FromId.Value);
        }
        return page.Forward ? position > 0 : position < 0;
    }

    internal static bool HasRecentAuditEntries(WorldAction world, long itemId, long now) =>
        RecentAuditEntries(world.Set<SavedCargoContainer>().Find(itemId), now).Any();

    private static IEnumerable<CargoContainerAuditEntry> RecentAuditEntries(SavedCargoContainer? settings, long now) =>
        AuditEntries(settings).Where(entry => entry.Date > now - AuditRetention);

    private static CargoContainerAuditEntry[] AuditEntries(SavedCargoContainer? settings) =>
        settings?.AuditLogJson is { } json ? JsonSerializer.Deserialize<CargoContainerAuditEntry[]>(json) ?? [] : [];

    internal static void RecordAudit(
        WorldAction world,
        CatalogDbContext catalog,
        OwnedItem container,
        long actorId,
        long now,
        params IEnumerable<AuditEvent> actions
    )
    {
        if (catalog.RequireItem(container.TypeId).GroupId != (int)PersonalAssetContainerGroup.AuditLogSecure)
        {
            return;
        }
        var recorded = actions.ToArray();
        if (recorded.Length == 0)
        {
            return;
        }
        var settings = Settings(world, container.Id);
        var entries = AuditEntries(settings);
        // The first native request uses cursor 1. Reserve that cursor for the beginning of the log.
        long id = entries.Length == 0 ? 1 : entries[^1].Id;
        var ship = world.Pilots.Find(actorId)!.ActiveShip;
        long location = ship.Position?.SystemId ?? ship.DockedLocationId;
        var added = recorded.Select(action => new CargoContainerAuditEntry(
            ++id,
            location,
            container.LocationId,
            container.FlagId,
            action.Action,
            action.Argument1,
            action.Argument2,
            now,
            actorId,
            action.Succeeded
        ));
        settings.AuditLogJson = JsonSerializer.Serialize(
            entries.Where(entry => entry.Date > now - AuditRetention).Concat(added).TakeLast(MaximumAuditEntries)
        );
    }
}
