namespace Eden.Data.World.Exploration;

public sealed class SavedDiscoveryProgress
{
    public long PilotId { get; set; }
    public DiscoveryState State { get; set; } = new();
}

public sealed record DiscoveryState
{
    public long Sequence { get; init; }
    public int? ActiveSample { get; init; }
    public int? ActiveLesson { get; init; }
    public int? PinnedSample { get; init; }
    public bool ActiveSamplePinned { get; init; }
    public int Experience { get; init; }
    public int LessonProof { get; init; }
    public int TutorialLevel { get; init; }
    public bool TutorialComplete { get; init; }
    public bool TutorialRewardClaimed { get; init; }
    public long BonusDay { get; init; }
    public int BonusUsed { get; init; }
    public int Submitted { get; init; }
    public int Passed { get; init; }
    public long ScoreTotal { get; init; }
    public long LastSubmittedAt { get; init; }
    public DiscoveryReceipt? Receipt { get; init; }
}

public sealed record DiscoveryReceipt(string AnswerHash, int Score, int Experience, bool Bonus);
