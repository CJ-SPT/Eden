using Eden.Gameplay.Notifications;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class ServerNoticeTests
{
    private const string Service = "notificationMgr";
    private const string LogMethod = "LogNotificationInteraction";

    [Fact]
    public async Task OfficialNoticeWireAndFirstOwnedOpenSurviveCheckpoint()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        WorldDatabase database = new(fixture.Path);
        var recipient = fixture.Store.FindPilot(1000001)!;
        var outsider = fixture.Store.FindPilot(1000002)!;
        using var recipientScope = fixture.Services.CreateScope();
        using var outsiderScope = fixture.Services.CreateScope();
        using PilotCallContext owner = new(
            1000001,
            recipient.Account,
            [recipient],
            p => new(fixture.Store, p, clock, new(), []),
            41,
            SignedSettings.Empty
        );
        using PilotCallContext other = new(
            1000002,
            outsider.Account,
            [outsider],
            p => new(fixture.Store, p, clock, new(), []),
            42,
            SignedSettings.Empty
        );
        var router = recipientScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var outsiderRouter = outsiderScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var monitor = recipientScope.ServiceProvider.GetRequiredService<InboxHandler>();
        var outsiderMonitor = outsiderScope.ServiceProvider.GetRequiredService<InboxHandler>();
        var notices = fixture.Services.GetRequiredService<IServerNoticeAdministration>();
        var request = new ServerNoticePublication(recipient.PilotId, Guid.NewGuid(), "Étoile & maintenance", "Literal <a>\r\nDetails");
        PublishedServerNotice first;
        long openedAt;

        using (LiveWorld world = new(database, clock, combatObjects: false, simulationObjects: false))
        {
            Assert.IsType<PilotCallResult.UnsupportedCall>(Call(router, owner, LogMethod, [null]));
            owner.Select(recipient);
            other.Select(outsider);
            monitor.Enter(owner);
            outsiderMonitor.Enter(other);
            first = notices.Publish(request, "Local operator");
            Assert.True(first.Id > 0);
            Assert.Null(first.OpenedAt);
            monitor.Advance(owner);
            outsiderMonitor.Advance(other);
            monitor.Advance(owner);
            var pushed = Assert.Single(owner.Notifications.OfType<InboxNotificationReceived>());
            Assert.Empty(other.Notifications.OfType<InboxNotificationReceived>());
            object?[] push = BlueRead.Tuple(Decode(pushed.Arguments), 5);
            Assert.Equal(new object?[] { first.Id, 171L, 1L, clock.Now }, push[..4]);
            AssertPayload(BlueRead.Fields(push[4]), first.Id);
            var item = Assert.IsType<BlueInstance>(Assert.Single(Rows(Call(router, owner, "GetByGroupID", [14L]))));
            var fields = BlueRead.Fields(item.State);
            Assert.Equal(first.Id, fields["notificationID"]);
            Assert.Equal(171L, fields["typeID"]);
            AssertPayload(BlueRead.Fields(fields["data"]), first.Id);
            Assert.Empty(Rows(Call(outsiderRouter, other, "GetAllNotifications", [])));
            Assert.Empty(Rows(Call(router, owner, "GetByGroupID", [11L])));

            Assert.Null(Reply(Call(outsiderRouter, other, LogMethod, [first.Id])));
            Assert.Null(Reply(Call(router, owner, LogMethod, [null])));
            Assert.Null(Reply(Call(router, owner, LogMethod, [long.MaxValue])));
            Assert.IsType<PilotCallResult.Failure>(Call(router, owner, LogMethod, [0L]));
            Assert.IsType<PilotCallResult.Failure>(Call(router, owner, LogMethod, [first.Id, recipient.PilotId]));
            Assert.Null(Reply(Call(router, owner, "MarkAsProcessed", [new List<object?> { first.Id }])));
            Assert.Null(notices.Read(first.Id)!.OpenedAt);
            clock.AdvanceWallTime(TimeSpan.FromMinutes(1));
            openedAt = clock.Now;
            Assert.Null(Reply(Call(router, owner, LogMethod, [first.Id])));
            Assert.Equal(openedAt, notices.Read(first.Id)!.OpenedAt);
            clock.AdvanceWallTime(TimeSpan.FromMinutes(1));
            Assert.Null(Reply(Call(router, owner, LogMethod, [first.Id])));
            Assert.Equal(openedAt, notices.Read(first.Id)!.OpenedAt);

            var deleted = notices.Publish(request with { RequestId = Guid.NewGuid() }, "Local operator");
            Assert.Null(Reply(Call(router, owner, "DeleteNotifications", [new List<object?> { deleted.Id }])));
            Assert.Null(Reply(Call(router, owner, LogMethod, [deleted.Id])));
            Assert.Null(notices.Read(deleted.Id)!.OpenedAt);
            await world.FlushAsync();
        }
        using (LiveWorld reopened = new(database, clock, combatObjects: false, simulationObjects: false))
        {
            Assert.Equal(first with { OpenedAt = openedAt }, notices.Read(first.Id));
            Assert.Equal(first.Id, notices.Publish(request, "Another operator").Id);
            Assert.Equal("Local operator", notices.Read(first.Id)!.PublishedBy);
            Assert.Single(Rows(Call(router, owner, "GetByGroupID", [14L])));
        }
    }

    private static PilotCallResult Call(PilotCallRouter router, PilotCallContext context, string method, object?[] args) =>
        router.Call(context, Service, method, Decode(args), _ => { });

    private static object? Decode(object? value) => BlueMarshal.Decode(BlueMarshal.Encode(value));

    private static object? Reply(PilotCallResult result) => Decode(Assert.IsType<PilotCallResult.Success>(result).Reply);

    private static List<object?> Rows(PilotCallResult result) => Assert.IsType<List<object?>>(Reply(result));

    private static void AssertPayload(Dictionary<string, object?> payload, long id)
    {
        Assert.Equal(new[] { "reference_id", "text", "title" }, payload.Keys.Order());
        Assert.Equal(id, payload["reference_id"]);
        Assert.Equal("Eden — Étoile &amp; maintenance", BlueMarshal.Text(payload["title"]));
        Assert.Equal("Literal &lt;a&gt;<br>Details", BlueMarshal.Text(payload["text"]));
    }
}
