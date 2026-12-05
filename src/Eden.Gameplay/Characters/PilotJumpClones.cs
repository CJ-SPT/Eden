using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;

namespace Eden.Gameplay.Characters;

public enum InfomorphSkill
{
    Psychology = 24242,
    Synchronizing = 33399,
    AdvancedPsychology = 33407,
    ElitePsychology = 73910,
}

public sealed record JumpCloneSkills(int Psychology, int AdvancedPsychology, int ElitePsychology, int Synchronizing)
{
    public int Capacity => Psychology + AdvancedPsychology + ElitePsychology;
    public int CooldownHours => JumpCloneRules.BaseCooldownHours - Synchronizing;
}

public sealed record JumpClone(long Id, long StationId, string Name, long? ShipId = null)
{
    public long LocationId => ShipId ?? StationId;
}

public sealed record JumpCloneSnapshot(IReadOnlyList<JumpClone> Clones, long? LastJump)
{
    public IReadOnlyList<InstalledImplant> Implants { get; init; } = [];
}

public sealed record JumpCloneChange(long BalanceCents, long StationId);

public sealed record JumpCloneRemoval(long PilotId, long LocationId, long? VatHostId);

public enum JumpCloneFacilityStatus
{
    Available,
    NoCloneBay,
    Unavailable,
}

public sealed record JumpCloneInstallCheck(JumpCloneFacilityStatus Facility, int Count, int Capacity);

public interface IJumpCloneLossEvents
{
    void Publish(long pilotId, long locationId);
}

public sealed record JumpCloneTransfer(DockedPilot Pilot, IReadOnlyList<InventoryChange> Changes, long BalanceCents, long SourceStationId);

public enum JumpClonePaymentKind
{
    Installation,
    Activation,
}

public sealed record JumpClonePayment(
    long Id,
    long PilotId,
    long StationId,
    long OperatorId,
    JumpClonePaymentKind Kind,
    long AmountCents,
    long BalanceCents,
    long Time
);

public interface IPilotJumpCloneSkills
{
    JumpCloneSkills ReadCloneSkills(long pilotId);
}

public interface IPilotJumpClones : IPilotJumpCloneSkills
{
    JumpCloneSnapshot Read(long pilotId);
    IReadOnlyList<JumpClone> ReadStationClones(long pilotId);
    int? InstallLimit(long pilotId);
    JumpCloneInstallCheck CheckInstallation(long pilotId);
    long Price(long pilotId);
    JumpCloneChange Install(long pilotId);
    JumpCloneChange InstallInStructure(long pilotId);
    int StructureCloneCount(long pilotId, long structureId);
    long? Rename(long pilotId, long cloneId, string name);
    JumpCloneRemoval Destroy(long pilotId, long cloneId);
    JumpCloneTransfer Jump(long pilotId, long expectedShipId, long stationId, long cloneId, long quotedCents);
    void ResetCooldown(long pilotId);
}

public static class JumpCloneRules
{
    // Build 3662168 appConst.costJumpClone; jumpClonesPanel's rename limit.
    public const long FeeCents = 900_000 * MarketDefinitions.CentsPerIsk;
    public const int MaximumNameLength = 100;
    public const int BaseCooldownHours = 24;
    public const long FirstJournalId = 11_000_000_000_000;
    public const int TheraSystem = 31000005;
    private const double PochvenStandingRequired = 3.0;

    public static long Pay(long balance, long quotedCents, long feeCents = FeeCents)
    {
        if (quotedCents != feeCents)
        {
            throw new InvalidDataException("The jump clone fee changed. Request a new quote.");
        }
        if (balance < feeCents)
        {
            throw new InvalidDataException(
                FormattableString.Invariant($"You need {feeCents / MarketDefinitions.CentsPerIsk:N0} ISK to use this jump clone facility.")
            );
        }
        return balance - feeCents;
    }

    public static string Name(string name)
    {
        string value = name.Trim();
        if (value.Length is 0 or > MaximumNameLength || value.Any(char.IsControl))
        {
            throw new InvalidDataException("Choose a jump clone name of 1 to 100 characters without control characters.");
        }
        return value;
    }

    public static void CheckLocation(int systemId, int regionId)
    {
        if (
            regionId == HomeStationRules.PochvenRegion
            || (systemId is >= HomeStationRules.FirstWormholeSystem and <= HomeStationRules.LastWormholeSystem && systemId != TheraSystem)
        )
        {
            throw new InvalidDataException("Remote clone jumps are unavailable in this system.");
        }
    }

    public static void CheckPochvenStanding(double standing)
    {
        // CCP's Triglavian Space service requirements allow only local clone swaps.
        if (standing < PochvenStandingRequired)
        {
            throw new InvalidDataException("You need 3.00 standing with the Triglavian Collective to use this clone facility.");
        }
    }

    public static void CheckTimer(bool sameStation, long? lastJump, JumpCloneSkills skills, long now)
    {
        // CCP's 20.07 change exempts same-station swaps without clearing or
        // restarting the existing cross-station cooldown.
        if (!sameStation && lastJump is long last && now < checked(last + TimeSpan.FromHours(skills.CooldownHours).Ticks))
        {
            throw new InvalidDataException("You must wait for your jump clone cooldown before changing stations.");
        }
    }
}
