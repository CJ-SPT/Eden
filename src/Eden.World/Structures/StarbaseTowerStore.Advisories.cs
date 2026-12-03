using System.Text.Json;
using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Mail;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.World.Calendar;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Mail;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    private const long FuelWarningWindow = TimeSpan.TicksPerDay;

    public StarbaseFuelAdvisories FuelAdvisories(long pilotId, long shipId, long towerId)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect<StarbaseFuelAdvisories>(
            database,
            world =>
            {
                var tower = ConfigurableTower(world, catalog, pilotId, shipId, towerId);
                return new(tower.ShowFuelInCalendar, tower.SendFuelNotifications);
            }
        );
    }

    public void SetFuelAdvisories(long pilotId, long shipId, long towerId, StarbaseFuelAdvisories settings)
    {
        RequireEnabled();
        long now = Now;
        using var authority = PrepareFuelAuthority(now, towerId, pilotId);
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var tower = ConfigurableTower(world, catalog, pilotId, shipId, towerId);
        var profile = catalog.Definition(s_fuel, tower.TypeId);
        SettleFuel(world, catalog, tower, profile, now);
        tower.ShowFuelInCalendar = settings.ShowInCalendar;
        tower.SendFuelNotifications = settings.SendFuelNotifications;
        ReconcileFuelAdvisories(world, catalog, tower, profile, now);
        action.Commit();
    }

    private SavedStarbaseTower ConfigurableTower(WorldAction world, CatalogDbContext catalog, long pilotId, long shipId, long towerId)
    {
        var pilot = Active(world, catalog, pilotId, shipId);
        var tower = NearbyTower(world, catalog, pilot, towerId, StarbaseTowerRules.ConfigurationRange);
        RequireAuthority(world, pilot.Pilot, tower.CorporationId);
        RequireAnchoredBay(tower, Now);
        return tower;
    }

    private static void ReconcileFuelAdvisories(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStarbaseTower tower,
        FuelProfile profile,
        long now
    )
    {
        if (tower.NextFuelAt is not long next)
        {
            tower.FuelAlertSent = false;
            CorporationCalendarStore.CancelLinked(world, tower.CorporationId, tower.FuelCalendarEventId, now);
            tower.FuelCalendarEventId = null;
            return;
        }
        if (
            (!tower.ShowFuelInCalendar && !tower.SendFuelNotifications && !tower.FuelAlertSent && tower.FuelCalendarEventId is null)
            || world.Set<SavedCorporation>().Find(tower.CorporationId) is not { } owner
        )
        {
            return;
        }
        var required = PrimaryFuel(world, catalog, tower, profile);
        var reserves = FuelContents(world, tower)
            .Where(item => item.FlagId == (int)InventoryFlag.None)
            .GroupBy(item => item.TypeId)
            .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Quantity));
        long cycles = required.Min(entry => reserves.GetValueOrDefault(entry.Key) / entry.Value);
        long expires = checked(next + cycles * profile.PeriodTicks);
        if (tower.ShowFuelInCalendar)
        {
            if (CorporationCalendarStore.ActiveEventId(world, tower.CorporationId, tower.FuelCalendarEventId) is long id)
            {
                CorporationCalendarStore.RescheduleLinked(world, tower.CorporationId, id, expires, now);
            }
            else
            {
                tower.FuelCalendarEventId = CorporationCalendarStore.Create(
                    world,
                    owner.CeoId,
                    tower.CorporationId,
                    new(expires, null, "Control tower fuel expires", $"Control tower {tower.Id} in solar system {tower.SystemId}.", true),
                    now,
                    accept: false
                );
            }
        }
        else
        {
            CorporationCalendarStore.CancelLinked(world, tower.CorporationId, tower.FuelCalendarEventId, now);
            tower.FuelCalendarEventId = null;
        }
        if (expires - now > FuelWarningWindow)
        {
            tower.FuelAlertSent = false;
        }
        else if (tower.SendFuelNotifications && !tower.FuelAlertSent && tower.MoonId is int moon)
        {
            long wantedCycles = (FuelWarningWindow + profile.PeriodTicks - 1) / profile.PeriodTicks;
            var needed = required
                .OrderBy(entry => entry.Key)
                .Select(entry => new StructureDeliveryQuantity(
                    entry.Key,
                    wantedCycles * entry.Value - reserves.GetValueOrDefault(entry.Key)
                ))
                .Where(entry => entry.Quantity > 0)
                .ToArray();
            var warning = new StarbaseFuelWarningContent(
                tower.TypeId,
                tower.SystemId,
                moon,
                owner.Id,
                world.Set<SavedAllianceMember>().Find(owner.Id)?.AllianceId,
                needed
            );
            var message = JsonSerializer.Serialize(warning);
            foreach (long pilotId in world.Filter<Pilot>(pilot => pilot.CorporationId == owner.Id).Select(pilot => pilot.Id))
            {
                var roles = CorporationRoleStore.Effective(world, pilotId, owner).Roles;
                if (roles.Has(CorporationRole.StarbaseConfig) || roles.Has(CorporationRole.StarbaseCaretaker))
                {
                    world.Add(
                        new SavedInboxNotification
                        {
                            Type = InboxNotificationType.StarbaseFuelWarning,
                            SenderId = owner.Id,
                            ReceiverId = pilotId,
                            Created = now,
                            Message = message,
                        }
                    );
                }
            }
            PilotInboxStore.PublishResident(world);
            tower.FuelAlertSent = true;
        }
    }
}
