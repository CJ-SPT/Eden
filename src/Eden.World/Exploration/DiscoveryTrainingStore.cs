using System.Security.Cryptography;
using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable]
internal sealed class DiscoveryTrainingStore(WorldDatabase database, TimeProvider clock) : IDiscoveryTraining
{
    private const int MaximumSampleExperience = 50;
    private const int CompleteLessonProof = (1 << DiscoveryTraining.TutorialLessons) - 1;

    public DiscoveryProgress Read(long pilotId) =>
        Resident.Inspect(world => View(world.Set<SavedDiscoveryProgress>().Find(pilotId)?.State ?? new(), Now));

    public DiscoveryTask Issue(long pilotId, int? lesson)
    {
        if (lesson is < 0 or >= DiscoveryTraining.TutorialLessons)
        {
            throw new InvalidDataException("Choose a known Discovery exercise.");
        }
        using var world = Resident.Begin(new(pilots: [pilotId]));
        var row = Progress(world, pilotId);
        var state = row.State;
        if (state.ActiveSample is not null && state.ActiveLesson == lesson && state.Receipt is null)
        {
            return Task(state);
        }
        int? pinned = lesson is null ? state.PinnedSample : null;
        int key = lesson is int guidedLesson ? DiscoveryTraining.LessonLayout(guidedLesson) : pinned ?? NextSample(state.ActiveSample);
        row.State = state with
        {
            Sequence = checked(state.Sequence + 1),
            ActiveSample = key,
            ActiveLesson = lesson,
            ActiveSamplePinned = pinned is not null,
            Receipt = null,
        };
        world.Commit();
        return Task(row.State);
    }

