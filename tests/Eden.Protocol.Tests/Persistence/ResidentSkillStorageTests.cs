using Eden.Data.World.Skills;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Persistence;

public sealed class ResidentSkillStorageTests
{
    [Fact]
    public void PagedRowsPreserveSparseSignedKeysAcrossPromotionRemovalAndReload()
    {
        EconomyPagedRows<long> rows = new(pageShift: 6);
        for (int offset = 0; offset < 40; offset++)
        {
            rows.Set(long.MinValue + offset, offset);
            rows.Set(64 + offset, offset);
        }
        rows.Set(-1, long.MaxValue);
        rows.Set(long.MaxValue, long.MinValue);
        Assert.Equal(82, rows.Keys.Distinct().Count());

        for (int offset = 0; offset < 38; offset++)
        {
            Assert.True(rows.Remove(long.MinValue + offset, out long removed));
            Assert.Equal(offset, removed);
            Assert.False(rows.TryGetValue(long.MinValue + offset, out _));
        }
        Assert.True(rows.TryGetValue(long.MinValue + 38, out long remaining));
        Assert.Equal(38, remaining);
        Assert.True(rows.TryGetValue(long.MaxValue, out long maximum));
        Assert.Equal(long.MinValue, maximum);

        rows.BeginReload();
        Assert.Empty(rows.Keys);
        rows.Set(64, 0);
        rows.Set(long.MaxValue, long.MaxValue);
        rows.FinishReload();
        Assert.Equal(new[] { 64L, long.MaxValue }, rows.Keys.Order());
        Assert.True(rows.Remove(64, out long zero));
        Assert.Equal(0, zero);
        Assert.False(rows.TryGetValue(64, out _));
        Assert.True(rows.TryGetValue(long.MaxValue, out maximum));
        Assert.Equal(long.MaxValue, maximum);
    }

    [Fact]
    public void SparseSkillHistoryAndRowIdsFollowCommittedSqlIncludingAfterRollback()
    {
        const long pilot = 90000001;
        const long otherPilot = 90000002;
        const long historyId = long.MinValue + 11;
        const long skillRowId = long.MinValue + 13;
        const int oldestSkill = int.MinValue;
        const int movedSkill = int.MaxValue;
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        using (WorldDbContext seed = new(database.Path))
        {
            seed.Database.ExecuteSql(
                $"""
                INSERT INTO WorldSkillHistory(Id,PilotId,Time,TypeId,Points,EventId)
                VALUES ({historyId},{pilot},{long.MinValue},{oldestSkill},{long.MaxValue},{int.MaxValue});
                INSERT INTO WorldPilotSkill(rowid,PilotId,TypeId,Points) VALUES ({skillRowId},{pilot},{oldestSkill},{long.MaxValue});
                """
            );
        }

        using LiveWorld live = new(database, new TestClock(), _ => { });
        Assert.Equal((long.MinValue, oldestSkill, long.MaxValue, int.MaxValue), Fields(Assert.IsType<TrainingLog>(History(pilot))));
        Assert.Equal(long.MaxValue, Points(oldestSkill));
        using (var action = live.Economy.Begin(new(pilots: [pilot])))
        {
            action.Set<TrainingLog>().Find(historyId)!.Points = 9;
            action.Add(
                new PilotSkill
                {
                    PilotId = pilot,
                    TypeId = 0,
                    Points = 7,
                }
            );
            action.Commit();
        }
        using (WorldDbContext world = new(database.Path))
        {
            using var rolledBack = world.Database.BeginTransaction();
            world.Database.ExecuteSql($"UPDATE WorldPilotSkill SET Points=1 WHERE rowid={skillRowId}");
            world.Database.ExecuteSql($"DELETE FROM WorldSkillHistory WHERE Id={historyId}");
            rolledBack.Rollback();
        }
        Assert.Equal(9, History(pilot)!.Points);
        Assert.Equal(7, Points(0));
        Assert.Equal(long.MaxValue, Points(oldestSkill));

        using (WorldDbContext world = new(database.Path))
        {
            Assert.Equal(7, world.Set<PilotSkill>().Find(pilot, 0)!.Points);
            world.Database.ExecuteSql($"DELETE FROM WorldPilotSkill WHERE PilotId={pilot} AND TypeId=0");
            world.Database.ExecuteSql($"UPDATE WorldPilotSkill SET TypeId={movedSkill}, Points=5 WHERE rowid={skillRowId}");
            world.Database.ExecuteSql($"UPDATE WorldSkillHistory SET PilotId={otherPilot} WHERE Id={historyId}");
        }
        Assert.Null(Points(0));
        Assert.Null(Points(oldestSkill));
        Assert.Equal(5, Points(movedSkill));
        Assert.Null(History(pilot));
        Assert.Equal(9, History(otherPilot)!.Points);

        TrainingLog? History(long owner) =>
            live.Economy.Inspect(world =>
                world.Set<TrainingLog>().Where(row => row.PilotId == owner).SingleOrDefault(row => row.Id == historyId)
            );

        long? Points(int type) => live.Economy.Inspect(world => world.Set<PilotSkill>().Find(pilot, type)?.Points);

        static (long Time, int TypeId, long Points, int EventId) Fields(TrainingLog row) => (row.Time, row.TypeId, row.Points, row.EventId);
    }
}
