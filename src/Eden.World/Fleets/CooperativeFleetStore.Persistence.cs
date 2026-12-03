using System.Text.Json;
using Eden.Data.World.Fleets;
using Eden.Gameplay.Fleets;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Fleets;

internal sealed partial class CooperativeFleetStore
{
    internal void Restore(WorldDbContext world)
    {
        var saved = world.Database.SqlQueryRaw<SavedFleetWorld>("SELECT Payload FROM WorldFleetState WHERE Id=1").SingleOrDefault();
        if (saved is not null)
        {
            var state =
                JsonSerializer.Deserialize<FleetStateCapture>(saved.Payload)
                ?? throw new InvalidDataException("The saved fleet state is empty.");
            _world.RestorePersistentState(state, Now);
        }
    }

    internal (long Generation, FleetStateCapture? State) Capture(Func<long> observeGeneration, long savedGeneration)
    {
        lock (_gate)
        {
            Maintain();
            long generation = observeGeneration();
            return (generation, generation == savedGeneration ? null : _world.CapturePersistentState());
        }
    }

    internal static void Project(WorldDbContext world, FleetStateCapture state)
    {
        string payload = JsonSerializer.Serialize(state);
        world.Database.ExecuteSql(
            $"INSERT INTO WorldFleetState(Id,Payload) VALUES(1,{payload}) ON CONFLICT(Id) DO UPDATE SET Payload=excluded.Payload"
        );
    }
}