    public DiscoveryResult Submit(long pilotId, DiscoveryAnswer answer)
    {
        DiscoveryTraining.Validate(answer);
        string fingerprint = Convert.ToHexString(
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { answer.Skip, answer.Polygons }))
        );
        using var world = Resident.Begin(new(pilots: [pilotId]));
        var row = Progress(world, pilotId);
        var state = row.State;
        var task = Task(state);
        long now = Now;
        if (answer.TaskId is not null && answer.TaskId != DiscoveryTraining.TaskId(pilotId, task.Sequence))
        {
            throw new InvalidDataException("Submit the current Discovery sample.");
        }
        if (state.Receipt is { } receipt)
        {
            return fingerprint == receipt.AnswerHash
                ? Result(task, state, receipt, now, replay: true)
                : throw new InvalidDataException("This sample has already been submitted.");
        }
        if (state.LastSubmittedAt != 0 && now - state.LastSubmittedAt < TimeSpan.TicksPerSecond)
        {
            throw new InvalidDataException("Allow one second before submitting another sample.");
        }

        double score = DiscoveryTraining.Score(DiscoveryTraining.Sample(task.SampleKey), answer);
        bool passed = !answer.Skip && score > DiscoveryTraining.PassingScore;
        int units = (int)Math.Round(score * DiscoveryTraining.ScoreScale);
        int used = state.BonusDay == Day(now) ? state.BonusUsed : 0;
        bool earnsExperience = passed && task.Lesson is null && !task.IsPinned;
        bool bonus = earnsExperience && used < DiscoveryTraining.BonusSamples;
        int experience = earnsExperience ? (int)Math.Round(score * MaximumSampleExperience) * (bonus ? 2 : 1) : 0;
        receipt = new(fingerprint, units, experience, bonus);
        row.State = state with
        {
            Experience = checked(state.Experience + experience),
            LessonProof = passed && task.Lesson is int lesson ? state.LessonProof | (1 << lesson) : state.LessonProof,
            BonusDay = Day(now),
            BonusUsed = used + (bonus ? 1 : 0),
            Submitted = checked(state.Submitted + (task.IsPinned ? 0 : 1)),
            Passed = checked(state.Passed + (passed && !task.IsPinned ? 1 : 0)),
            ScoreTotal = checked(state.ScoreTotal + (task.IsPinned ? 0 : units)),
            LastSubmittedAt = now,
            Receipt = receipt,
        };
        world.Commit();
        return Result(task, row.State, receipt, now);
    }

    public bool Tutorial(long pilotId, DiscoveryTutorialAction action)
    {
        using var world = Resident.Begin(new(pilots: [pilotId]));
        var row = Progress(world, pilotId);
        var state = row.State;
        row.State = action switch
        {
            DiscoveryTutorialAction.Reset => state with
            {
                TutorialComplete = false,
                TutorialLevel = 0,
                LessonProof = 0,
                ActiveSample = null,
                ActiveLesson = null,
                ActiveSamplePinned = false,
                Receipt = null,
            },
            DiscoveryTutorialAction.Skip when Entitled(state) => AwardTutorial(state),
            DiscoveryTutorialAction.Skip => state with { TutorialComplete = true },
            DiscoveryTutorialAction.Advance
                when state.TutorialLevel < DiscoveryTraining.TutorialLessons && (state.LessonProof & (1 << state.TutorialLevel)) != 0 =>
                state with
                {
                    TutorialLevel = state.TutorialLevel + 1,
                },
            DiscoveryTutorialAction.Claim when Entitled(state) => AwardTutorial(state),
            _ => state,
        };
        if (row.State == state)
        {
            return false;
        }
        world.Commit();
        return true;
    }

    public void PinSample(long pilotId, int? sampleKey)
    {
        if (sampleKey is int key && !DiscoveryTraining.Available(key))
        {
            throw new InvalidDataException("Choose a known local Discovery sample.");
        }
        using var world = Resident.Begin(new(pilots: [pilotId]));
        var row = Progress(world, pilotId);
        if (row.State.PinnedSample != sampleKey)
        {
            row.State = row.State with { PinnedSample = sampleKey };
            world.Commit();
        }
    }

    private static SavedDiscoveryProgress Progress(WorldAction world, long pilotId)
    {
        if (!world.PilotExists(pilotId))
        {
            throw new InvalidDataException("Choose a pilot before starting Discovery.");
        }
        return world.Set<SavedDiscoveryProgress>().Find(pilotId) ?? world.Add(new SavedDiscoveryProgress { PilotId = pilotId }).Entity;
    }

    private static DiscoveryProgress View(DiscoveryState state, long now) =>
        new(
            state.Experience,
            state.TutorialComplete,
            state.TutorialLevel,
            Entitled(state),
            DiscoveryTraining.BonusSamples - (state.BonusDay == Day(now) ? state.BonusUsed : 0),
            state.Submitted,
            state.Passed,
            state.Submitted == 0 ? 0 : (double)state.ScoreTotal / state.Submitted / DiscoveryTraining.ScoreScale
        );

    private static DiscoveryTask Task(DiscoveryState state) =>
        state.ActiveSample is int key
            ? new(state.Sequence, key, state.ActiveLesson, state.ActiveSamplePinned)
            : throw new InvalidDataException("Request a Discovery sample before submitting.");

    private static DiscoveryResult Result(
        DiscoveryTask task,
        DiscoveryState state,
        DiscoveryReceipt receipt,
        long now,
        bool replay = false
    ) => new(task, View(state, now), (double)receipt.Score / DiscoveryTraining.ScoreScale, receipt.Experience, receipt.Bonus, replay);

    private static bool Entitled(DiscoveryState state) => !state.TutorialRewardClaimed && state.LessonProof == CompleteLessonProof;

    private static DiscoveryState AwardTutorial(DiscoveryState state) =>
        state with
        {
            TutorialComplete = true,
            TutorialLevel = DiscoveryTraining.TutorialLessons,
            TutorialRewardClaimed = true,
            Experience = checked(state.Experience + DiscoveryTraining.TutorialExperience),
        };

    private static int NextSample(int? previous)
    {
        int key;
        do
        {
            key = RandomNumberGenerator.GetInt32(DiscoveryTraining.SampleCount);
        } while (key == previous || DiscoveryTraining.IsLessonLayout(key));
        return key;
    }

    private static long Day(long time) => time / TimeSpan.TicksPerDay;

    private ResidentEconomy Resident =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Discovery training requires the running world.");

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
}
