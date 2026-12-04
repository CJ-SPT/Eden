namespace Eden.Data.World.Sovereignty;

public sealed class SavedSovereigntySkyhook
{
    public long Id { get; set; }
    public int SystemId { get; set; }
    public long PlanetId { get; set; }
    public int CorporationId { get; set; }
    public bool Active { get; set; }
    public long OnlineAt { get; set; }
    public long UpdatedAt { get; set; }
    public long Secured { get; set; }
    public long Surplus { get; set; }
    public long? CollectionAccessGroupId { get; set; }
    public long? SiloId { get; set; }
    public long? TheftStartsAt { get; set; }
    public double? SiloShield { get; set; }
    public long? LinkedPilotId { get; set; }
    public long? LinkedShipId { get; set; }
    public long LinkStartedAt { get; set; }
    public long LinkEndsAt { get; set; }
    public int LinkAlertWave { get; set; }
    public long? WindowAlertAt { get; set; }
    public string OrbitalPolicy { get; set; } = "";
    public bool NeedsOnlineNotice { get; set; }
}
