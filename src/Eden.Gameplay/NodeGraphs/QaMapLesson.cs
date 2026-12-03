using System.Collections.Immutable;

namespace Eden.Gameplay.NodeGraphs;

public abstract record QaMapLessonEvent(Guid ClientInstanceId)
{
    public sealed record Start(Guid ClientInstanceId, Guid ServerInstanceId, int LocationId, int Task) : QaMapLessonEvent(ClientInstanceId);

    public sealed record Activate(Guid ClientInstanceId, int Task) : QaMapLessonEvent(ClientInstanceId);

    public sealed record Stop(Guid ClientInstanceId) : QaMapLessonEvent(ClientInstanceId);
}

public static class QaMapLessonRules
{
    // Build 3662168 character-scoped [MAP Onboarding] Server Graph and its installed client lesson family.
    public const int ServerGraphId = 976;
    public const int ClientGraphId = 977;
    public const int OpportunitiesGraphId = 987;
    public const int FirstCheckpoint = 101;
    public const int CompletedCheckpoint = 106;
    public const string ActivateTask = "server_on_activate_task";
    public const string CompleteTask = "client_complete_task";
    public const string OffPath = "client_off_path";
    public const string Disabled = "client_disabled";

    public static ImmutableArray<int> TaskGraphs { get; } = [979, 980, 981, 982, 983];

    public static int Task(int checkpoint) => checkpoint - FirstCheckpoint + 1;
}
