using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Mail;
using Eden.Data.World.Planetary;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Repair;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Corporations;
using Eden.World.Mail;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Planetary;

internal static class PlanetaryOfficeCombat
{
    // Build 3662168 dogma.const and type 2233. Both timing attributes are in seconds.
    private const DogmaAttributeId ReinforcementDuration = (DogmaAttributeId)1612;
    private const DogmaAttributeId ReinforcementVariance = (DogmaAttributeId)1613;
    private static readonly CatalogDefinition<HullDefense> s_defenses = new(
        "planetary-office-defense",
        (catalog, type) => ShipHealth.DefenseFrom(catalog.FittingAttributes(type))
    );

    internal static SavedPlanetaryOffice? Find(WorldAction world, long id) =>
        PlanetaryRules.IsOffice(id) ? world.Set<SavedPlanetaryOffice>().Find(PlanetaryRules.OfficePlanet(id)) : null;

    internal static bool Available(SavedPlanetaryOffice office, long now) =>
        office.Stage != PlanetaryOfficeStage.Destroyed && office.ReinforcedUntil <= now;

    internal static bool CanTransfer(WorldAction world, int oldOwner, int newOwner, long now) =>
        CorporationWarStore.Organization(world, oldOwner) == CorporationWarStore.Organization(world, newOwner)
        || !CorporationWarStore.HasPendingOrActiveWar(world, oldOwner, now);

    internal static CrimewatchFlag Check(WorldAction world, CatalogDbContext catalog, SavedPlanetaryOffice office, long? attacker, long now)
    {
        if (!Available(office, now))
        {
            throw new InvalidDataException("The customs office is invulnerable or unavailable.");
        }
        double security = catalog.Definitions.SystemSecurity.GetValueOrDefault(office.SystemId);
        if (!PlayerOwned(office) || security < CrimewatchRules.HighSecurity)
        {
            return CrimewatchFlag.None;
        }
        var pilot = attacker is long id ? world.Pilots.Find(id) : null;
        if (pilot is null)
        {
            throw new InvalidDataException("A pilot must authorize the attack on this customs office.");
        }
        var account = world.Set<Account>().Find(pilot.AccountId);
        return CrimewatchRules
            .Decide(
                new(
                    security,
                    pilot.SafetyLevel,
                    account?.GradeAt(now) == AccountCloneGrade.Alpha,
                    false,
                    CrimewatchFlag.None,
                    false,
                    false,
                    CorporationWarTarget: CorporationWarStore.HasActiveWar(world, pilot.CorporationId, office.CorporationId, now),
                    CorporationFriendlyFire: CrimewatchPersistence.CorporationFriendlyFire(
                        world,
                        pilot.CorporationId,
                        office.CorporationId,
                        now
                    )
                )
            )
            .Flag;
    }

    internal static void Aggress(
        WorldAction world,
        CatalogDbContext catalog,
        SavedPlanetaryOffice office,
        long attacker,
        long now,
        long end
    )
    {
        var flag = Check(world, catalog, office, attacker, now);
        var pilot = world.Pilots.Find(attacker)!;
        long id = PlanetaryRules.OfficeId(office.PlanetId);
        StructureCombatTargets.Record(world, pilot.ActiveShipId, id, now, end);
        var timer = CrimewatchPersistence.State(world, attacker);
        timer.SystemId = office.SystemId;
        timer.Apply(CrimewatchRules.Player(timer.Timers(), end, flag, true, now));
        if (flag == CrimewatchFlag.Criminal)
        {
            ConcordPersistence.Schedule(world, catalog, pilot, now);
        }
    }

    internal static ShipHealth RepairHealth(WorldAction world, CatalogDbContext catalog, SavedPlanetaryOffice office, long now)
    {
        StructureMissileSettlement.Advance(world, catalog, office.SystemId, now);
        if (!Available(office, now))
        {
            throw new InvalidDataException("A reinforced or destroyed customs office cannot receive remote repairs.");
        }
        var defense = catalog.Definition(s_defenses, PlanetaryOrbitStore.OfficeType(office, now));
        return new(PlanetaryRules.OfficeId(office.PlanetId), defense, Read(office, defense, now));
    }

    internal static void SaveHealth(SavedPlanetaryOffice office, HullDamage health, long now, long reinforcedUntil = 0)
    {
        office.CombatJson = JsonSerializer.Serialize(new PlanetaryOfficeDamage(health, now));
        office.ReinforcedUntil = reinforcedUntil;
    }

