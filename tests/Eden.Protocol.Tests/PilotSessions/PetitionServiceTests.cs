using Eden.Data.World.Support;
using Eden.Gameplay.Support;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Support;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class PetitionServiceTests
{
    [Fact]
    public void NativePetitionSurvivesCheckpointAndKeepsStaffCommentsPrivate()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        using var ownerScope = world.Services.CreateScope();
        using var staffScope = world.Services.CreateScope();
        using var outsiderScope = world.Services.CreateScope();
        var ownerPilot = world.Store.FindPilot(1000001)!;
        var otherPilot = world.Store.FindPilot(1000002)!;
        using var owner = Open(ownerScope.ServiceProvider, 1000001, 40);
        using var staff = Open(staffScope.ServiceProvider, 1000002, 41, PilotRole.Player | PilotRole.GameMasterLow);
        using var outsider = Open(outsiderScope.ServiceProvider, 1000002, 42);
        using var senior = Open(staffScope.ServiceProvider, 1000002, 43, PilotRole.Player | PilotRole.GameMasterHigh);
        var monitor = ownerScope.ServiceProvider.GetRequiredService<PetitionMonitor>();

        var hierarchy = Assert.IsType<object?[]>(Reply(owner, "GetCategoryHierarchicalInfo"));
        Assert.Equal(4, hierarchy.Length);
        var group = Assert.Single(Assert.IsType<Dictionary<long, object?>>(hierarchy[0]));
        Assert.Equal("en-us", BlueMarshal.Text(BlueRead.Tuple(group.Value, 2)[1]));
        Assert.Equal(2, List(owner, "GetCategories").Count);
        Assert.Equal(8L, Assert.Single(List(owner, "GetCategoryProperties", (long)PetitionCategory.Account)));
        Assert.Equal(
            ownerPilot.PilotId,
            BlueRead.Tuple(Assert.Single(List(owner, "PropertyPopulationInfo", "UserCharacters", null)), 2)[0]
        );
        Assert.Equal(
            otherPilot.PilotId,
            BlueRead.Tuple(Assert.Single(List(owner, "GetClientPickerInfo", otherPilot.Name, "Character")), 2)[1]
        );
        Assert.Equal(false, Reply(owner, "IsZendeskSwapEnabled"));
        Assert.Equal(false, Reply(owner, "IsZendeskEnabled"));
        Assert.Equal(false, Reply(owner, "IsSerenity"));
        Assert.Equal("", BlueMarshal.Text(Reply(owner, "GetUserCatalogCountry")));
        Assert.Equal(1L, Reply(owner, "MayPetition", (long)PetitionCategory.Gameplay, ownerPilot.PilotId));
        Assert.Equal(-4L, Reply(owner, "MayPetition", (long)PetitionCategory.Gameplay, otherPilot.PilotId));
        object?[] draft = ["Docking <test>", "A station service failed.", (long)PetitionCategory.Gameplay, null, ownerPilot.PilotId];
        Assert.Equal(true, Reply(owner, "CreatePetition", draft));
        Assert.Equal(true, Reply(owner, "CreatePetition", draft));
        var listed = Fields(Assert.Single(List(owner, "GetMyPetitionsEx")));
        Assert.Equal("Docking &lt;test&gt;", BlueMarshal.Text(listed["subject"]));
        long id = Assert.IsType<long>(listed["petitionID"]);
        Assert.Equal(true, Reply(owner, "HasOpenTickets"));

        owner.Select(ownerPilot);
        monitor.Enter(owner);
        staff.Select(otherPilot);
        outsider.Select(otherPilot);
        senior.Select(otherPilot);
        Assert.Single(List(staff, "GetQueues"));
        Assert.Equal(2, List(senior, "GetQueues").Count);
        Assert.IsType<PilotCallResult.Failure>(Call(outsider, "ClaimPetition", id));
        Assert.IsType<PilotCallResult.Failure>(Call(outsider, "GetPetitionMessages", id));
        Assert.Empty(List(outsider, "GetMyPetitionsEx"));
        Assert.Equal(id, Fields(Assert.Single(List(staff, "GetPetitionQueue", (long)PetitionQueue.General)))["petitionID"]);
        Assert.Equal(1L, Reply(staff, "ClaimPetition", id));
        Assert.Equal(0L, Reply(staff, "ClaimPetition", id));
        Assert.Empty(List(staff, "GetPetitionQueue", (long)PetitionQueue.General));
        Assert.Equal(id, Fields(Assert.Single(List(staff, "GetClaimedPetitions")))["petitionID"]);
        Assert.IsType<PilotCallResult.Failure>(Call(owner, "CancelPetition", id));

        Assert.Same(PilotCallResult.None, Call(owner, "PetitionerChat", id, "More details"));
        Assert.Same(PilotCallResult.None, Call(staff, "PetitioneeChat", id, "Internal comment", true));
        Assert.Same(PilotCallResult.None, Call(staff, "PetitioneeChat", id, "Local support response", false));
        monitor.Advance(owner);
        Assert.Single(owner.Notifications.OfType<PetitionReplyNotice>());
        Assert.Equal(3, List(staff, "GetPetitionMessages", id).Count);
        Assert.Equal(2, List(owner, "GetPetitionMessages", id).Count);
        var unread = Fields(Assert.Single(List(owner, "GetUnreadMessages")));
        Assert.Equal("Local support response", BlueMarshal.Text(unread["text"]));
        Assert.Same(PilotCallResult.None, Call(outsider, "MarkAsRead", unread["messageID"]));
        Assert.Single(List(owner, "GetUnreadMessages"));
        Assert.Same(PilotCallResult.None, Call(owner, "MarkAsRead", unread["messageID"]));
        Assert.Empty(List(owner, "GetUnreadMessages"));
        Assert.Same(PilotCallResult.None, Call(staff, "ClosePetition", id));
        monitor.Advance(owner);
        Assert.Single(owner.Notifications.OfType<PetitionClosedNotice>());
        Assert.IsType<PilotCallResult.NamedFailure>(Call(owner, "PetitionerChat", id, "Late response"));
        Assert.Same(PilotCallResult.None, Call(owner, "AddPetitionRating", id, 90L, 100L, 80L, "Thanks", clock.Now));
        Assert.Same(PilotCallResult.None, Call(owner, "UpdatePetitionRating", id, 80L, 100L, 90L, "Updated"));
        Assert.Equal(80L, Fields(Assert.Single(List(owner, "GetMyPetitionsEx")))["responseTimeRating"]);
        Assert.Equal(false, Reply(owner, "HasOpenTickets"));
        Assert.Equal((long)PetitionEvent.Closed, Fields(List(staff, "GetLog", id)[0])["eventID"]);

        using var state = Assert.IsType<WorldSnapshot>(world.Services.GetRequiredService<LiveWorld>().CaptureSnapshot());
        state.Project();
        using WorldDbContext durable = new(state.Database);
        var stored = Assert.IsType<SavedSupportPetition>(durable.Set<SavedSupportPetition>().Find(id));
        Assert.Equal((int)PetitionStatus.Closed, stored.Status);
        Assert.Equal(otherPilot.PilotId, stored.AssigneeId);
        Assert.Contains("Internal comment", stored.Content, StringComparison.Ordinal);

        clock.Seconds += 5;
        Assert.Equal(true, Reply(owner, "CreatePetition", "Follow-up", "One more issue", (long)PetitionCategory.Gameplay, null, null));
        Assert.IsType<PilotCallResult.Failure>(
            Call(owner, "CreatePetition", "Over quota", "One more issue", (long)PetitionCategory.Gameplay, null, null)
        );
        clock.Seconds += 24 * 60 * 60;
        Assert.Equal(1L, Reply(owner, "MayPetition", (long)PetitionCategory.Gameplay, null));
        var accountDraft = new object?[]
        {
            "Local account issue",
            "Account options",
            (long)PetitionCategory.Account,
            null,
            null,
            null,
            null,
            new List<object?>
            {
                new List<object?> { 8L, otherPilot.PilotId },
            },
        };
        Assert.IsType<PilotCallResult.Failure>(Call(owner, "CreatePetition", accountDraft));
        accountDraft[7] = new List<object?>
        {
            new List<object?> { 8L, ownerPilot.PilotId },
        };
        Assert.Equal(true, Reply(owner, "CreatePetition", accountDraft));
        var accountPetition = List(owner, "GetMyPetitionsEx")
            .Select(Fields)
            .Single(row => Equals(row["categoryID"], (long)PetitionCategory.Account));
        long escalated = Assert.IsType<long>(accountPetition["petitionID"]);
        Assert.Equal(1L, Reply(staff, "ClaimPetition", escalated));
        Assert.Same(PilotCallResult.None, Call(staff, "UnClaimPetition", escalated));
        Assert.Equal(1L, Reply(staff, "ClaimPetition", escalated));
        Assert.Same(PilotCallResult.None, Call(staff, "EscalatePetition", escalated, (long)PetitionQueue.Escalated));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, "GetPetitionQueue", (long)PetitionQueue.Escalated));
        Assert.Equal(escalated, Fields(Assert.Single(List(senior, "GetPetitionQueue", (long)PetitionQueue.Escalated)))["petitionID"]);
        Assert.Same(PilotCallResult.None, Call(owner, "CancelPetition", escalated));
        Assert.Same(PilotCallResult.None, Call(owner, "DeletePetition", escalated));
        Assert.DoesNotContain(List(owner, "GetMyPetitionsEx").Select(Fields), row => Equals(row["petitionID"], escalated));

        PilotCallContext Open(IServiceProvider services, long account, long session, PilotRole roles = PilotRole.Player)
        {
            var pilot = world.Store.FindPilot(account)!;
            return new(
                account,
                pilot.Account,
                [pilot],
                services.GetRequiredService<FlightSessionFactory>().Create,
                session,
                SignedSettings.Empty
            )
            {
                Roles = (long)roles,
            };
        }

        PilotCallResult Call(PilotCallContext context, string method, params object?[] args)
        {
            var services =
                context == owner ? ownerScope.ServiceProvider
                : context == staff ? staffScope.ServiceProvider
                : outsiderScope.ServiceProvider;
            return services
                .GetRequiredService<PilotCallRouter>()
                .Call(context, "petitioner", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });
        }

        object? Reply(PilotCallContext context, string method, params object?[] args) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(Call(context, method, args)).Reply));

        List<object?> List(PilotCallContext context, string method, params object?[] args) =>
            Assert.IsType<List<object?>>(Reply(context, method, args));

        static Dictionary<string, object?> Fields(object? value) => BlueRead.Fields(Assert.IsType<BlueInstance>(value).State);
    }
}
