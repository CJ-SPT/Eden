namespace Eden.Data.World.Planetary;

public sealed class SavedPlanetaryResources
{
    public int PlanetId { get; set; }
    public string StateJson { get; set; } = "[]";
}
