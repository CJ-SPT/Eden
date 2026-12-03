using Eden.Data.World.Skills;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Skills;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CooperativeFleetTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeRelativeFleetWarpRequiresSkillsAndPreservesTheCommittedPositions(bool toMember)
    {
        using TestWorld world = new(liveWorld: true);
        var commander = world.Store.FindPilot(1000001)!;
        var subordinate = world.Store.FindPilot(1000002)!;
        SpacePosition origin = new(50_000_000, 0, 0);
        SpacePosition relative = new(toMember ? 185_000 : 10_000, 2_000, -3_000);
        world.Store.SetPosition(commander.ShipId, origin, commander.SystemId);
        world.Store.SetPosition(subordinate.ShipId, origin + relative, commander.SystemId);
        string catalogPath = new WorldDatabase(world.Path).CatalogPath;
        PassiveCatalogFixture.LoadCapacitorModules(catalogPath);
        using FleetClient leader = new(world, 1000001);
        using FleetClient member = new(world, 1000002);
        leader.Context.Flight.Snapshot();
        member.Context.Flight.Snapshot();
        Join(leader, member);
        var target = world.Objects.First(body => body.Position.DistanceTo(origin) > 1_000_000);
        Dictionary<string, object?> formation = new()
        {
            ["formationType"] = (long)FleetFormation.Relative,
            ["formationSpacing"] = 10_000L,
            ["formationSize"] = 100_000L,
        };
        Dictionary<string, object?> settings = new()
        {
            ["fleet"] = true,
            ["minRange"] = 10_000L,
            ["fleetFormationSettings"] = formation,
        };
        object?[] destination = toMember ? ["char", member.PilotId] : ["item", target.Id];
        PilotCallResult Warp() => leader.CallService("beyonce", "CmdWarpToStuff", destination, settings);
        Assert.IsType<PilotCallResult.Failure>(Warp());
        Assert.False(leader.Context.Flight.PreparingWarp);

        void Train(FleetFormationSkill skill)
        {
            using CatalogDbContext catalog = new(catalogPath);
            double rank = catalog.FittingAttributes((int)skill).GetValueOrDefault(DogmaAttributeId.SkillTimeConstant, 1);
            using var action = world.Services.GetRequiredService<LiveWorld>().Economy.Begin(TransactionParticipants.None);
            action.Add(
                new PilotSkill
                {
                    PilotId = leader.PilotId,
                    TypeId = (int)skill,
                    Points = TrainedSkill.PointsForLevel(rank, 5),
                }
            );
            action.Commit();
        }
        Train(FleetFormationSkill.Formations);
        Assert.IsType<PilotCallResult.Failure>(Warp());
        Assert.False(leader.Context.Flight.PreparingWarp);
        Train(FleetFormationSkill.Coordination);
        formation["formationSpacing"] = 6_000L;
        Assert.IsType<PilotCallResult.Failure>(Warp());
        Assert.False(leader.Context.Flight.PreparingWarp);
        formation["formationSpacing"] = 10_000L;
        Assert.IsType<PilotCallResult.Success>(Warp());
        member.Advance();
        var space = world.Services.GetRequiredService<SharedSpace>();
        var head = Assert.Single(space.Peers(member.Context.Pilot), peer => peer.Pilot.PilotId == leader.PilotId);
        var tail = Assert.Single(space.Peers(leader.Context.Pilot), peer => peer.Pilot.PilotId == member.PilotId);
        var headLanding = Assert.IsType<SpacePosition>(head.AlignTo);
        var tailLanding = Assert.IsType<SpacePosition>(tail.AlignTo);
        Assert.InRange((tailLanding - headLanding).DistanceTo(relative), 0, 0.01);
    }
}
