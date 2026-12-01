using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Inventory;
using Eden.World.Runtime.Economy;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class TrainingCertificateEscrowTests
{
    [Fact]
    public void AnEscrowedCertificateCanOnlyBeActivatedAfterTheContractReleasesIt()
    {
        const long account = 1000001;
        const long pilot = ContractAssetTestData.Pilot;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        long certificate;
        using (var setup = new WorldActionScope(new(fixture.Path)))
        {
            setup.World.Add(new PilotWallet { PilotId = pilot, Cents = 100_000_000 });
            certificate = setup.World.NextItemId();
            setup.World.Add(
                new OwnedItem
                {
                    Id = certificate,
                    OwnerId = pilot,
                    TypeId = AccountEntitlementRules.TrainingCertificateType,
                    LocationId = ContractAssetTestData.Station,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 2,
                }
            );
            setup.Commit();
        }

        var contracts = fixture.Services.GetRequiredService<IPilotContracts>();
        var entitlements = fixture.Services.GetRequiredService<IAccountEntitlements>();
        long contract = contracts.Create(pilot, ContractTests.Draft(certificate) with { Items = [new(certificate, 2)] });

        Assert.Throws<AccountEntitlementRejected>(() => entitlements.ActivateTraining(account, pilot, certificate, null));
        Assert.Empty(entitlements.Read(account).ActiveTrainingSlots);
        Assert.Equal(2, Assert.Single(contracts.Details(pilot, contract).Items).Quantity);

        contracts.Delete(pilot, contract);
        var change = entitlements.ActivateTraining(account, pilot, certificate, null);
        Assert.Equal(1, change.Item.Quantity);
        Assert.Equal(clock.UtcNow.AddDays(30).ToFileTime(), Assert.Single(entitlements.Read(account).ActiveTrainingSlots).Value);
    }
}
