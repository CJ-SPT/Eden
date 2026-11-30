using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Propulsion;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Propulsion;

public sealed partial class SpatialModuleOperationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CloakActivationUsesCurrentVacantHullPosition(bool approaching)
    {
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        long module = f.Fit(Prototype);
        Space(f);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var other = PositionGuestNearCloakBoundary(f, pilot, approaching);
        var hull = Assert.IsType<VacantShipContact>(EjectAndMoveCapsule(f, boarding, pilot, other, approaching).Vacated);
        Assert.Equal(!approaching, Near(pilot, hull));

        f.Clock.Milliseconds += 1000;
        var drift = Assert.IsType<VacantShipContact>(boarding.Find(pilot.SystemId, pilot.Position!, hull.Id));
        Assert.Equal(approaching, Near(pilot, drift));

        var modules = Store(f);
        SpatialActivation Activate() =>
            modules.Activate(pilot.PilotId, module, DogmaEffect.PrototypeCloaking, new(1, 0, 0), SpacePosition.Zero, f.Clock.Now);

        if (approaching)
        {
            Assert.Contains("2 km", Assert.Throws<InvalidDataException>(() => Activate()).Message);
            Assert.Equal(0, modules.Status(pilot.ShipId).CloakModuleId);
        }
        else
        {
            Assert.Equal(module, Activate().Module.ItemId);
            Assert.Equal(module, modules.Status(pilot.ShipId).CloakModuleId);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DriftingVacantHullForcesNativeDecloakBetweenPeerRefreshes(bool ejectsAfterActivation)
    {
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        long module = f.Fit(Prototype);
        Space(f);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        using var scope = f.Db.Services.CreateScope();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var other = PositionGuestNearCloakBoundary(f, pilot, approaching: true);
        using var guest = ejectsAfterActivation ? ObserveCloakFixture(f, 1000002, other, boarding) : null;
        if (guest is null)
        {
            var vacancy = EjectAndMoveCapsule(f, boarding, pilot, other, approaching: true);
            Assert.False(Near(pilot, Assert.IsType<VacantShipContact>(vacancy.Vacated)));
        }
        using var source = ObserveCloakFixture(f, 1000001, pilot, boarding);
        Assert.NotNull(source.Flight.FindTarget(other.ShipId));
        Assert.Equal(!ejectsAfterActivation, Assert.Single(source.Flight.VisiblePeers, peer => peer.Pilot.ShipId == other.ShipId).Vacant);
        var shared = f.Db.Services.GetRequiredService<SharedSpace>();

        var spatial = scope.ServiceProvider.GetRequiredService<SpatialModuleHandler>();
        Assert.IsType<PilotCallResult.Success>(spatial.Call(source, "Activate", [module, "cloakingPrototype", null, 0L]));
        spatial.Advance(source);
        Assert.True(source.Flight.Cloaked);
        source.Flight.Updates.Clear();

        if (guest is not null)
        {
            var result = EjectAndMoveCapsule(f, boarding, pilot, guest.Pilot, approaching: true);
            Assert.False(Near(pilot, Assert.IsType<VacantShipContact>(result.Vacated)));
            guest.ApplySpaceBoarding(result, []);
            Assert.Equal(result.Pilot.ShipId, guest.Pilot.ShipId);
            Assert.Null(shared.FindArea(pilot.SystemId, other.ShipId));
            Assert.False(Assert.Single(source.Flight.VisiblePeers, peer => peer.Pilot.ShipId == other.ShipId).Vacant);
        }
        f.Clock.Milliseconds += 1000;
        Assert.True(Near(pilot, Assert.IsType<VacantShipContact>(boarding.Find(pilot.SystemId, pilot.Position!, other.ShipId))));
        if (ejectsAfterActivation)
        {
            bool HasNearby() =>
                boarding.HasNearby(pilot.SystemId, pilot.Position!, pilot.Flight.ShipRadius, SpatialModuleRules.DecloakDistance);
            Assert.True(HasNearby());
            using var measured = SessionPerformance.Begin("vacant.cloak.warm", _ => { }, force: true);
            for (int i = 0; i < 5; i++)
            {
                Assert.True(HasNearby());
            }
            Assert.Equal(0, measured!.Commands);
            Assert.Equal(0, measured.Connections);
            Assert.Equal(0, measured.FittingCalculations);
        }
        spatial.Advance(source);

        Assert.False(source.Flight.Cloaked);
        Assert.Null(spatial.ActiveEffect(source.Pilot, module));
        Assert.Equal(0, Store(f).Status(pilot.ShipId).CloakModuleId);
        Assert.Single(source.Flight.Updates, update => update.Command is DestinyCommand.UncloakBall);
    }

    private static DockedPilot PositionGuestNearCloakBoundary(Fixture f, DockedPilot pilot, bool approaching)
    {
        var other = f.Db.Store.FindPilot(1000002)!;
        double boundary = pilot.Flight.ShipRadius + other.Flight.ShipRadius + SpatialModuleRules.DecloakDistance;
        var position = pilot.Position! + new SpacePosition(boundary + (approaching ? 25 : -25), 0, 0);
        f.Db.Store.SetPosition(other.ShipId, position, pilot.SystemId);
        return f.Db.Store.FindPilot(1000002)!;
    }

    private static SpaceBoardingResult EjectAndMoveCapsule(
        Fixture f,
        IPilotSpaceBoarding boarding,
        DockedPilot pilot,
        DockedPilot other,
        bool approaching
    )
    {
        var result = boarding.Eject(other.PilotId, other.ShipId, new(pilot.SystemId, other.Position!, new(approaching ? -240 : 240, 0, 0)));
        var capsulePosition = pilot.Position! + new SpacePosition(30000, 0, 0);
        f.Db.Store.SetPosition(result.Pilot.ShipId, capsulePosition, pilot.SystemId);
        return result with { Pilot = result.Pilot with { Position = capsulePosition } };
    }

    private static PilotCallContext ObserveCloakFixture(Fixture f, long account, DockedPilot pilot, IPilotSpaceBoarding boarding)
    {
        var shared = f.Db.Services.GetRequiredService<SharedSpace>();
        var health = f.Db.Services.GetRequiredService<IPilotHealth>();
        PilotCallContext result = new(
            account,
            pilot.Account,
            [pilot],
            p => new(f.Db.Store, p, f.Clock, shared, f.Db.Objects, health: health, spaceBoarding: boarding),
            account,
            SignedSettings.Empty
        );
        result.Select(pilot);
        result.Flight.Snapshot();
        return result;
    }

    private static bool Near(DockedPilot pilot, VacantShipContact hull) =>
        SpatialModuleRules.Proximity(pilot.Position!, pilot.Flight.ShipRadius, hull.Position, hull.Flight.ShipRadius);
}
