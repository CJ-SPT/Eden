using System.Text.Json;
using Eden.Gameplay.Corporations;

namespace Eden.Data.World.Corporations;

public sealed class SavedFreelanceProject
{
    public long Id { get; set; }
    public int CorporationId { get; set; }
    public string Token { get; set; } = "";
    public long? Deadline { get; set; }
    public ProjectContributionKind Kind { get; set; }
    public string DataJson { get; set; } = "";

    public FreelanceProject Snapshot() =>
        JsonSerializer.Deserialize<FreelanceProject>(DataJson) ?? throw new InvalidDataException("Invalid saved freelance project.");

    public void Write(FreelanceProject project)
    {
        Token = project.Id.ToString("N");
        CorporationId = project.CorporationId;
        Deadline = project.State == FreelanceProjectState.Active ? project.Draft.Deadline : null;
        Kind = project.Draft.Kind;
        DataJson = JsonSerializer.Serialize(project);
    }
}

public sealed class SavedFreelanceParticipation
{
    public long Id { get; set; }
    public long ProjectId { get; set; }
    public long PilotId { get; set; }
    public long ContributionPilotId { get; set; }
    public FreelanceParticipationState State { get; set; }
    public ulong Progress { get; set; }
    public ulong Redeemed { get; set; }
    public decimal FractionalProgress { get; set; }

    public FreelanceParticipant Snapshot() => new(PilotId, State, Progress, Redeemed);
}

public sealed class SavedFreelanceDelivery
{
    public long Id { get; set; }
    public long PilotId { get; set; }
    public string Token { get; set; } = "";
    public uint Quantity { get; set; }
}
