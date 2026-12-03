using System.Globalization;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;
using Eden.World.Redemption;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class ProvingGroundsStore
{
    private void FinalizeEvents(long now)
    {
        var schedules = Live.Economy.Inspect(world =>
            world
                .Filter<SavedProvingMatch>(match => match.NeedsPrizes && match.EventClosesAt <= now)
                .Select(match => match.ScheduleId)
                .Distinct()
                .ToArray()
        );
        if (schedules.Length == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var events = ProvingCatalog.Events(catalog, now).ToDictionary(e => e.ScheduleId);
        foreach (int schedule in schedules)
        {
            using var world = Live.Economy.Begin();
            var matches = world.Filter<SavedProvingMatch>(match => match.ScheduleId == schedule).ToArray();
            if (matches.Any(match => match.Winner is null) || !matches.Any(match => match.NeedsPrizes))
            {
                continue;
            }
            var ranks = Rank(matches).Where(row => row.Wins > 0 && row.Rank <= ProvingRules.RankedPrizes);
            foreach (var standing in ranks)
            {
                if (world.Pilots.Find(standing.PilotId) is not { } pilot)
                {
                    continue;
                }
                foreach (var prizes in events[schedule].Format.Prizes.GroupBy(prize => prize.TypeId))
                {
                    var reference = string.Create(CultureInfo.InvariantCulture, $"proving:{schedule}:{pilot.Id}:{prizes.Key}");
                    AccountRedemptionStore.Grant(
                        world,
                        catalog,
                        new(pilot.AccountId, reference, prizes.Key, prizes.Sum(prize => prize.Quantity), "Proving Grounds"),
                        now
                    );
                }
            }
            foreach (var match in matches)
            {
                match.NeedsPrizes = false;
            }
            world.Commit();
        }
    }
}
