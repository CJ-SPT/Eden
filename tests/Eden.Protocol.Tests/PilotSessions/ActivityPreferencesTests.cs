using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class ActivityPreferencesTests
{
    [Fact]
    public async Task NativeActivityBadgesAndPopupPreferenceArePrivateAndSurviveCheckpoint()
    {
        const long firstActivity = 19;
        const long secondActivity = 42;
        using TestWorld db = new(liveWorld: true);
        WorldDatabase database = new(db.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.AddRange(
                new SourceRecord
                {
                    Dataset = "client/newactivities",
                    Key = "19",
                    Data = "{}",
                },
                new SourceRecord
                {
                    Dataset = "client/newactivities",
                    Key = "42",
                    Data = "{}",
                }
            );
            catalog.SaveChanges();
        }
        database.Catalog.PrepareRuntime();

        using var scope = db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var pilot = db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(db.Store, p, TimeProvider.System, new(), db.Objects),
            42,
            SignedSettings.Empty
        );
        PilotCallResult Call(string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "activityMgr", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        Assert.Same(PilotCallResult.Unsupported, Call("GetActivityBadgeStatuses", []));
        context.Select(pilot);
        Assert.Empty(Assert.IsType<List<object?>>(Reply(Call("GetActivityBadgeStatuses", []))));
        Assert.Equal(1L, Reply(Call("GetActivitiesPopState", [])));
        Assert.Equal(true, Reply(Call("ActivitySeen", [secondActivity])));
        Assert.Equal(true, Reply(Call("ActivitySeen", [firstActivity])));
        Assert.Equal(true, Reply(Call("ActivitySeen", [secondActivity])));
        Assert.Equal(false, Reply(Call("ActivitySeen", [long.MaxValue])));
        Assert.Equal(false, Reply(Call("ActivitySeen", [0L])));
        Assert.Equal(
            new object?[] { firstActivity, secondActivity },
            Assert.IsType<List<object?>>(Reply(Call("GetActivityBadgeStatuses", [])))
        );
        Assert.Equal(true, Reply(Call("SetActivitiesPopState", [false])));
        Assert.Equal(0L, Reply(Call("GetActivitiesPopState", [])));
        Assert.Equal(true, Reply(Call("SetActivitiesPopState", [1L])));
        Assert.Equal(1L, Reply(Call("GetActivitiesPopState", [])));
        Assert.Equal(true, Reply(Call("SetActivitiesPopState", [0L])));
        Assert.IsType<PilotCallResult.Failure>(Call("ActivitySeen", [firstActivity, 90000002L]));
        Assert.IsType<PilotCallResult.Failure>(Call("SetActivitiesPopState", [true], new() { ["pilotID"] = 90000002L }));
        Assert.IsType<PilotCallResult.Failure>(Call("SetActivitiesPopState", [2L]));

        string snapshot = Path.Combine(Path.GetDirectoryName(db.Path)!, "activity-checkpoint.sqlite");
        await LiveWorld.Find(db.Path)!.FlushAsync();
        File.Copy(db.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), population: new TestNpcPopulationSeeder(), liveWorld: true);
        var preferences = reopened.GetRequiredService<IPilotActivityPreferences>();
        Assert.Equal([firstActivity, secondActivity], preferences.ReadSeen(pilot.PilotId));
        Assert.False(preferences.AutoPopup(pilot.PilotId));
        Assert.Empty(preferences.ReadSeen(90000002));
        Assert.True(preferences.AutoPopup(90000002));
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
