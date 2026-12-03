using Eden.Data.World.Configuration;
using Eden.Gameplay.Configuration;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Configuration;

[Injectable(InjectionType.Singleton)]
internal sealed class MissionDialogStyleSignal
{
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task Changed => Volatile.Read(ref _changed).Task;

    internal void Publish() => Interlocked.Exchange(ref _changed, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();
}

[Injectable]
internal sealed class MissionDialogStyleStore(WorldDatabase database, MissionDialogStyleSignal signal) : IMissionDialogStyle
{
    private const long ConfigurationId = 1;

    public MissionDialogStyleView Observe() =>
        WorldActionScope.Inspect(
            database,
            world => new MissionDialogStyleView(world.Set<SavedMissionDialogStyle>().Find(ConfigurationId)?.Enabled, signal.Changed)
        );

    public void Set(bool enabled)
    {
        var live =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Mission dialog configuration requires a running world.");
        using var world = live.Economy.Begin();
        var row = world.Set<SavedMissionDialogStyle>().Find(ConfigurationId);
        if ((row?.Enabled ?? true) == enabled)
        {
            return;
        }
        if (row is null)
        {
            world.Add(new SavedMissionDialogStyle { Id = ConfigurationId, Enabled = enabled });
        }
        else
        {
            row.Enabled = enabled;
        }
        world.AfterCommit(signal.Publish);
        world.Commit();
    }
}

internal static class MissionDialogStyleSchema
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedMissionDialogStyle>().ToTable("WorldMissionDialogStyle").HasKey(row => row.Id);
        model.Entity<SavedMissionDialogStyle>().Property(row => row.Id).ValueGeneratedNever();
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS WorldMissionDialogStyle(Id INTEGER PRIMARY KEY,Enabled INTEGER NOT NULL)");
}
