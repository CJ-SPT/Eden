namespace Eden.Gameplay.Combat;

public interface IConcord
{
    NpcShot? Advance(long pilotId, long now);
    void Sweep(long now);
}

public enum ConcordSquadPresence
{
    Fresh,
    Local,
    ElsewhereInSystem,
}

public static class ConcordRules
{
    // Build 3662168 client/types: the criminal-response Captain and Commander,
    // not the similarly named player hulls or ordinary faction police.
    public const int CaptainType = 3885;
    public const int CommanderType = 11125;
    public const int Corporation = 1000125;
    public const int Faction = 500006;
    public const int CaptainCount = 2;
    public const double FormationSpacing = 2000;

    // EVE.js 261108.1 uses a 150 km boundary for an already-present response squad.
    public const double LocalSquadRange = 150_000;
    public static readonly TimeSpan CommanderDelay = TimeSpan.FromSeconds(15);

    // UniWiki reports first actions at 9/8/2 seconds for local squads at 0.5/0.6/1.0,
    // and five extra seconds elsewhere at 0.5/0.6. Eden fills the unreported bands deterministically.
    public static TimeSpan ResponseDelay(double security, ConcordSquadPresence presence = ConcordSquadPresence.Fresh)
    {
        if (!double.IsFinite(security) || security < CrimewatchRules.HighSecurity)
        {
            throw new InvalidDataException("CONCORD responds only in high-security space.");
        }
        int displayed = (int)Math.Round(security * 10, MidpointRounding.AwayFromZero);
        int fresh = displayed switch
        {
            <= 5 => 19,
            6 => 14,
            7 => 10,
            8 => 7,
            _ => 6,
        };
        int seconds = presence switch
        {
            ConcordSquadPresence.Fresh => fresh,
            ConcordSquadPresence.ElsewhereInSystem => fresh + 5,
            ConcordSquadPresence.Local => displayed switch
            {
                <= 5 => 9,
                6 => 8,
                7 => 7,
                8 => 5,
                9 => 4,
                _ => 2,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(presence)),
        };
        return TimeSpan.FromSeconds(seconds);
    }
}
