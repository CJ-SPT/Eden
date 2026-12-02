using Eden.Data.World.Characters;
using Eden.Data.World.Skills;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Planetary;
using Eden.Protocol.Tests.Persistence;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Planetary;

public sealed class PlanetaryResourceTests
{
    [Fact]
    public async Task LegacyProgramsSeedPressureOnceWithoutChangingTheirInstalledForecast()
    {
        const int planetId = PlanetaryIndustryTests.PlanetId;
        const int resource = PlanetaryResources.AqueousLiquids;
        using var fixture = PlanetaryIndustryTests.Prepare();
        var database = new WorldDatabase(fixture.Db.Path);
        var industry = PlanetaryIndustryTests.Industry(fixture);
        PlanetaryProgram program;
        float[] expected;
        using (LiveWorld live = new(database, fixture.Clock, combatObjects: false, simulationObjects: false))
        {
            var colony = PlanetaryIndustryTests.Deploy(fixture);
            program = Assert.Single(colony.Pins, pin => pin.Program is not null).Program!;
            fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(program.InstalledAt + program.CycleTicks);
            expected = industry.ResourceField(fixture.PilotId, planetId, resource, 30).Coefficients.ToArray();
            await live.FlushAsync();
        }
        using (WorldDbContext world = new(database.Path))
        {
            world.Database.ExecuteSqlRaw("DROP TABLE WorldPlanetaryResources");
        }

        WorldInitialization.Initialize(database, fixture.Clock);
        WorldInitialization.Initialize(database, fixture.Clock);
        using LiveWorld reopened = new(database, fixture.Clock, combatObjects: false, simulationObjects: false);
        Assert.Equal(expected, industry.ResourceField(fixture.PilotId, planetId, resource, 30).Coefficients);
        var restored = industry.Read(fixture.PilotId, planetId).Colony!;
        Assert.Equal(program, Assert.Single(restored.Pins, pin => pin.Program is not null).Program);
    }

    [Fact]
    public void GeographyUsesSeededHotspotsSecurityAndTemporaryNuggetsAtEveryResolution()
    {
        const int resource = PlanetaryResources.AqueousLiquids;
        var high = new PlanetaryPlanet(45000001, 30000144, PlanetaryResources.Barren, 1, 6000000, SpacePosition.Zero, true, 0.9);
        var low = high with { Security = -0.2 };
        var highField = PlanetaryResources.Coefficients(high, resource, 30);
        var lowField = PlanetaryResources.Coefficients(low, resource, 30);
        Assert.Equal(highField, PlanetaryResources.Coefficients(high, resource, 30));
        Assert.Equal(highField.Take(64), PlanetaryResources.Coefficients(high, resource, 8));
        Assert.True(lowField[0] > highField[0]);
        Assert.Contains(highField.Skip(16), coefficient => coefficient != 0);
        Assert.False(highField.SequenceEqual(PlanetaryResources.Coefficients(high with { Id = high.Id + 1 }, resource, 30)));

        var latitude = Enumerable.Range(1, 23).Select(index => Math.PI * index / 24);
        var longitude = Enumerable.Range(0, 48).Select(index => Math.Tau * index / 48);
        var samples = latitude.SelectMany(phi => longitude.Select(theta => PlanetaryResources.Density(highField, phi, theta))).ToArray();
        Assert.True(samples.Max() - samples.Min() > 0.20);

        long midnight = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
        float[] today = PlanetaryResources.Coefficients(high, resource, 30, midnight + 12 * TimeSpan.TicksPerHour);
        float[] tomorrow = PlanetaryResources.Coefficients(high, resource, 30, midnight + 36 * TimeSpan.TicksPerHour);
        Assert.Equal(highField, PlanetaryResources.Coefficients(high, resource, 30, midnight));
        Assert.True(today[0] > highField[0]);
        Assert.Equal(today[0], tomorrow[0]);
        Assert.False(today.SequenceEqual(tomorrow));
    }

