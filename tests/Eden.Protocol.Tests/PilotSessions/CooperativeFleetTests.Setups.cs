using System.Text;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using Eden.Protocol.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Fleets;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CooperativeFleetTests
{
    private const string SavedFleetSetupYaml = """
        - defaultSquad: [Logistics, 1, Anchors]
          isFreeMove: true
          maxFleetSize: 12
          motd: "Rendezvous \u2605\nBring drones"
          setupName: Evening
          wingsInfo:
            logistics:
              squadNames:
              - ''
              - Anchors
              wingIdx: 0
              wingName: Logistics
            vanguard: {squadNames: [Tackle], wingIdx: 1, wingName: Vanguard}
        """;

    [Fact]
    public void NativeFleetSetupCreatesFleetAndRoundTripsSavedSettingsAndHierarchy()
    {
        using TestWorld world = new(liveWorld: true);
        using FleetClient leader = new(world, 1000001);
        using FleetClient member = new(world, 1000002);
        var yaml = Encoding.UTF8.GetBytes(SavedFleetSetupYaml);
        Assert.Null(leader.ServiceReply("charMgr", "SaveCharacterSetting", ["fleetSetups", yaml]));
        var settings = BlueRead.Fields(leader.ServiceReply("charMgr", "GetCharacterSettings", []));
        Assert.Equal(yaml, Assert.IsType<byte[]>(settings["fleetSetups"]));
        Assert.DoesNotContain("fleetSetups", BlueRead.Fields(member.ServiceReply("charMgr", "GetCharacterSettings", [])).Keys);

        long id = leader.Create();
        Assert.Null(leader.Reply("Init", [(long)leader.Context.Pilot.ShipTypeId, "Evening"], new() { ["adInfoData"] = null }));
        var wireWings = Assert.IsType<Dictionary<long, object?>>(leader.Reply("GetWings", []));
        var wings = wireWings.OrderBy(entry => entry.Key).Select(entry => BlueRead.Fields(Assert.IsType<BlueInstance>(entry.Value).State));
        var logistics = wings.First();
        Assert.Equal("Logistics", BlueRead.Text(logistics["name"]));
        Assert.Equal("Vanguard", BlueRead.Text(wings.Last()["name"]));
        Assert.Equal(wireWings.Keys.Min(), logistics["wingID"]);
        var squads = Assert.IsType<Dictionary<long, object?>>(logistics["squads"]);
        long anchorId = squads.Keys.Max();
        var anchors = BlueRead.Fields(Assert.IsType<BlueInstance>(squads[anchorId]).State);
        Assert.Equal("Anchors", BlueRead.Text(anchors["name"]));
        Assert.Equal(anchorId, anchors["squadID"]);
        var options = BlueRead.Fields(Assert.IsType<BlueInstance>(leader.Reply("GetOptions", [])).State);
        Assert.Equal(true, options["isFreeMove"]);
        Assert.Equal(anchorId, options["autoJoinSquadID"]);
        Assert.Equal(12L, leader.Reply("GetFleetMaxSize", []));
        var notice = Assert.Single(leader.Context.Notifications.OfType<FleetMotdNotification>());
        Assert.Equal(new object?[] { "Rendezvous ★\nBring drones", true }, notice.Arguments);

        leader.ServiceReply("fleetProxy", "AddFleetFinderAdvert", [AdvertData()]);
        Assert.Equal(false, member.ServiceReply("fleetProxy", "ApplyToJoinFleet", [id, true]));
        AcceptInvitation(leader, member, id);
        Assert.Equal(anchorId, member.Context.Pilot.Identity.Fleet!.SquadId);
        Assert.Null(member.ServiceReply("charMgr", "SaveCharacterSetting", ["fleetSetups", new BlueUnicode(SavedFleetSetupYaml)]));
        var unauthorized = Assert.IsType<PilotCallResult.Failure>(member.CallBound(id, "LoadFleetSetup", ["Evening"]));
        Assert.Contains("boss or commander", unauthorized.Message);
        Assert.Null(leader.ServiceReply("charMgr", "DeleteCharacterSetting", ["fleetSetups"]));
        Assert.IsType<PilotCallResult.Failure>(leader.CallBound(id, "LoadFleetSetup", ["Evening"]));
        Assert.Equal(anchorId, member.Context.Pilot.Identity.Fleet.SquadId);
    }

    [Fact]
    public void LoadingFleetSetupPreservesOccupiedGroupsAndMatchesWingsByName()
    {
        using TestWorld world = new(liveWorld: true);
        using FleetClient leader = new(world, 1000001);
        using FleetClient member = new(world, 1000002);
        var fleets = world.Services.GetRequiredService<ICooperativeFleets>();
        long id = Join(leader, member);
        var occupied = Assert.Single(fleets.Read(leader.PilotId, id).Wings);
        long empty = Assert.IsType<long>(leader.Reply("CreateWing", []));
        long wing = Assert.IsType<long>(leader.Reply("CreateWing", []));
        Assert.Null(leader.Reply("ChangeWingName", [wing, "logistics"]));
        long unlisted = Assert.IsType<long>(leader.Reply("CreateSquad", [wing]));
        Assert.Null(leader.Reply("ChangeSquadName", [unlisted, "Reserves"]));
        Assert.Null(leader.ServiceReply("charMgr", "SaveCharacterSetting", ["fleetSetups", new BlueUnicode(SavedFleetSetupYaml)]));
        Assert.Null(leader.Reply("MakeLeader", [member.PilotId]));
        member.Advance();
        Assert.IsType<PilotCallResult.Failure>(member.CallBound(id, "LoadFleetSetup", ["Evening"]));

        Assert.Equal(true, leader.Reply("LoadFleetSetup", ["Evening"]));
        var applied = fleets.Read(leader.PilotId, id);
        Assert.DoesNotContain(applied.Wings, w => w.Id == empty);
        Assert.Contains(applied.Wings, w => w.Id == occupied.Id);
        Assert.Equal(occupied.Squads[0].Id, applied.Members.Single(m => m.Pilot.Id == member.PilotId).Placement.SquadId);
        var logistics = applied.Wings.Single(w => w.Id == wing);
        Assert.Equal("logistics", logistics.Name);
        Assert.Equal(new[] { "Reserves", "", "Anchors" }, logistics.Squads.Select(s => s.Name));
        Assert.Equal(logistics.Squads[2].Id, applied.AutoJoinSquadId);

        member.Advance();
        Assert.Contains(member.Context.Notifications.OfType<FleetJoinNotification>(), n => n.Member.Pilot.Id == member.PilotId);
        Assert.Equal(true, leader.Reply("LoadFleetSetup", ["Evening"]));
        var repeated = fleets.Read(leader.PilotId, id);
        Assert.Equal(applied.Wings, repeated.Wings);
        Assert.Equal(applied.AutoJoinSquadId, repeated.AutoJoinSquadId);
    }

    [Fact]
    public void LoadingFleetSetupReportsGroupsThatExceedHierarchyCapacity()
    {
        using TestWorld world = new(liveWorld: true);
        using FleetClient leader = new(world, 1000001);
        var fleets = world.Services.GetRequiredService<ICooperativeFleets>();
        long id = leader.Create();
        long logistics = Assert.Single(fleets.Read(leader.PilotId, id).Wings).Id;
        Assert.Null(leader.Reply("ChangeWingName", [logistics, "Logistics"]));
        for (int i = 1; i < FleetRules.MaximumWings; i++)
        {
            long wing = Assert.IsType<long>(leader.Reply("CreateWing", []));
            Assert.Null(leader.Reply("ChangeWingName", [wing, $"Wing {i}"]));
        }
        for (int i = 1; i < FleetRules.MaximumSquads; i++)
        {
            long squad = Assert.IsType<long>(leader.Reply("CreateSquad", [logistics]));
            Assert.Null(leader.Reply("ChangeSquadName", [squad, $"Squad {i}"]));
        }
        Assert.Null(leader.ServiceReply("charMgr", "SaveCharacterSetting", ["fleetSetups", new BlueUnicode(SavedFleetSetupYaml)]));

        Assert.Equal(true, leader.Reply("LoadFleetSetup", ["Evening"]));
        var notice = Assert.Single(leader.Context.Notifications.OfType<FleetSetupOmissionsNotification>());
        Assert.Equal(new FleetSetupOmission[] { new("Logistics", "Anchors"), new("Vanguard") }, notice.Omitted);
        var applied = fleets.Read(leader.PilotId, id);
        Assert.Equal(FleetRules.MaximumWings, applied.Wings.Count);
        Assert.Equal(FleetRules.MaximumSquads, applied.Wings[0].Squads.Count);
        Assert.Null(applied.AutoJoinSquadId);
        Assert.True(applied.FreeMove);
    }

    [Fact]
    public void NativeFleetUpInitializesItsFleetFinderAdvert()
    {
        using TestWorld world = new(liveWorld: true);
        using FleetClient leader = new(world, 1000001);
        long id = leader.Create();
        var advert = BlueRead.Fields(
            leader.Reply("Init", [(long)leader.Context.Pilot.ShipTypeId, null], new() { ["adInfoData"] = AdvertData() })
        );
        Assert.Equal(id, advert["fleetID"]);
        Assert.Equal("ZTT Standing", BlueRead.Text(advert["fleetName"]));
        Assert.Equal(id, BlueRead.Fields(leader.ServiceReply("fleetProxy", "GetMyFleetFinderAdvert", []))["fleetID"]);
    }

    [Fact]
    public void SavedFleetSetupRejectsAliasesDeepNestingAndOversizeValues()
    {
        var invalid = new[]
        {
            "- &setup {setupName: Evening, wingsInfo: {}}\n- *setup",
            "- {setupName: Evening, wingsInfo: *wings}",
            "- {setupName: !custom Evening, wingsInfo: {}}",
            "- {setupName: Evening, wingsInfo: " + new string('[', 1000) + "0" + new string(']', 1000) + "}",
            new string(' ', CharacterSettingsRules.MaximumValueLength + 1),
        };
        foreach (string value in invalid)
        {
            Assert.Throws<InvalidDataException>(() =>
                FleetSetupSetting.Read("Evening", new("fleetSetups", new CharacterSettingValue.Text(value)))
            );
        }
    }
}
