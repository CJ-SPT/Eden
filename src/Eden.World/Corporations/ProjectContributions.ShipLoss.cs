using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Market;
using Eden.World.Runtime.Economy;

namespace Eden.World.Corporations;

internal static partial class ProjectContributions
{
    internal static void RecordShipLoss(WorldAction world, CatalogDbContext catalog, ShipCombatReport report)
    {
        var victim = report.Victim;
        var final = report.FinalBlow;
        bool pvp = final.CharacterId.HasValue;
        int shipType = victim.ShipTypeId ?? 0;
        long now = report.Time;
        if (final.CharacterId is long killer && world.Pilots.Find(report.PilotId) is { } pilot)
        {
            RecordPilotTarget(world, catalog, ProjectContributionKind.DestroyPlayerShip, killer, pilot, 1, report.SystemId, now, true);
        }

        var loss = new ProjectContribution(
            pvp ? ProjectContributionKind.LosePlayerShip : ProjectContributionKind.LoseNpcShip,
            report.PilotId,
            1,
            TypeId: shipType,
            SolarSystemId: report.SystemId,
            TargetId: victim.EntityId,
            TargetCharacterId: final.CharacterId ?? 0,
            TargetCorporationId: final.CorporationId,
            TargetAllianceId: final.AllianceId ?? 0,
            TargetFactionId: final.FactionId ?? 0,
            IsPvp: pvp || report.OtherAttackers.Any(attacker => attacker.CharacterId.HasValue)
        );
        Record(world, catalog, loss, now);

        if (!HasCandidates(world, report.PilotId, ProjectContributionKind.ShipInsurance, now))
        {
            return;
        }
        var averagePrices = MarketValuations.ReferencePrices(catalog);
        decimal value = Price(shipType) + report.Items.Sum(LostValue);
        if (value > 0)
        {
            RecordEnriched(world, catalog, loss with { Kind = ProjectContributionKind.ShipInsurance, Quantity = value }, now);
        }

        decimal LostValue(CombatLostItem item) => Price(item.TypeId) * ((long)item.Dropped + item.Destroyed) + item.Contents.Sum(LostValue);

        decimal Price(int type) =>
            averagePrices.TryGetValue(type, out decimal average)
                ? average
                : InsuranceRules.CatalogValue(catalog.Read(CatalogData.Client.Types, (long)type)?.BasePrice)
                    / (decimal)MarketDefinitions.CentsPerIsk;
    }
}
