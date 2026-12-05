using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Flight;
using Eden.Server;
using Eden.Server.Administration;
using Eden.World.Capsuleers;
using Eden.World.Configuration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed class GateCampTests
{
    [Fact]
    public void CampShiftsSupportSeparateClosedIntervalsAndConsecutiveShifts()
    {
        const long second = TimeSpan.TicksPerSecond;
        Assert.Equal(180 * second, GateCampRules.End(179 * second, 180, 30));
        Assert.Equal(0, GateCampRules.End(180 * second, 180, 30));
        Assert.Equal(390 * second, GateCampRules.End(210 * second, 180, 30));
        Assert.Equal(360 * second, GateCampRules.End(180 * second, 180, 0));
        Assert.Equal(0, GateCampRules.End(210 * second, 180));
    }

    [Fact]
    public void ReopenReservesTheSavedCampBeforeOfferingAChangedShift()
    {
        const int system = 30000141;
        const long oldUntil = 240 * TimeSpan.TicksPerSecond;
        using CapsuleerHaulerTests.Fixture fixture = new(isolateRoute: true);
        var founder = fixture.Founder();
        int gate = fixture.Database.Catalog.GatesInSystem(system).First().Id;
        using (WorldDbContext saved = new(fixture.Database.Path))
        {
            // This isolated one-gate system admits its saved traveler under the odd world seed.
            saved.Database.ExecuteSqlRaw("INSERT OR REPLACE INTO WorldCapsuleerProvisioning(Id,WorldSeed) VALUES(1,1)");
            var initial =
                HaulerCheckpoint.Read(founder.Progress)
                ?? new(HaulerActivity.Flying, 0, 0, founder.FounderShipId, founder.SourceStationId, gate, new NavigationState().Capture());
            var work = initial with
            {
                Ratting = new(founder.SourceStationId, [gate], 0, oldUntil)
                {
                    Patrol = new(PatrolKind.GateCamp, system) { Camp = new(gate, oldUntil, CampRole.Scout) },
                },
                DueTicks = oldUntil,
            };
            new HaulerCheckpoint(founder.PilotId, work).Apply(saved);
        }
        var configuration = new WorldConfigurationStore(fixture.Database, fixture.Clock);
        var state = configuration.Read();
        var draft = state.Active.Draft;
        configuration.Save(
            state.Generation,
            draft with
            {
                Settings = draft.Settings with
                {
                    Capsuleers = draft.Settings.Capsuleers with
                    {
                        CampSeconds = 120,
                        Patrol = new() { CampClosedSeconds = 0 },
                    },
                },
            },
            "change camp schedule"
        );
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);
        Assert.Equal(oldUntil, HaulerCheckpoint.Read(fixture.Founder().Progress)?.Ratting?.Patrol?.Camp?.Until);
        using var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        host.GetRequiredService<CapsuleerScheduler>()
            .Synchronize(() => host.GetRequiredService<CapsuleerActivitySource>().StartUnattended());
        Assert.Equal(
            oldUntil,
            host.GetRequiredService<LiveWorld>().HaulerCheckpoints.GetValueOrDefault(founder.PilotId)?.Work.Ratting?.Patrol?.Camp?.Until
        );
        var camps = host.GetRequiredService<CapsuleerDefense>().Camps;
        Assert.Null(camps.At(system, gate, GateCampRules.End(0, 120, 0), 0));
        Assert.True(camps.At(system, gate, oldUntil, 0)!.Member(founder.PilotId));
    }

    [Fact]
    public void ThreePilotsCoordinateOnOneGateAndDisperseAtTheShiftBoundary()
    {
        CapsuleerGateCamps camps = new();
        long end = GateCampRules.End(0, 180);
        var watch = camps.At(300, 500, end, 0)!;
        Assert.Equal(CampRole.Tackle, watch.Join(10, true));
        Assert.Equal(CampRole.Scout, watch.Join(20, false));
        Assert.Equal(CampRole.Damage, watch.Join(30, false));
        Assert.Equal(CampRole.Scout, watch.Join(20, false));
        Assert.Null(watch.Join(40, true));
        Assert.Null(camps.At(300, 501, end, 0));
        watch.Report(100, TimeSpan.TicksPerSecond);
        Assert.Equal(100, camps.At(300, 500, end, 0)!.Reported(TimeSpan.TicksPerSecond));
        Assert.Equal(0, watch.Reported(TimeSpan.FromSeconds(14).Ticks));
        Assert.False(camps.At(301, 500, end, 0)!.Member(10));
        watch.Dispersing = true;
        watch.Leave(30);
        Assert.Null(watch.Join(40, false));
        Assert.Null(camps.At(300, 500, end, end));
        Assert.Equal(0, GateCampRules.End(end, 180));
        var next = camps.At(300, 501, GateCampRules.End(end * 2, 180), end * 2)!;
        Assert.False(next.Member(20));
        Assert.False(next.Dispersing);
        Assert.Equal(CampRole.Tackle, next.Join(40, true));
        Assert.True(GateCampRules.StandOff(CampRole.Scout) > GateCampRules.StandOff(CampRole.Tackle));
    }

    [Fact]
    public void CampSettingsRoundTripWithLowsecAndBubbleEligibility()
    {
        SettingsForm form = SettingsForm.From(new());
        form.LowsecGateCamps = true;
        form.CampBubbles = false;
        form.CampSeconds = 120;
        form.CampPercent = 70;
        form.InterdictorPercent = 3;
        var policy = form.Build().Capsuleers;
        var repeat = SettingsForm.From(new() { Capsuleers = policy });
        Assert.True(repeat.LowsecGateCamps);
        Assert.False(repeat.CampBubbles);
        Assert.Equal(120, repeat.CampSeconds);
        Assert.Equal(70, repeat.CampPercent);
        Assert.Equal(3, repeat.InterdictorPercent);
        var camp = new PatrolProgress(PatrolKind.GateCamp, 300);
        Assert.True(PatrolRules.Allowed(camp, -.2, policy));
        Assert.True(PatrolRules.Allowed(camp, .2, policy));
        Assert.False(PatrolRules.Allowed(camp, .8, policy));
        Assert.False(PatrolRules.Allowed(camp, .2, policy with { LowsecGateCamps = false }));
        Assert.False(PatrolRules.Allowed(camp, 0, policy with { GateCamps = false }));
        Assert.Throws<InvalidDataException>(() => CapsuleerPopulationRules.Validate(policy with { CampSeconds = 0 }));
    }
}