    internal static void Assist(WorldAction world, CatalogDbContext catalog, Pilot pilot, SavedPlanetaryOffice office, long now, long end)
    {
        world.RequireUncloaked(pilot.ActiveShipId);
        if (!PlayerOwned(office))
        {
            return;
        }
        long id = PlanetaryRules.OfficeId(office.PlanetId);
        long pvp =
            world.Filter<SavedPilotHostility>(row => row.TargetShipId == id && row.ExpiresAt > now).Max(row => (long?)row.ExpiresAt) ?? 0;
        if (pvp == 0)
        {
            return;
        }
        double security = CrimewatchPersistence.Security(catalog, office.SystemId);
        bool thirdPartyWar =
            security > 0
            && CorporationWarStore.Organization(world, pilot.CorporationId) != CorporationWarStore.Organization(world, office.CorporationId)
            && CorporationWarStore.ParticipatesInActiveWar(world, office.CorporationId, now);
        var flag = AssistanceRules.Decide(
            new(
                security,
                pilot.SafetyLevel,
                world.Set<Account>().Find(pilot.AccountId)?.GradeAt(now) == AccountCloneGrade.Alpha,
                CrimewatchFlag.None,
                false,
                false,
                true,
                ThirdPartyCorporationWarCombat: thirdPartyWar
            )
        );
        var timer = CrimewatchPersistence.State(world, pilot.Id);
        timer.SystemId = office.SystemId;
        var target = CrimewatchTimers.Empty with { Pvp = new(now, pvp) };
        timer.Apply(AssistanceRules.Apply(timer.Timers(), target, flag, now, end));
        if (flag.Flag == CrimewatchFlag.Criminal)
        {
            ConcordPersistence.Schedule(world, catalog, pilot, now);
        }
    }

    internal static PlanetaryOrbitalContact Presentation(WorldAction world, CatalogDbContext catalog, SavedPlanetaryOffice office, long now)
    {
        int type = PlanetaryOrbitStore.OfficeType(office, now);
        var defense = catalog.Definition(s_defenses, type);
        var current = Read(office, defense, now);
        var state = office.Stage switch
        {
            PlanetaryOfficeStage.Unanchored => PlanetaryOrbitalState.Unanchored,
            PlanetaryOfficeStage.Gantry when office.StageEndsAt > now => PlanetaryOrbitalState.Anchoring,
            PlanetaryOfficeStage.Gantry => PlanetaryOrbitalState.Anchored,
            PlanetaryOfficeStage.Onlining when office.StageEndsAt > now => PlanetaryOrbitalState.Onlining,
            _ when office.ReinforcedUntil > now => PlanetaryOrbitalState.ShieldReinforce,
            _ => PlanetaryOrbitalState.Idle,
        };
        long? deadline = state switch
        {
            PlanetaryOrbitalState.ShieldReinforce => office.ReinforcedUntil,
            PlanetaryOrbitalState.Anchoring or PlanetaryOrbitalState.Onlining => office.StageEndsAt,
            _ => null,
        };
        var presentationDefense =
            state == PlanetaryOrbitalState.ShieldReinforce ? defense with { ShieldRechargeMilliseconds = 0 } : defense;
        return new(state, deadline, new(PlanetaryRules.OfficeId(office.PlanetId), presentationDefense, current));
    }

    internal static CombatDamageSettlement Apply(
        WorldAction world,
        CatalogDbContext catalog,
        SavedPlanetaryOffice office,
        DamageVector incoming,
        long now,
        CombatParty attacker
    )
    {
        long id = PlanetaryRules.OfficeId(office.PlanetId);
        int type = PlanetaryOrbitStore.OfficeType(office, now);
        var defense = catalog.Definition(s_defenses, type);
        var before = Read(office, defense, now);
        if (incoming.Total == 0 || !Available(office, now))
        {
            return new(new(id, defense, before), 0, false, null);
        }
        bool canReinforce = PlayerOwned(office) && PlanetaryOrbitStore.OfficeOnline(office, now);
        var hit = PlanetaryOfficeCombatRules.Apply(defense, before, incoming, canReinforce, out bool reinforce);
        bool destroyed = hit.Remaining.Destroyed;
        if (hit.Applied > 0)
        {
            SaveHealth(office, hit.Remaining, now, reinforce ? ReinforcementEnd(catalog, office, id, now) : 0);
            ProjectContributions.RecordStructureDamage(
                world,
                catalog,
                attacker.CharacterId,
                id,
                type,
                office.SystemId,
                office.CorporationId,
                hit.Applied,
                now
            );
            if (PlayerOwned(office))
            {
                PilotInteractionHistoryStore.Damage(world, id, attacker, hit.Applied);
                Notice(world, catalog, office, type, before, hit.Remaining, defense, now, attacker, reinforce);
                if (destroyed)
                {
                    Report(world, catalog, office, type, id, now, attacker);
                }
            }
        }
        if (destroyed)
        {
            PlanetaryOrbitStore.RetireOffice(world, office, now);
        }
        else if (reinforce)
        {
            world.AfterCommit(() => world.TargetLocks?.RemoveShip(id));
        }
        return new(new(id, defense, hit.Remaining), hit.Applied, destroyed, null);
    }

