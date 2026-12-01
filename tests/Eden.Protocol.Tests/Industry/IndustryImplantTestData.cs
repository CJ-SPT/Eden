using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Industry;

internal static class IndustryImplantTestData
{
    private const int Cybernetics = 3411;
    internal const int Manufacturing = 27171;
    internal const int TimeResearch = 27179;
    internal const int MaterialResearch = 27181;
    internal const int Copying = 27184;
    internal const int Reprocessing = 27169;

    internal static long Prepare(TestWorld db, DockedPilot pilot, int type)
    {
        PassiveCatalogFixture.LoadImplants(new WorldDatabase(db.Path).CatalogPath, new HashSet<int> { Cybernetics, type });
        long id = InventoryDefinitions.FirstOwnedItemId + 42;
        using WorldDbContext world = new(db.Path);
        world.Set<Pilot>().Include(row => row.Account).Single(row => row.Id == pilot.PilotId).Account.CloneGrade = AccountCloneGrade.Omega;
        world.Add(
            new PilotSkill
            {
                PilotId = pilot.PilotId,
                TypeId = Cybernetics,
                Points = TrainedSkill.PointsForLevel(3, 5),
            }
        );
        world.Add(
            new OwnedItem
            {
                Id = id,
                OwnerId = pilot.PilotId,
                TypeId = type,
                LocationId = pilot.StationId,
                FlagId = (int)InventoryFlag.Hangar,
                Quantity = 1,
            }
        );
        world.SaveChanges();
        return id;
    }
}
