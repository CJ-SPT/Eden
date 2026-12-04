using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Protocol.Agents;
using Eden.Protocol.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class MissionProtocolTests
{
    [Theory]
    [InlineData(MissionAction.Decline, 127516L, "missionDeclined", MissionState.Declined)]
    [InlineData(MissionAction.Quit, 127517L, "missionQuit", MissionState.Quit)]
    public void CombatOfferAndAbandonmentUseAuthoredDialogue(
        MissionAction abandonment,
        long outcomeMessage,
        string outcomeFlag,
        MissionState outcomeState
    )
    {
        // Pinned Attack the Angel Hideout has separate briefing, offer, decline and quit messages.
        const int contentId = 1084;
        const long pilotId = MissionFixture.PilotId;
        const long agentId = MissionFixture.AgentId;
        using MissionFixture f = new(
            level: 2,
            division: MissionRules.SecurityDivision,
            live: true,
            configure: catalog => catalog.Database.ExecuteSqlRaw("DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key<>'1084'")
        );
        using (var action = LiveWorld.Find(f.Db.Path)!.Economy.Begin(new(pilots: [pilotId])))
        {
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = pilotId,
                    SourceId = agentId,
                    Value = 8,
                }
            );
            action.Commit();
        }

        string service = $"@agent:{agentId}";
        var offered = Conversation(f.Call(service, "DoAction", [(long)MissionAction.Request]));
        Assert.Equal(new object?[] { 127523L, (long)contentId }, BlueRead.Tuple(offered.Message, 2));
        Assert.Equal(true, offered.Last["missionOffered"]);
        var offer = Assert.Single(f.Missions.Journal(pilotId));
        Assert.Equal(contentId, offer.MissionId);
        Assert.Equal(127515, offer.BriefingId);
        if (abandonment == MissionAction.Quit)
        {
            f.Accept(offer);
        }

        long token = offer.Id * MissionRules.ActionStride + (int)abandonment;
        var result = f.Call(service, "DoAction", [token]);
        if (abandonment == MissionAction.Quit)
        {
            result = Assert.IsType<PilotCallResult.ClientCall>(result).Dialog.Complete(true);
        }
        var terminal = Conversation(result);
        Assert.Equal(new object?[] { outcomeMessage, (long)contentId }, BlueRead.Tuple(terminal.Message, 2));
        Assert.Equal(true, terminal.Last[outcomeFlag]);
        Assert.Equal(outcomeState, f.Missions.Current(pilotId, agentId)!.State);
        Assert.Empty(f.Missions.Journal(pilotId));
    }

    [Fact]
    public void StorylineCourierDialogueDistinguishesAcceptanceReopeningAndCompletion()
    {
        // The pinned Evacuation storyline supplies a distinct line for each conversation phase.
        const int contentId = 15312;
        const long pilotId = MissionFixture.PilotId;
        const long agentId = MissionFixture.StorylineId;
        using MissionFixture f = new(live: true);
        var live = LiveWorld.Find(f.Db.Path)!;
        using (var action = live.Economy.Begin(new(pilots: [pilotId])))
        {
            action.Add(
                new SavedMission
                {
                    PilotId = pilotId,
                    AgentId = agentId,
                    MissionId = contentId,
                    Level = 3,
                    Storyline = true,
                    State = MissionState.Offered,
                    OfferedAt = f.Clock.Now,
                    ExpiresAt = f.Clock.Now + MissionRules.OfferLifetime.Ticks,
                    DestinationStation = MissionFixture.DestinationId,
                    SystemId = 30000144,
                }
            );
            action.Commit();
        }

        string service = $"@agent:{agentId}";
        MissionOffer mission = Assert.Single(f.Missions.Journal(pilotId));
        var offered = Conversation(f.Call(service, "DoAction", [null]));
        Assert.Equal(new object?[] { 145158L, (long)contentId }, BlueRead.Tuple(offered.Message, 2));
        var keywords = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionKeywords", [(long)contentId])));
        Assert.Equal(30000142L, keywords["objectiveLocationSystemID"]);
        Assert.Equal(30000144L, keywords["objectiveDestinationSystemID"]);
        var accepted = Act(MissionAction.Accept);
        Assert.Equal(new object?[] { 144293L, (long)contentId }, BlueRead.Tuple(accepted.Message, 2));
        Assert.Equal(true, accepted.Last["missionAccepted"]);
        var reopened = Conversation(f.Call(service, "DoAction", [null]));
        Assert.Equal(new object?[] { 144294L, (long)contentId }, BlueRead.Tuple(reopened.Message, 2));
        Assert.False(reopened.Last.ContainsKey("missionAccepted"));
        Assert.Equal(false, reopened.Last["missionCompleted"]);
        var briefing = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionBriefingInfo", [])));
        Assert.Equal(144288L, briefing["Mission Briefing ID"]);

        using (var action = live.Economy.Begin(new(pilots: [pilotId])))
        {
            action.Set<OwnedItem>().Single(item => item.TypeId == mission.Cargo!.TypeId).LocationId = MissionFixture.DestinationId;
            action.Commit();
        }
        f.Dock(MissionFixture.DestinationId);
        var completed = Act(MissionAction.Complete);
        Assert.Equal(new object?[] { 144291L, (long)contentId }, BlueRead.Tuple(completed.Message, 2));
        Assert.Equal(true, completed.Last["missionCompleted"]);
        Assert.Equal(MissionState.Completed, f.Missions.Current(pilotId, agentId)!.State);
        Assert.Empty(f.Missions.Journal(pilotId));

        (object? Message, List<object?> Actions, Dictionary<string, object?> Last) Act(MissionAction action) =>
            Conversation(f.Call(service, "DoAction", [mission.Id * MissionRules.ActionStride + (int)action]));
    }

    [Theory]
    [InlineData("IsCheatingWithAgent", false)]
    [InlineData("IsCheatingWithAgent", true)]
    [InlineData("ShouldAlwaysAllowReplay", false)]
    [InlineData("ShouldAlwaysAllowReplay", true)]
    public void OpportunitiesThreeDotMenuReadsDisabledCheatsWithoutChangingMissions(string method, bool accepted)
    {
        using MissionFixture f = new();
        string service = $"@agent:{MissionFixture.AgentId}";
        Assert.False(Assert.IsType<bool>(MissionFixture.Reply(f.Call(service, method, []))));
        Assert.Empty(f.Missions.Journal(MissionFixture.PilotId));
        var mission = f.Request();
        if (accepted)
        {
            mission = f.Accept(mission);
        }
        for (int cycle = 0; cycle < 2; cycle++)
        {
            Assert.False(Assert.IsType<bool>(MissionFixture.Reply(f.Call(service, method, [], new() { ["machoVersion"] = 1L }))));
        }
        foreach (object?[] args in new object?[][] { [null], [MissionFixture.PilotId], [false] })
        {
            Assert.IsType<PilotCallResult.Failure>(f.Call(service, method, args));
        }
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, method, [], new() { ["enabled"] = true }));
        Assert.IsType<PilotCallResult.Failure>(f.Call($"@agent:{MissionFixture.PilotId}", method, []));
        Assert.Equal(mission, f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId));
        Assert.Empty(f.Context.Notifications);
    }

    [Theory]
    [InlineData(MissionRules.SecurityDivision, false)]
    [InlineData(MissionRules.SecurityDivision, true)]
    [InlineData(MissionRules.DistributionDivision, false)]
    [InlineData(MissionRules.DistributionDivision, true)]
    public void OpportunitiesObjectiveReadsAcceptNativeKeywordsAndPreserveMissionState(int division, bool accepted)
    {
        using MissionFixture f = new(division: division);
        string service = $"@agent:{MissionFixture.AgentId}";
        Dictionary<string, object?> keywords = new() { ["ignoreLocateCheck"] = true };
        Assert.Empty(BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", [], keywords))));
        Assert.Empty(f.Missions.Journal(MissionFixture.PilotId));
        var mission = f.Request();
        if (accepted)
        {
            mission = f.Accept(mission);
        }
        var expected = MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", []));
        var opportunities = MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", [], keywords));
        Assert.Equal(BlueMarshal.Encode(expected), BlueMarshal.Encode(opportunities));
        foreach (bool ignoreLocateCheck in new[] { false, true })
        {
            foreach (object? character in new object?[] { null, MissionFixture.PilotId })
            {
                keywords = new()
                {
                    ["ignoreLocateCheck"] = ignoreLocateCheck,
                    ["charID"] = character,
                    ["machoVersion"] = 1L,
                };
                var native = MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", [], keywords));
                Assert.Equal(BlueMarshal.Encode(expected), BlueMarshal.Encode(native));
            }
        }
        Assert.Equal(mission, f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId));
        Assert.Empty(f.Context.Notifications);
    }

    [Fact]
    public void OpportunitiesObjectiveKeywordsRejectForeignPilotsMalformedValuesAndOtherMethods()
    {
        using MissionFixture f = new();
        var mission = f.Accept(f.Request());
        string service = $"@agent:{MissionFixture.AgentId}";
        foreach (
            var keywords in new Dictionary<string, object?>[]
            {
                new() { ["ignoreLocateCheck"] = true, ["charID"] = MissionFixture.PilotId + 1 },
                new() { ["ignoreLocateCheck"] = true, ["charID"] = MissionFixture.PilotId.ToString() },
                new() { ["ignoreLocateCheck"] = true, ["charID"] = true },
                new() { ["ignoreLocateCheck"] = null },
                new() { ["ignoreLocateCheck"] = 1L },
                new() { ["ignoreLocateCheck"] = "true" },
                new() { ["ignoreLocateCheck"] = true, ["reward"] = 1L },
            }
        )
        {
            Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetMissionObjectiveInfo", [], keywords));
        }
        Dictionary<string, object?> valid = new() { ["ignoreLocateCheck"] = true };
        foreach (string method in new[] { "DoAction", "GetMissionBriefingInfo", "GetAgentLocationWrap", "RemoveOfferFromJournal" })
        {
            Assert.IsType<PilotCallResult.Failure>(f.Call(service, method, [], valid));
        }
        Assert.IsType<PilotCallResult.Failure>(f.Call("agentMgr", "GetMyJournalDetails", [], valid));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetMissionObjectiveInfo", [MissionFixture.PilotId], valid));
        Assert.IsType<PilotCallResult.Failure>(f.Call($"@agent:{MissionFixture.PilotId}", "GetMissionObjectiveInfo", [], valid));
        Assert.Equal(mission, f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId));
        Assert.Empty(f.Context.Notifications);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FleetmateOpportunitiesReadOnlyTheOwnersCurrentActiveMission(bool expires)
    {
        const long readerAccount = 1000002;
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var offer = f.Request();
        var owner = f.Context.Pilot;
        var reader = f.Db.Store.FindPilot(readerAccount)!;
        var fleets = f.Services.GetRequiredService<ICooperativeFleets>();
        fleets.Update(Guid.NewGuid(), new(owner.PilotId, owner.CorpId, owner.ShipId, owner.ShipTypeId, owner.SystemId, null));
        fleets.Update(Guid.NewGuid(), new(reader.PilotId, reader.CorpId, reader.ShipId, reader.ShipTypeId, reader.SystemId, null));
        var fleet = fleets.Create(owner.PilotId);
        var placement = fleet.Members[0].Placement with { Role = FleetRole.Member };

        using var scope = f.Services.CreateScope();
        using var context = new PilotCallContext(
            readerAccount,
            reader.Account,
            [reader],
            p => new(f.Db.Store, p, f.Clock, new(), f.Db.Objects, missions: f.Missions),
            43,
            SignedSettings.Empty
        );
        context.Select(reader);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var binding = Assert.IsType<BoundPilotReply>(
            Assert.IsType<PilotCallResult.Success>(Call("agentMgr", "MachoBindObject", [offer.Agent.Id, null])).Reply
        );
        string service = Assert.IsType<string>(context.ResolveReference(binding.Reference.Id));
        Dictionary<string, object?> ownerKeywords = new() { ["charID"] = owner.PilotId, ["ignoreLocateCheck"] = true };

        AssertDenied();
        fleets.Invite(owner.PilotId, fleet.Id, reader.PilotId, placement);
        AssertDenied();
        fleets.Accept(reader.PilotId, fleet.Id);
        AssertActive(offer, objectiveComplete: false);

        var mission = f.Accept(offer);
        AssertActive(mission, objectiveComplete: false);
        var live = f.Services.GetRequiredService<LiveWorld>();
        using (var action = live.Economy.Begin(new(pilots: [owner.PilotId])))
        {
            action.Set<SavedMission>().Find(mission.Id)!.ObjectiveComplete = true;
            action.Commit();
        }
        AssertActive(mission, objectiveComplete: true);

        Assert.IsType<PilotCallResult.Failure>(Call(service, "GetMissionJournalInfo", [owner.PilotId, (long)mission.MissionId + 1]));
        Assert.IsType<PilotCallResult.Failure>(Call(service, "GetMissionJournalInfo", [true, null]));
        // Build 3662168 reads the journal with no positional args when undocking with an active
        // mission (mission objective location button); the empty call must resolve to the current
        // pilot's current mission instead of faulting and aborting the undock.
        var emptyArgsJournal = MissionFixture.Reply(Call(service, "GetMissionJournalInfo", []));
        Assert.IsNotType<PilotCallResult.Failure>(emptyArgsJournal);
        var nullArgsJournal = MissionFixture.Reply(Call(service, "GetMissionJournalInfo", [null, null]));
        Assert.Equal(BlueMarshal.Encode(nullArgsJournal), BlueMarshal.Encode(emptyArgsJournal));
        Assert.IsType<PilotCallResult.Failure>(
            Call(service, "GetMissionObjectiveInfo", [], new() { ["charID"] = true, ["ignoreLocateCheck"] = true })
        );
        long quit = mission.Id * MissionRules.ActionStride + (long)MissionAction.Quit;
        Assert.IsType<PilotCallResult.Failure>(Call(service, "DoAction", [quit], ownerKeywords));
        Assert.IsType<PilotCallResult.Failure>(Call(service, "DoAction", [quit]));
        AssertActive(mission, objectiveComplete: true);

        fleets.Leave(reader.PilotId, fleet.Id);
        AssertDenied();
        fleets.Invite(owner.PilotId, fleet.Id, reader.PilotId, placement);
        fleets.Accept(reader.PilotId, fleet.Id);
        if (expires)
        {
            f.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt - 1);
            AssertActive(mission, objectiveComplete: true);
            f.Clock.UtcNow = DateTimeOffset.FromFileTime(mission.ExpiresAt);
        }
        else
        {
            Assert.Equal(MissionState.Quit, f.Missions.Act(owner.PilotId, offer.Agent.Id, MissionAction.Quit, mission.Id).Offer!.State);
        }
        Assert.Null(MissionFixture.Reply(Call(service, "GetMissionJournalInfo", [owner.PilotId, null])));
        Assert.Empty(BlueRead.Fields(MissionFixture.Reply(Call(service, "GetMissionObjectiveInfo", [], ownerKeywords))));
        if (expires)
        {
            var stored = live.Economy.Inspect(world =>
            {
                var row = world.Set<SavedMission>().Find(mission.Id)!;
                return (row.State, row.ClosedAt);
            });
            Assert.Equal(MissionState.Accepted, stored.State);
            Assert.Null(stored.ClosedAt);
        }
        Assert.Empty(f.Missions.Journal(reader.PilotId));
        Assert.Empty(context.Notifications);

        PilotCallResult Call(string target, string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, target, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        void AssertDenied()
        {
            Assert.IsType<PilotCallResult.Failure>(Call(service, "GetMissionJournalInfo", [owner.PilotId, null]));
            Assert.IsType<PilotCallResult.Failure>(Call(service, "GetMissionObjectiveInfo", [], ownerKeywords));
        }

        void AssertActive(MissionOffer expected, bool objectiveComplete)
        {
            var journal = MissionFixture.Reply(Call(service, "GetMissionJournalInfo", [owner.PilotId, null]));
            var objectives = MissionFixture.Reply(Call(service, "GetMissionObjectiveInfo", [], ownerKeywords));
            Assert.Equal(
                BlueMarshal.Encode(MissionFixture.Reply(f.Call(service, "GetMissionJournalInfo", [null, null]))),
                BlueMarshal.Encode(journal)
            );
            Assert.Equal(
                BlueMarshal.Encode(MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", []))),
                BlueMarshal.Encode(objectives)
            );
            var details = BlueRead.Fields(journal);
            Assert.Equal((long)expected.MissionId, details["contentID"]);
            Assert.Equal((long)expected.State, details["missionState"]);
            Assert.Equal(expected.ExpiresAt, details["expirationTime"]);
            Assert.Equal(BlueMarshal.Encode(objectives), BlueMarshal.Encode(details["objectives"]));
            Assert.Equal(objectiveComplete ? 1L : 0L, BlueRead.Fields(objectives)["completionStatus"]);
        }
    }

    [Theory]
    [InlineData(MissionRules.SecurityDivision)]
    [InlineData(MissionRules.DistributionDivision)]
    public void TrackerRefreshAndReadsUseNativeShapesWithoutChangingMissionState(int division)
    {
        using MissionFixture f = new(division: division);
        List<object?> agents = [MissionFixture.AgentId, MissionFixture.StorylineId];
        Assert.Null(MissionFixture.Reply(f.Call("missionTrackerMgr", "UpdateAllMissions", [agents], new())));
        Assert.Empty(f.Missions.Journal(MissionFixture.PilotId));
        var accepted = f.Accept(f.Request());
        for (int cycle = 0; cycle < 2; cycle++)
        {
            Assert.Null(MissionFixture.Reply(f.Call("missionTrackerMgr", "UpdateAllMissions", [agents])));
            Assert.Null(MissionFixture.Reply(f.Call("missionTrackerMgr", "UpdateAllMissions", [new List<object?>()])));
            var current = Assert.IsType<List<object?>>(
                MissionFixture.Reply(f.Call("missionTrackerMgr", "GetMissionInfoItems", [MissionFixture.AgentId]))
            );
            Assert.Equal(division == MissionRules.SecurityDivision ? "TravelTo" : "TransportItemsMissing", BlueMarshal.Text(current[0]));
            Assert.NotEmpty(
                Assert.IsType<List<object?>>(
                    MissionFixture.Reply(f.Call("missionTrackerMgr", "GetAllMissionObjectives", [MissionFixture.AgentId]))
                )
            );
            Assert.False(
                Assert.IsType<bool>(MissionFixture.Reply(f.Call("missionTrackerMgr", "IsInActiveDungeonID", [MissionFixture.AgentId])))
            );
        }
        foreach (string method in new[] { "GetMissionInfoItems", "GetAllMissionObjectives", "IsInActiveDungeonID" })
        {
            foreach (object?[] args in new object?[][] { [], [null], [MissionFixture.PilotId], ["3012018"], [MissionFixture.AgentId, 1L] })
            {
                Assert.IsType<PilotCallResult.Failure>(f.Call("missionTrackerMgr", method, args));
            }
            Assert.IsType<PilotCallResult.Failure>(
                f.Call("missionTrackerMgr", method, [MissionFixture.AgentId], new() { ["pilotID"] = MissionFixture.PilotId })
            );
        }
        foreach (
            object?[] args in new object?[][]
            {
                [],
                [MissionFixture.AgentId],
                [new List<object?> { MissionFixture.AgentId, MissionFixture.PilotId }],
                [new List<object?> { MissionFixture.AgentId, null }],
            }
        )
        {
            Assert.IsType<PilotCallResult.Failure>(f.Call("missionTrackerMgr", "UpdateAllMissions", args));
        }
        // Build 3662168 sends the agent list as a tuple, which decodes to an object array; it must
        // be accepted (previously it was rejected because only List<object?> was allowed).
        Assert.Null(MissionFixture.Reply(f.Call("missionTrackerMgr", "UpdateAllMissions", [new object?[] { MissionFixture.AgentId }])));
        Assert.IsType<PilotCallResult.Failure>(
            f.Call("missionTrackerMgr", "UpdateAllMissions", [agents], new() { ["pilotID"] = MissionFixture.PilotId })
        );
        Assert.Same(PilotCallResult.Unsupported, f.Call("missionTrackerMgr", "UnknownTrackerMethod", []));
        Assert.Equal(accepted, f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId));
        Assert.All(f.Context.Notifications, notification => Assert.IsType<MissionsUpdated>(notification));
        var objectives = BlueRead.Fields(MissionFixture.Reply(f.Call($"@agent:{MissionFixture.AgentId}", "GetMissionObjectiveInfo", [])));
        Assert.Equal((long)accepted.MissionId, objectives["contentID"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CombatObjectiveOmitsUnavailableNativeOptionalFieldsAndOnlyReportsSettledCompletion(bool completed)
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var offer = f.Request() with { ObjectiveComplete = completed, EnemyFactionId = 0, HasShipRestrictions = false };
        var objectives = BlueRead.Fields(MissionFixture.Reply(new MissionObjectives(offer, f.Clock.Now)));
        var dungeon = BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(objectives["dungeons"])));
        // The native renderer branches on key presence, then uses restrictions as
        // a list index and treats completionStatus=0 as a failed, struck-out site.
        Assert.DoesNotContain("shipRestrictions", dungeon.Keys);
        Assert.DoesNotContain("briefingMessage", dungeon.Keys);
        Assert.DoesNotContain("ownerID", dungeon.Keys);
        if (completed)
        {
            Assert.Equal(1L, dungeon["completionStatus"]);
            Assert.Equal(1L, dungeon["objectiveCompleted"]);
        }
        else
        {
            Assert.DoesNotContain("completionStatus", dungeon.Keys);
            Assert.Null(dungeon["objectiveCompleted"]);
        }
    }

    [Fact]
    public void CourierTransportObjectiveUsesNullForMissingEndpointOwners()
    {
        using MissionFixture f = new(division: MissionRules.DistributionDivision);
        var offer = f.Request();
        Assert.Equal(MissionKind.Courier, offer.Kind);
        var objectives = BlueRead.Fields(MissionFixture.Reply(f.Call($"@agent:{MissionFixture.AgentId}", "GetMissionObjectiveInfo", [])));
        var transport = Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(objectives["objectives"])));
        Assert.Equal("transport", BlueMarshal.Text(transport[0]));
        var values = Assert.IsType<object?[]>(transport[1]);
        Assert.Null(values[0]);
        Assert.Null(values[2]);
    }

    [Fact]
    public void OrdinaryAgentConversationProvidesNativeLocationHeaderAndEveryObjectiveStatusFlag()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var binding = Assert.IsType<BoundPilotReply>(
            Assert
                .IsType<PilotCallResult.Success>(
                    f.Call("agentMgr", "MachoBindObject", [MissionFixture.AgentId, new object?[] { "DoAction", new object?[] { null } }])
                )
                .Reply
        );
        string service = f.Context.ResolveReference(binding.Reference.Id)!;
        var initialLocation = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetAgentLocationWrap", [])));
        Assert.Equal((long)MissionFixture.StationId, initialLocation["locationID"]);
        Assert.Empty(f.Missions.Journal(MissionFixture.PilotId));
        var greeting = Conversation(new PilotCallResult.Success(binding.Reply));
        var request = Assert.IsType<object?[]>(Assert.Single(greeting.Actions));
        var offered = Conversation(f.Call(service, "DoAction", [request[0]]));
        var location = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetAgentLocationWrap", [])));
        Assert.Equal(52678L, location["typeID"]);
        Assert.Equal((long)MissionFixture.StationId, location["locationID"]);
        Assert.Equal(30000142L, location["solarsystemID"]);
        Assert.DoesNotContain("coords", location.Keys);
        foreach (string flag in new[] { "missionCompleted", "missionDeclined", "missionQuit", "missionCantReplay" })
        {
            Assert.Equal(false, offered.Last[flag]);
        }
        Assert.NotEmpty(BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", []))));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetAgentLocationWrap", [MissionFixture.PilotId]));
        Assert.Single(f.Missions.Journal(MissionFixture.PilotId));
        Assert.Equal(MissionState.Offered, f.Missions.Current(MissionFixture.PilotId, MissionFixture.AgentId)!.State);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("offered", "missionOffered")]
    [InlineData("accepted", "missionAccepted")]
    [InlineData("completed", "missionCompleted")]
    [InlineData("offer_declined", "missionDeclined")]
    [InlineData("quit", "missionQuit")]
    public void ConversationStatusFlagsPreserveTheNativeObjectiveVisibilityContract(string action, string? activeFlag)
    {
        var conversation = Conversation(new MissionConversation(null, action, "Greeting"));
        foreach (string flag in new[] { "missionCompleted", "missionDeclined", "missionQuit", "missionCantReplay" })
        {
            Assert.Equal(flag == activeFlag, conversation.Last[flag]);
        }
        if (activeFlag is not null)
        {
            Assert.Equal(true, conversation.Last[activeFlag]);
        }
    }

    [Fact]
    public void StationAgentPanelCanBindAndReadReplayTimersBeforeAnyMissionOfferExists()
    {
        using MissionFixture f = new();
        foreach (long agent in new[] { MissionFixture.AgentId, MissionFixture.StorylineId, Persistence.AgentTestData.OtherAgent })
        {
            var bound = Assert.IsType<BoundPilotReply>(
                Assert
                    .IsType<PilotCallResult.Success>(
                        f.Call(
                            "agentMgr",
                            "MachoBindObject",
                            [agent, new object?[] { "GetReplayTimestamp", new object?[] { MissionFixture.PilotId } }]
                        )
                    )
                    .Reply
            );
            Assert.Null(MissionFixture.Reply(new PilotCallResult.Success(bound.Reply)));
            string service = f.Context.ResolveReference(bound.Reference.Id)!;
            Assert.Null(MissionFixture.Reply(f.Call(service, "GetReplayTimestamp", [MissionFixture.PilotId])));
            Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetReplayTimestamp", [MissionFixture.PilotId + 1]));
        }
        Assert.Empty(f.Missions.Journal(MissionFixture.PilotId));
    }

    [Fact]
    public void BoundAgentRequestAcceptanceJournalAndNativeObjectiveShapesUseCatalogIds()
    {
        using MissionFixture f = new();
        var binding = Assert.IsType<BoundPilotReply>(
            Assert
                .IsType<PilotCallResult.Success>(
                    f.Call("agentMgr", "MachoBindObject", [MissionFixture.AgentId, new object?[] { "DoAction", new object?[] { null } }])
                )
                .Reply
        );
        string service = f.Context.ResolveReference(binding.Reference.Id)!;
        Assert.Equal($"@agent:{MissionFixture.AgentId}", service);
        var requested = Conversation(f.Call(service, "DoAction", [(long)MissionAction.Request]));
        var message = Assert.IsType<object?[]>(requested.Message);
        Assert.Equal(2912L, message[1]);
        var accept = Assert.IsType<object?[]>(requested.Actions[0]);
        Assert.Equal((long)MissionAction.Accept, accept[1]);
        Assert.Equal(35L, accept[0]);
        Assert.Equal(true, requested.Last["missionOffered"]);
        _ = Conversation(f.Call(service, "DoAction", [accept[0]]));
        Assert.Contains(f.Context.Notifications, n => n is AgentMissionChanged { Action: "accepted" });
        var journal = Assert.IsType<object?[]>(MissionFixture.Reply(f.Call("agentMgr", "GetMyJournalDetails", [])));
        var row = Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(journal[0])));
        Assert.Equal(10, row.Length);
        Assert.Equal((long)MissionState.Accepted, row[0]);
        Assert.Equal(MissionFixture.AgentId, row[4]);
        Assert.Equal(2912L, row[9]);
        var objective = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", [])));
        Assert.Equal(2912L, objective["contentID"]);
        Assert.Equal(1000L, objective["loyaltyPoints"]);
        var rewards = Assert.IsType<List<object?>>(objective["normalRewards"]);
        var isk = Assert.IsType<object?[]>(Assert.Single(rewards));
        Assert.Equal(29L, isk[0]);
        Assert.Equal(200000d, isk[1]);
        var transport = Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(objective["objectives"])));
        Assert.Equal("transport", BlueMarshal.Text(transport[0]));
        Assert.Equal(5, Assert.IsType<object?[]>(transport[1]).Length);
        var briefing = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionBriefingInfo", [])));
        Assert.Equal(2912L, briefing["ContentID"]);
        Assert.NotNull(briefing["AcceptTimestamp"]);
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetMissionKeywords", [2913L]));
    }

    [Fact]
    public void CompletionNotifiesWalletLpStandingsAndJournalOnlyAfterCommittedSettlement()
    {
        using MissionFixture f = new();
        var offer = f.Accept(f.Request());
        _ = f.Context;
        using (WorldDbContext world = new(f.Db.Path))
        {
            var cargo = world.Set<OwnedItem>().Single(i => i.TypeId == offer.Cargo!.TypeId);
            cargo.LocationId = MissionFixture.DestinationId;
            world.SaveChanges();
        }
        f.Dock(MissionFixture.DestinationId);
        string service = $"@agent:{MissionFixture.AgentId}";
        long token = offer.Id * MissionRules.ActionStride + (int)MissionAction.Complete;
        var complete = Conversation(f.Call(service, "DoAction", [token]));
        Assert.Equal(true, complete.Last["missionCompleted"]);
        Assert.Equal(2, f.Context.Notifications.OfType<NpcStandingSet>().Count());
        Assert.Contains(f.Context.Notifications, n => n.Name == "OnAccountChange");
        Assert.Contains(f.Context.Notifications, n => n.Name == "OnLPChange");
        Assert.Contains(f.Context.Notifications, n => n is AgentMissionChanged { Action: "completed" });
        int notifications = f.Context.Notifications.Count;
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "DoAction", [token]));
        Assert.Equal(notifications, f.Context.Notifications.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FleetTurnInSplitsResidentRewardsOnceAndPersistsBothShares(bool expireDuringPrompt)
    {
        using MissionFixture f = new(live: true);
        var offer = f.Accept(f.Request());
        var live = f.Services.GetRequiredService<LiveWorld>();
        using (var action = live.Economy.Begin(new(pilots: [MissionFixture.PilotId])))
        {
            var cargo = action
                .Set<OwnedItem>()
                .Single(item => item.OwnerId == MissionFixture.PilotId && item.TypeId == offer.Cargo!.TypeId);
            cargo.LocationId = MissionFixture.DestinationId;
            action.Commit();
        }
        f.Dock(MissionFixture.DestinationId);
        var owner = f.Context.Pilot;
        var member = f.Db.Store.FindPilot(1000002)!;
        Assert.NotEqual(owner.SystemId, member.SystemId);
        var fleets = f.Services.GetRequiredService<ICooperativeFleets>();
        fleets.Update(Guid.NewGuid(), new(owner.PilotId, owner.CorpId, owner.ShipId, owner.ShipTypeId, owner.SystemId, null));
        fleets.Update(Guid.NewGuid(), new(member.PilotId, member.CorpId, member.ShipId, member.ShipTypeId, member.SystemId, null));
        var fleet = fleets.Create(owner.PilotId);
        fleets.Invite(owner.PilotId, fleet.Id, member.PilotId, fleet.Members[0].Placement with { Role = FleetRole.Member });
        fleets.Accept(member.PilotId, fleet.Id);

        string service = $"@agent:{MissionFixture.AgentId}";
        long token = offer.Id * MissionRules.ActionStride + (int)MissionAction.Complete;
        var cancelled = Assert.IsType<PilotCallResult.ClientCall>(f.Call(service, "DoAction", [token]));
        Assert.Equal("SingleChoiceBox", cancelled.Dialog.Method);
        Assert.IsType<PilotCallResult.Success>(cancelled.Dialog.Complete(new object?[] { false, null }));
        Assert.Equal(MissionState.Accepted, f.Missions.Current(owner.PilotId, offer.Agent.Id)!.State);
        var prompt = Assert.IsType<PilotCallResult.ClientCall>(f.Call(service, "DoAction", [token]));
        if (expireDuringPrompt)
        {
            f.Clock.AdvanceWallTime(MissionBonusRules.Window);
        }
        Assert.Empty(f.Context.Notifications.OfType<NpcStandingSet>());
        Assert.Empty(DrainMemberStandings());
        long completedAt = f.Clock.Now;
        object?[] answer = [true, "radioboxOption1Selected"];
        Assert.IsType<PilotCallResult.Success>(prompt.Dialog.Complete(answer));
        double splitStanding = MissionRules.Gain(0, offer.Rewards.CorporationFraction / 2);
        var ownerGain = Assert.Single(f.Context.Notifications.OfType<NpcStandingSet>(), gain => gain.SourceId == offer.Agent.Id);
        Assert.Equal(owner.PilotId, ownerGain.PilotId);
        Assert.Equal(splitStanding, ownerGain.Value, 10);
        var memberGain = Assert.Single(DrainMemberStandings(), gain => gain.SourceId == offer.Agent.Id);
        Assert.Equal(splitStanding, memberGain.Value, 10);
        Assert.IsType<PilotCallResult.Failure>(prompt.Dialog.Complete(answer));
        Assert.Single(f.Context.Notifications.OfType<NpcStandingSet>(), gain => gain.SourceId == offer.Agent.Id);
        Assert.Empty(DrainMemberStandings());
        long bonus = expireDuringPrompt ? 0 : offer.Bonus!.IskCents;
        long total = offer.Rewards.IskCents + bonus;
        Assert.Equal(total / 2, live.WalletBalance(member.PilotId));
        Assert.Equal(total - total / 2, live.WalletBalance(owner.PilotId));
        await live.FlushAsync();
        f.StopResident();
        using WorldDbContext saved = new(f.Db.Path);
        var payments = saved.Set<SavedMarketPayment>().Where(payment => payment.OrderId == offer.Id).ToArray();
        Assert.Equal(expireDuringPrompt ? 2 : 4, payments.Length);
        Assert.Equal(total, payments.Sum(payment => payment.AmountCents));
        Assert.Equal(bonus, payments.Where(payment => payment.Kind == WalletEntryType.AgentMissionTimeBonusReward).Sum(p => p.AmountCents));
        Assert.Equal(
            offer.Rewards.LoyaltyPoints,
            saved
                .Set<SavedLoyaltyBalance>()
                .Where(balance => balance.IssuerCorporationId == offer.Agent.CorporationId)
                .Sum(balance => balance.Points)
        );
        Assert.Equal(
            MissionRules.Gain(0, offer.Rewards.CorporationFraction / 2),
            saved.Set<SavedNpcStanding>().Find(member.PilotId, (long)offer.Agent.CorporationId)!.Value,
            10
        );
        foreach (long pilotId in new[] { owner.PilotId, member.PilotId })
        {
            Assert.Equal(splitStanding, saved.Set<SavedNpcStanding>().Find(pilotId, offer.Agent.Id)!.Value, 10);
            var transaction = Assert.Single(
                saved.Set<SavedStandingTransaction>().Where(row => row.PilotId == pilotId && row.SourceId == offer.Agent.Id)
            );
            Assert.Equal(StandingEvent.AgentMissionCompleted, transaction.Event);
            Assert.Equal(completedAt, transaction.Time);
            Assert.Equal(offer.NameId, transaction.VictimTypeId);
            Assert.Equal(0, transaction.Before);
            Assert.Equal(splitStanding, transaction.After, 10);
        }

        IEnumerable<FleetEvent.StandingChanged> DrainMemberStandings() =>
            fleets.Drain(member.PilotId).Select(delivery => delivery.Event).OfType<FleetEvent.StandingChanged>();
    }

    [Fact]
    public void ForgedBindingActionsCharacterFiltersAndKeywordsAreRejected()
    {
        using MissionFixture f = new();
        Assert.IsType<PilotCallResult.Failure>(f.Call("agentMgr", "MachoBindObject", [MissionFixture.PilotId, null]));
        Assert.IsType<PilotCallResult.Failure>(f.Call("agentMgr", "MachoBindObject", [new object?[] { MissionFixture.AgentId }, null]));
        string service = $"@agent:{MissionFixture.AgentId}";
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "DoAction", [(long)MissionAction.Accept]));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "DoAction", [-1L]));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "DoAction", [2L], new() { ["reward"] = 1_000_000_000L }));
        var offer = f.Request();
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetMissionJournalInfo", [MissionFixture.PilotId + 1, offer.MissionId]));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetMissionObjectiveInfo", [MissionFixture.PilotId + 1]));
        Assert.IsType<PilotCallResult.Failure>(f.Call($"@agent:{MissionFixture.PilotId}", "DoAction", [null]));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "DoAction", [offer.Id * MissionRules.ActionStride + 31]));
    }

    [Fact]
    public async Task LargeWorldMissionSequenceKeepsNativeBookmarkNearSystemCelestialAcrossCheckpoint()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision, live: true);
        var live = LiveWorld.Find(f.Db.Path)!;
        using (var action = live.Economy.Begin())
        {
            action.Next("WorldMission", 95_200);
            action.Commit();
        }

        var offer = f.Request();
        Assert.True(offer.Id > 95_200);
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath);
        var nearest = catalog.CelestialsInSystem(offer.SystemId).Min(body => offer.Position.DistanceTo(new(body.X, body.Y, body.Z)));
        Assert.InRange(nearest, 0, WarpCapacitorRules.AstronomicalUnit / 10);

        var accepted = f.Accept(offer);
        Assert.Equal(offer.Position, accepted.Position);
        var journal = Assert.IsType<object?[]>(MissionFixture.Reply(f.Call("agentMgr", "GetMyJournalDetails", [])));
        var row = Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(journal[0])));
        var bookmark = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(row[6])));
        var fields = BlueRead.Fields(bookmark.State);
        Assert.Equal(accepted.Position.X, fields["x"]);
        Assert.Equal(accepted.Position.Y, fields["y"]);
        Assert.Equal(accepted.Position.Z, fields["z"]);

        await live.FlushAsync();
        f.StopResident();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        Assert.Equal(accepted.Position, missions.EntryPoint(MissionFixture.PilotId, MissionFixture.AgentId));
        var entrance = Assert.Single(missions.Sites(accepted.SystemId), site => site.Position == site.Entrance);
        Assert.Equal(accepted.Position, entrance.Position);
    }

    [Fact]
    public void CombatBookmarkAndObjectiveExposeNativeMissionWarpWithoutGrantingWarpForAnOffer()
    {
        using MissionFixture f = new(division: MissionRules.SecurityDivision);
        var offer = f.Request();
        string service = $"@agent:{MissionFixture.AgentId}";
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "WarpToLocation", ["dungeon", 0L, 0d, false, null, null]));
        f.Accept(offer);
        var journal = Assert.IsType<object?[]>(MissionFixture.Reply(f.Call("agentMgr", "GetMyJournalDetails", [])));
        var row = Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(journal[0])));
        var bookmark = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(row[6])));
        var fields = BlueRead.Fields(bookmark.State);
        Assert.Equal(MissionFixture.AgentId, fields["agentID"]);
        Assert.Equal("dungeon", BlueMarshal.Text(fields["locationType"]));
        var objectives = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", [])));
        var dungeon = BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(objectives["dungeons"])));
        Assert.Equal(188L, dungeon["dungeonID"]);
        Assert.Null(dungeon["objectiveCompleted"]);
        Assert.Equal(30000142L, BlueRead.Fields(dungeon["location"])["solarsystemID"]);
        // Docking rejects the actual warp through the ordinary flight owner.
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "WarpToLocation", ["dungeon", 0L, 0d, false, null, null]));
        Assert.IsType<PilotCallResult.Success>(
            f.Context.Flight.Execute(new Eden.Gameplay.Flight.FlightCommand.Undock(f.Context.Pilot.ShipId))
        );
        f.Context.Flight.Snapshot();
        Assert.IsType<PilotCallResult.Success>(f.Call(service, "WarpToLocation", ["dungeon", 0L, 0d, false, null, null]));
    }

    [Fact]
    public void CourierJournalProvidesPickupAndDropoffBookmarksAndWarpsOnlyToTheLocalStop()
    {
        using MissionFixture f = new(live: true);
        var offer = f.Request();
        var cargo = offer.Cargo!;
        string service = $"@agent:{offer.Agent.Id}";
        Move(cargo.PickupSystemId);
        Assert.IsType<PilotCallResult.Failure>(Warp("objective.source"));
        f.Dock(cargo.PickupStation);
        f.Accept(offer);

        var journal = Assert.IsType<object?[]>(MissionFixture.Reply(f.Call("agentMgr", "GetMyJournalDetails", [])));
        var row = Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(journal[0])));
        var bookmarks = Assert.IsType<List<object?>>(row[6]);
        Assert.Collection(
            bookmarks,
            source => AssertStop(source, "objective.source", cargo.PickupStation, cargo.PickupSystemId, cargo.PickupTypeId),
            destination =>
                AssertStop(destination, "objective.destination", cargo.DestinationStation, offer.SystemId, cargo.DestinationTypeId)
        );
        Move(cargo.PickupSystemId);
        Assert.NotEqual(offer.SystemId, cargo.PickupSystemId);
        Assert.IsType<PilotCallResult.Failure>(Warp("objective.destination"));
        Assert.IsType<PilotCallResult.Success>(Warp("objective.source"));
        Move(offer.SystemId);
        Assert.IsType<PilotCallResult.Failure>(Warp("objective.source"));
        Assert.IsType<PilotCallResult.Success>(Warp("objective.destination"));

        PilotCallResult Warp(string type) => f.Call(service, "WarpToLocation", [type, 0L, 0d, false, null, null]);

        void Move(int system)
        {
            f.Db.Store.SetPosition(f.Context.Pilot.ShipId, new SpacePosition(1e10, 0, 0), system);
            var pilot = f.Db.Store.FindPilot(1000001)!;
            f.Context.Flight.Relocate(pilot, f.Services.GetRequiredService<ISystemObjects>().Load(system));
            f.Context.Flight.Snapshot();
        }

        void AssertStop(object? value, string location, int itemId, int system, int typeId)
        {
            var bookmark = BlueRead.Fields(Assert.IsType<BlueInstance>(value).State);
            Assert.Equal(offer.Agent.Id, bookmark["agentID"]);
            Assert.Equal(location, BlueMarshal.Text(bookmark["locationType"]));
            Assert.Equal(location == "objective.source" ? 0L : 1L, bookmark["isAgentBase"]);
            Assert.Equal(0L, bookmark["locationNumber"]);
            Assert.Equal((long)itemId, bookmark["itemID"]);
            Assert.Equal((long)system, bookmark["locationID"]);
            Assert.Equal((long)system, bookmark["solarsystemID"]);
            Assert.Equal((long)typeId, bookmark["typeID"]);
        }
    }

    private static (object? Message, List<object?> Actions, Dictionary<string, object?> Last) Conversation(PilotCallResult result)
    {
        var reply = Assert.IsType<object?[]>(MissionFixture.Reply(result));
        var dialogue = Assert.IsType<object?[]>(reply[0]);
        return (dialogue[0], Assert.IsType<List<object?>>(dialogue[1]), BlueRead.Fields(reply[1]));
    }
}
