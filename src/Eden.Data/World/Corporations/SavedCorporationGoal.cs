using System.Text.Json;
using Eden.Gameplay.Corporations;

namespace Eden.Data.World.Corporations;

public sealed class SavedCorporationGoal
{
    public long Id { get; set; }
    public int CorporationId { get; set; }
    public string DataJson { get; set; } = "";

    public CorporationGoal Snapshot() =>
        JsonSerializer.Deserialize<CorporationGoal>(DataJson) ?? throw new InvalidDataException("Invalid saved corporation goal.");

    public void Write(CorporationGoal goal) => DataJson = JsonSerializer.Serialize(goal);
}
