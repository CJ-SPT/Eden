using Eden.Gameplay.Exploration;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class DiscoveryTrainingHandler(IDiscoveryTraining training, DiscoverySampleOrigin origin, IAnalysisKreditWallet analysis)
    : ISelectedPilotCallHandler
{
    // Build 3662168 StaticTaskProject sends the caller's lesson code as a keyword.
    private static readonly string[] s_lessonCodes =
    [
        "ed134308-e080-49bc-be56-169a5f839c96",
        "be362d8b-4ff4-448b-877f-23b8c2cb4fe0",
        "eb4c6403-e878-43cf-a009-9c8c566ae90f",
        "21cbef0c-684e-4a4c-b1fe-be6e24d894c2",
        "ff9f9a21-954b-4c1c-9a54-16b21cf17670",
    ];

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "ProjectDiscovery")
        {
            return PilotCallResult.Unsupported;
        }
        long pilot = context.Pilot.PilotId;
        try
        {
            return (service, method) switch
            {
                ("ProjectDiscovery", "get_new_task") => new DiscoveryTaskReply(
                    pilot,
                    training.Issue(pilot, ReadLesson(args, keywords)),
                    origin
                ),
                ("ProjectDiscovery", "fix_task_id") => PinSample(context, args, keywords),
                ("ProjectDiscovery", "post_classification") => Submit(context, ReadAnswer(args, keywords)),
                ("ProjectDiscovery", "get_player_statistics") => Statistics(pilot, args, keywords),
                ("ProjectDiscovery", "get_total_needed_xp") => NeededExperience(args, keywords),
                ("ProjectDiscovery", "is_enabled") when NoArguments(args, keywords) => true,
                ("ProjectDiscovery", "get_player_state") when NoArguments(args, keywords) => Player(pilot, training.Read(pilot)),
                ("ProjectDiscovery", "initialize_tutorial_status" or "get_tutorial_completion_status") when NoArguments(args, keywords) =>
                    training.Read(pilot).TutorialComplete,
                ("ProjectDiscovery", "get_tutorial_level") when NoArguments(args, keywords) => training.Read(pilot).TutorialLevel,
                ("ProjectDiscovery", "get_maximum_bonus_samples") when NoArguments(args, keywords) => DiscoveryTraining.BonusSamples,
                ("ProjectDiscovery", "get_remaining_bonus_samples") when NoArguments(args, keywords) => training
                    .Read(pilot)
                    .RemainingBonusSamples,
                ("ProjectDiscovery", "get_tutorial_xp_reward") when NoArguments(args, keywords) => DiscoveryTraining.TutorialExperience,
                ("ProjectDiscovery", "get_is_player_entitled_to_tutorial_reward") when NoArguments(args, keywords) => training
                    .Read(pilot)
                    .TutorialRewardAvailable,
                ("ProjectDiscovery", "increase_tutorial_level") when NoArguments(args, keywords) => RefreshTutorial(
                    context,
                    DiscoveryTutorialAction.Advance
                ),
                ("ProjectDiscovery", "reset_tutorial") when NoArguments(args, keywords) => RefreshTutorial(
                    context,
                    DiscoveryTutorialAction.Reset
                ),
                ("ProjectDiscovery", "skip_tutorial") when NoArguments(args, keywords) => RefreshTutorial(
                    context,
                    DiscoveryTutorialAction.Skip
                ),
                ("ProjectDiscovery", "give_tutorial_rewards") when NoArguments(args, keywords) => ClaimTutorial(context),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        catch (OverflowException)
        {
            return new PilotCallResult.Failure("Discovery progress is outside the supported range.");
        }
    }

    private DiscoveryPlayerReply Player(long pilot, DiscoveryProgress progress) => new(progress, analysis.Balance(pilot));

    private DiscoveryResultReply Submit(PilotCallContext context, DiscoveryAnswer answer)
    {
        long pilot = context.Pilot.PilotId;
        var result = training.Submit(pilot, answer);
        var state = Player(pilot, result.Progress);
        if (!result.IsReplay)
        {
            context.Notifications.Add(new DiscoveryPlayerUpdated(state));
        }
        return new(pilot, result, state, origin);
    }

    private DiscoveryPlayerReply RefreshTutorial(PilotCallContext context, DiscoveryTutorialAction action)
    {
        long pilot = context.Pilot.PilotId;
        bool changed = training.Tutorial(pilot, action);
        var state = Player(pilot, training.Read(pilot));
        if (changed)
        {
            context.Notifications.Add(new DiscoveryPlayerUpdated(state));
        }
        return state;
    }

    private bool ClaimTutorial(PilotCallContext context)
    {
        long pilot = context.Pilot.PilotId;
        if (!training.Tutorial(pilot, DiscoveryTutorialAction.Claim))
        {
            return false;
        }
        context.Notifications.Add(new DiscoveryPlayerUpdated(Player(pilot, training.Read(pilot))));
        return true;
    }

    private PilotCallResult PinSample(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if ((context.Roles & (long)PilotRole.Content) == 0)
        {
            return new PilotCallResult.Failure("Discovery sample pinning requires the content role.");
        }
        if (keywords is { Count: > 0 } || args is not [long sample] || sample is < 0 or > DiscoveryTraining.SampleCount)
        {
            throw new InvalidDataException("Choose a known local Discovery sample or clear the pin with zero.");
        }
        training.PinSample(context.Pilot.PilotId, sample == 0 ? null : (int)sample - 1);
        return PilotCallResult.None;
    }

    private static long NeededExperience(object?[] args, Dictionary<string, object?>? keywords) =>
        keywords is not { Count: > 0 } && args is [long rank] && rank is > 0 and <= int.MaxValue
            ? DiscoveryTraining.ExperienceForRank((int)rank)
            : throw new InvalidDataException("Choose a positive Discovery rank.");

    private DiscoveryStatisticsReply Statistics(long pilot, object?[] args, Dictionary<string, object?>? keywords)
    {
        // The window uses a keyword and the header uses a positional Boolean.
        if (keywords is { Count: > 0 })
        {
            if (args.Length != 0 || keywords.Count != 1 || !keywords.TryGetValue("get_history", out var history))
            {
                throw new InvalidDataException("Choose whether to include Discovery history.");
            }
            _ = BlueRead.Boolean(history);
        }
        else if (args.Length != 0 && args is not [bool])
        {
            throw new InvalidDataException("Choose whether to include Discovery history.");
        }
        return new(training.Read(pilot));
    }

    private static bool NoArguments(object?[] args, Dictionary<string, object?>? keywords) =>
        args.Length == 0 && keywords is not { Count: > 0 };

    private static int? ReadLesson(object?[] args, Dictionary<string, object?>? keywords)
    {
        if (NoArguments(args, keywords))
        {
            return null;
        }
        if (
            args.Length == 0
            && keywords is { Count: 2 }
            && keywords.TryGetValue("is_tutorial_task", out var tutorial)
            && BlueRead.Boolean(tutorial)
            && keywords.TryGetValue("original_code", out var code)
            && Array.IndexOf(s_lessonCodes, BlueRead.Text(code)) is >= 0 and var lesson
        )
        {
            return lesson;
        }
        throw new InvalidDataException("Choose a known Discovery exercise.");
    }

    private static DiscoveryAnswer ReadAnswer(object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [var answer, var duration] || keywords is { Count: > 0 })
        {
            throw new InvalidDataException("Submit Discovery polygons and timing fields.");
        }
        var fields = BlueRead.Fields(answer);
        _ = BlueRead.Fields(duration); // Client timing is display telemetry. The resident world enforces its own cadence.
        bool skip = BlueRead.Boolean(fields.GetValueOrDefault("skip"));
        if (fields.GetValueOrDefault("polygons") is not List<object?> { Count: <= DiscoveryTraining.MaxPolygons } polygons)
        {
            throw new InvalidDataException("Submit a bounded list of Discovery polygons.");
        }
        string? task = null;
        foreach (string field in new[] { "taskID", "taskId", "id" })
        {
            if (fields.TryGetValue(field, out var value))
            {
                string identity = BlueRead.Text(value);
                if (identity.Length is 0 or > 64 || task is not null && task != identity)
                {
                    throw new InvalidDataException("Supply one current Discovery sample identifier.");
                }
                task = identity;
            }
        }
        return new(skip, polygons.Select(ReadPolygon).ToArray(), task);
    }

    private static DiscoveryPolygon ReadPolygon(object? value)
    {
        if (
            BlueRead.Fields(value).GetValueOrDefault("vertices")
            is not List<object?> { Count: >= 3 and <= DiscoveryTraining.MaxVertices } vertices
        )
        {
            throw new InvalidDataException("Submit a bounded list of Discovery polygon vertices.");
        }
        return new(
            vertices
                .Select(point =>
                {
                    IReadOnlyList<object?> coordinates = point as List<object?> ?? (IReadOnlyList<object?>)BlueRead.Tuple(point, 2);
                    if (coordinates.Count != 2)
                    {
                        throw new InvalidDataException("Submit two coordinates per Discovery vertex.");
                    }
                    // drawingpolygon transforms screen coordinates to bottom-up fractions.
                    return new DiscoveryPoint(BlueRead.Number(coordinates[0]), 1 - BlueRead.Number(coordinates[1]));
                })
                .ToArray()
        );
    }
}
