using Eden.Gameplay.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

internal sealed record DiscoveryPlayerReply(DiscoveryProgress Progress, long AnalysisKredits) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["rank"] = DiscoveryTraining.Rank(Progress.Experience),
                ["experience"] = Progress.Experience,
                ["analysisKredits"] = AnalysisKredits,
                ["finishedTutorial"] = Progress.TutorialComplete,
                ["tutorialLevel"] = Progress.TutorialLevel,
            }
        );
}

internal sealed record DiscoveryPlayerUpdated(DiscoveryPlayerReply State) : PilotNotification("OnPlayerStateUpdated")
{
    public override object?[] Arguments => [State];
}

internal sealed record DiscoveryStatisticsReply(DiscoveryProgress Progress) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["project"] = new Dictionary<string, object?> { ["score"] = Progress.Accuracy },
            ["local"] = new Dictionary<string, object?> { ["submitted"] = Progress.Submitted, ["passed"] = Progress.Passed },
        };
}

internal sealed record DiscoveryTaskReply(long PilotId, DiscoveryTask Task, DiscoverySampleOrigin Origin, bool IncludeSolution = false)
    : BlueModel
{
    public override object ToBlue()
    {
        string id = DiscoveryTraining.TaskId(PilotId, Task.Sequence);
        string address = Origin.Address(Task.SampleKey);
        var fields = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["taskID"] = id,
            ["taskId"] = id,
            ["projectID"] = "mcgill-polyseg",
            ["isTrainingSet"] = true,
            ["isTutorial"] = Task.Lesson is not null,
            ["assets"] = new Dictionary<string, object?>
            {
                ["url"] = address,
                ["dimensions"] = new List<object?> { DiscoveryTraining.ImageSize, DiscoveryTraining.ImageSize },
            },
            ["votes"] = new Dictionary<string, object?> { ["highScore"] = 0d, ["avgScore"] = 0d },
            ["classificationCount"] = 0,
        };
        if (IncludeSolution)
        {
            fields["solution"] = new Dictionary<string, object?>
            {
                ["clusters"] = DiscoveryTraining.Sample(Task.SampleKey).Solution.Select(Cluster).ToList(),
            };
        }
        return fields;
    }

    private static object Cluster(DiscoveryPolygon polygon) =>
        new Dictionary<string, object?>
        {
            ["polygons"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["vertices"] = polygon.Vertices.Select(point => (object?)new List<object?> { point.X, 1 - point.Y }).ToList(),
                    ["densityLevel"] = 1,
                },
            },
        };
}

internal sealed record DiscoveryResultReply(long PilotId, DiscoveryResult Result, DiscoveryPlayerReply State, DiscoverySampleOrigin Origin)
    : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["isSolved"] = true,
            ["score"] = Result.Score,
            ["classificationCount"] = 0,
            ["XP_Reward"] = Result.Experience,
            ["ISK_Reward"] = 0,
            ["AK_Reward"] = 0,
            ["loot_crates"] = new List<object?>(),
            ["tier_reward"] = null,
            ["gotBonusXP"] = Result.Bonus,
            ["bonusSamplesAfterClassification"] = Result.Progress.RemainingBonusSamples,
            ["isTraining"] = Result.Task.Lesson is not null || Result.Task.IsPinned,
            ["player"] = new Dictionary<string, object?> { ["score"] = Result.Progress.Accuracy },
            ["playerState"] = State,
            ["task"] = new DiscoveryTaskReply(PilotId, Result.Task, Origin, IncludeSolution: true),
        };
}
