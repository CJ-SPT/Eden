using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Sovereignty;

[Injectable(InjectionType.Singleton)]
internal sealed class SkyhookRaidNavigation(WorldDatabase database) : ISkyhookRaidNavigation
{
    public long? RestrictedUntil(long shipId, long now)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        var participants = new TransactionParticipants(ships: [shipId]);
        var link = live.Economy.Inspect(world => Linked(world, shipId), participants);
        if (link is { LinkedPilotId: not null } && link.LinkEndsAt <= now)
        {
            // A flight checkpoint at the deadline settles the raid before the ship may leave the silo.
            using var action = live.Economy.Begin(participants);
            using CatalogDbContext catalog = new(database.CatalogPath);
            SettleDue(action, catalog, shipId, now);
            var settled = Linked(action, shipId);
            action.Commit();
            return settled?.LinkEndsAt > now ? settled.LinkEndsAt : null;
        }
        return link?.LinkEndsAt > now ? link.LinkEndsAt : null;
    }

    internal static bool Restricts(WorldAction world, long shipId, long now) =>
        Linked(world, shipId) is { } link && (link.LinkedPilotId.HasValue || link.LinkEndsAt > now);

    internal static void SettleDue(WorldAction world, CatalogDbContext catalog, long shipId, long now)
    {
        if (Linked(world, shipId) is { LinkedPilotId: not null } hook && hook.LinkEndsAt <= now)
        {
            SkyhookRaids.Advance(world, catalog, hook, now);
        }
    }

    private static SavedSovereigntySkyhook? Linked(WorldAction world, long shipId) =>
        world is EconomyTransaction ? world.Filter<SavedSovereigntySkyhook>(row => row.LinkedShipId == shipId).SingleOrDefault() : null;
}