    [Fact]
    public async Task CompletedCyclesDepleteOnlyTheirResourceAndSurviveAbandonmentAndCheckpoint()
    {
        const int resource = PlanetaryResources.AqueousLiquids;
        const int otherResource = PlanetaryResources.BaseMetals;
        const int planetId = PlanetaryIndustryTests.PlanetId;
        using var fixture = PlanetaryIndustryTests.Prepare();
        var database = new WorldDatabase(fixture.Db.Path);
        long observer = Assert.Single(CalendarTestData.AddPilots(fixture.Db, 1));
        using (WorldDbContext world = new(database.Path))
        {
            long account = world.Pilots.Single(pilot => pilot.Id == observer).AccountId;
            world.Set<Account>().Find(account)!.CloneGrade = AccountCloneGrade.Omega;
            int[] surveySkills =
            [
                PlanetaryRules.RemoteSensingSkill,
                PlanetaryRules.PlanetologySkill,
                PlanetaryRules.AdvancedPlanetologySkill,
            ];
            foreach (
                var skill in world.Set<PilotSkill>().Where(skill => skill.PilotId == fixture.PilotId && surveySkills.Contains(skill.TypeId))
            )
            {
                world.Add(
                    new PilotSkill
                    {
                        PilotId = observer,
                        TypeId = skill.TypeId,
                        Points = skill.Points,
                    }
                );
            }
            world.SaveChanges();
        }

        var industry = PlanetaryIndustryTests.Industry(fixture);
        float[] Scan(int typeId) => industry.ResourceField(observer, planetId, typeId, 30).Coefficients.ToArray();
        float[] savedField;
        PlanetaryPlanet planet;
        PlanetaryHead head;
        long stoppedAt;
        using (LiveWorld live = new(database, fixture.Clock, combatObjects: false, simulationObjects: false))
        {
            var initial = Scan(resource);
            var colony = PlanetaryIndustryTests.Deploy(fixture);
            planet = industry.Read(fixture.PilotId, planetId).Planet;
            var pin = Assert.Single(colony.Pins, pin => pin.TypeId == PlanetaryIndustryTests.Extractor);
            var program = Assert.IsType<PlanetaryProgram>(pin.Program);
            head = Assert.Single(pin.Heads!);
            Assert.Equal(initial, Scan(resource));

            fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(program.InstalledAt + program.CycleTicks - 1);
            Assert.Equal(PlanetaryResources.Coefficients(planet, resource, 30, fixture.Clock.Now), Scan(resource));
            fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(program.InstalledAt + program.CycleTicks);
            stoppedAt = fixture.Clock.Now;
            float[] baseline = PlanetaryResources.Coefficients(planet, resource, 30, stoppedAt);
            savedField = Scan(resource);
            double lossHere =
                PlanetaryResources.Density(baseline, head.Latitude, head.Longitude)
                - PlanetaryResources.Density(savedField, head.Latitude, head.Longitude);
            Assert.True(lossHere > 0.02);
            double lossAcrossPlanet =
                PlanetaryResources.Density(baseline, Math.PI - head.Latitude, head.Longitude + Math.PI)
                - PlanetaryResources.Density(savedField, Math.PI - head.Latitude, head.Longitude + Math.PI);
            Assert.InRange(lossAcrossPlanet, -0.001, 0.001);
            Assert.Equal(PlanetaryResources.Coefficients(planet, otherResource, 30, stoppedAt), Scan(otherResource));
            Assert.True(
                industry.ResourceAbundance(planetId).MeanDensities[resource]
                    < PlanetaryResources.MeanDensity(planet, resource, stoppedAt, [])
            );
            Assert.Equal(
                program,
                industry.Read(fixture.PilotId, planetId).Colony!.Pins.Single(candidate => candidate.Id == pin.Id).Program
            );
            Assert.True(
                industry.Quote(observer, planetId, new(1, 1), resource, [head], program.HeadRadius).BaseQuantity < program.BaseQuantity
            );

            industry.Abandon(fixture.PilotId, planetId);
            Assert.Equal(savedField, Scan(resource));
            await live.FlushAsync();
        }

        using LiveWorld reopened = new(database, fixture.Clock, combatObjects: false, simulationObjects: false);
        Assert.Null(industry.Read(fixture.PilotId, planetId).Colony);
        Assert.Equal(savedField, Scan(resource));
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(stoppedAt + 2 * TimeSpan.TicksPerDay);
        float[] recovering = Scan(resource);
        float[] recoveredBaseline = PlanetaryResources.Coefficients(planet, resource, 30, fixture.Clock.Now);
        double remainingLoss =
            PlanetaryResources.Density(recoveredBaseline, head.Latitude, head.Longitude)
            - PlanetaryResources.Density(recovering, head.Latitude, head.Longitude);
        Assert.InRange(remainingLoss, 0.01, 0.02);
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(stoppedAt + PlanetaryResources.RecoveryWindow);
        Assert.Equal(PlanetaryResources.Coefficients(planet, resource, 30, fixture.Clock.Now), Scan(resource));
    }
}
