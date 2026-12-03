using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Docking;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;

namespace Eden.World.Runtime.Economy;

internal static class EconomyOwnership
{
    internal static long Pilot<T>(T row)
        where T : class =>
        row switch
        {
            Pilot pilot => pilot.Id,
            OwnedItem item => item.OwnerId,
            Ship ship => ship.OwnerId,
            PilotWallet wallet => wallet.PilotId,
            SavedPersonalOrder order => order.PilotId,
            MarketExecution trade => trade.PilotId,
            SavedMarketPayment payment => payment.PilotId,
            SavedLoyaltyBalance balance => balance.PilotId,
            SavedAnalysisKreditWallet wallet => wallet.PilotId,
            SavedShipEmblemLicense license => license.PilotId,
            SavedMarketChange change => change.PilotId,
            SavedTaskCounter counter => counter.PilotId,
            SavedCharacterSetting setting => setting.PilotId,
            SavedPilotActivity activity => activity.PilotId,
            SavedStarterShipcasterUse departure => departure.PilotId,
            SavedPersonalSkillPlans plans => plans.PilotId,
            SavedExpertSystem system => system.PilotId,
            SavedShipSkinLicense license => license.PilotId,
            SavedCorporationChange change => change.PilotId,
            SavedCorporationMemberAccess access => access.PilotId,
            SavedJetcan can => can.OwnerId,
            SavedJettisonCooldown cooldown => cooldown.PilotId,
            SavedCompletedTask task => task.PilotId,
            _ => 0,
        };
}