    private static bool PlayerOwned(SavedPlanetaryOffice office) =>
        office.CorporationId is not (0 or PlanetaryOrbitStore.InterbusCorporation);

    private static HullDamage Read(SavedPlanetaryOffice office, HullDefense defense, long now) =>
        PlanetaryOfficeCombatRules.Health(
            defense,
            office.CombatJson.Length == 0 ? null : JsonSerializer.Deserialize<PlanetaryOfficeDamage>(office.CombatJson),
            office.ReinforcedUntil,
            now
        );

    private static long ReinforcementEnd(CatalogDbContext catalog, SavedPlanetaryOffice office, long id, long now)
    {
        var attributes = catalog.FittingAttributes(PlanetaryRules.CustomsOfficeType);
        long minimum = TimeSpan.FromSeconds(attributes[ReinforcementDuration]).Ticks;
        long variance = TimeSpan.FromSeconds(attributes[ReinforcementVariance]).Ticks;
        return PlanetaryOfficeCombatRules.ReinforcementEnd(id, now, office.ReinforceHour, minimum, variance);
    }

    private static void Notice(
        WorldAction world,
        CatalogDbContext catalog,
        SavedPlanetaryOffice office,
        int type,
        HullDamage before,
        HullDamage after,
        HullDefense defense,
        long now,
        CombatParty attacker,
        bool reinforced
    )
    {
        double threshold = defense.Shield * PlanetaryOfficeCombatRules.AttackNoticeShieldFraction;
        bool attacked = before.Shield >= threshold && after.Shield < threshold;
        if (!attacked && !reinforced)
        {
            return;
        }
        int planetType = PlanetaryCatalogReader.Planet(catalog, office.PlanetId).TypeId;
        long aggressor = attacker.CharacterId ?? attacker.EntityId;
        var recipients = world.MembershipChangeAudience(office.CorporationId, office.CorporationId).Recipients;
        if (attacked)
        {
            Add(InboxNotificationType.OrbitalAttacked, null);
        }
        if (reinforced)
        {
            Add(InboxNotificationType.OrbitalReinforced, office.ReinforcedUntil);
        }
        PilotInboxStore.PublishResident(world);

        void Add(InboxNotificationType notice, long? deadline)
        {
            string message = JsonSerializer.Serialize(
                new OrbitalCombatNotificationContent(
                    office.PlanetId,
                    planetType,
                    type,
                    office.SystemId,
                    aggressor,
                    attacker.CorporationId,
                    attacker.AllianceId,
                    after.Fractions(defense).Shield,
                    deadline
                )
            );
            foreach (long recipient in recipients)
            {
                world.Add(
                    new SavedInboxNotification
                    {
                        Type = notice,
                        SenderId = aggressor,
                        ReceiverId = recipient,
                        Created = now,
                        Message = message,
                    }
                );
            }
        }
    }

    private static void Report(
        WorldAction world,
        CatalogDbContext catalog,
        SavedPlanetaryOffice office,
        int type,
        long id,
        long now,
        CombatParty attacker
    )
    {
        var attackers = PilotInteractionHistoryStore.DamageContributions(world, id).ToArray();
        var final = attackers.FirstOrDefault(row => row.EntityId == attacker.EntityId) ?? attacker;
        int organization = CorporationWarStore.Organization(world, office.CorporationId);
        CombatParty victim = new(
            id,
            null,
            office.CorporationId,
            null,
            type,
            null,
            null,
            attackers.Sum(row => row.Damage),
            organization == office.CorporationId ? null : organization
        );
        ShipCombatReport report = new(
            0,
            0,
            now,
            office.SystemId,
            victim,
            final,
            attackers.Where(row => row.EntityId != final.EntityId).ToArray(),
            []
        );
        var war = CorporationWarStore.WarForLoss(world, catalog, report);
        long reportId = 0;
        foreach (long participant in attackers.Select(row => row.CharacterId).Append(final.CharacterId).OfType<long>().Distinct())
        {
            var saved = PilotInteractionHistoryStore.Save(
                world,
                $"planetary-office:{id}:{now}:{participant}",
                report with
                {
                    PilotId = participant,
                }
            );
            reportId = reportId == 0 ? saved.Id : reportId;
        }
        if (war is not null)
        {
            if (reportId == 0)
            {
                reportId = world.Next("WorldCombatReport");
            }
            CorporationWarReportStore.Save(world, catalog, report with { Id = reportId }, war);
        }
    }
}
