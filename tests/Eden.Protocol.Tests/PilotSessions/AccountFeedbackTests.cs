using Eden.Gameplay.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class AccountFeedbackTests
{
    [Fact]
    public async Task NativeVotesKeepOneResponseAndPreserveRetriedCommentsAcrossCheckpoint()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        WorldDatabase database = new(fixture.Path);
        using var scope = fixture.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var inbox = scope.ServiceProvider.GetRequiredService<IAccountFeedbackInbox>();
        var owner = fixture.Store.FindPilot(1000001)!;
        var other = fixture.Store.FindPilot(1000002)!;
        using PilotCallContext first = new(
            1000001,
            owner.Account,
            [owner],
            p => new(fixture.Store, p, clock, new(), []),
            41,
            SignedSettings.Empty
        );
        using PilotCallContext second = new(
            1000002,
            other.Account,
            [other],
            p => new(fixture.Store, p, clock, new(), []),
            42,
            SignedSettings.Empty
        );
        const string comment = "  J'ai aimé la navigation.\nDeuxième phrase.  ";

        using (LiveWorld world = new(database, clock, combatObjects: false, simulationObjects: false))
        {
            Assert.Empty(inbox.Read().Responses);
            Assert.True(Reply(Call(first, "CastUpvote", [])));
            Assert.True(Assert.Single(inbox.Read().Responses).Positive);
            first.Select(owner);
            Assert.True(Reply(Call(first, "CastDownvote", [])));
            Assert.True(Reply(Call(first, "CastDownvote", [new BlueUnicode(comment)])));
            var recorded = Assert.Single(inbox.Read().Responses);
            Assert.False(recorded.Positive);
            Assert.Equal(comment.Trim(), recorded.Comment);
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            Assert.True(Reply(Call(first, "CastDownvote", [])));
            Assert.True(Reply(Call(first, "CastDownvote", [new BlueUnicode(comment)])));
            Assert.Equal(recorded, Assert.Single(inbox.Read().Responses));

            Assert.IsType<PilotCallResult.Failure>(Call(first, "CastDownvote", [new string('x', 1001)]));
            Assert.IsType<PilotCallResult.Failure>(Call(first, "CastDownvote", ["hello\0world"]));
            Assert.IsType<PilotCallResult.Failure>(Call(first, "CastUpvote", [1000002L]));
            Assert.IsType<PilotCallResult.Failure>(Call(first, "CastDownvote", [], new() { ["accountId"] = 1000002L }));
            Assert.True(Reply(Call(second, "CastUpvote", [])));
            Assert.Equal(recorded, Assert.Single(inbox.Read(1000002).Responses));
            await world.FlushAsync();
        }

        using (LiveWorld reopened = new(database, clock, combatObjects: false, simulationObjects: false))
        {
            Assert.Equal(2, inbox.Read().Responses.Count);
            Assert.Equal(comment.Trim(), Assert.Single(inbox.Read(1000002).Responses).Comment);
            Assert.True(Reply(Call(first, "CastUpvote", [])));
            var changed = Assert.Single(inbox.Read(1000002).Responses);
            Assert.True(changed.Positive);
            Assert.Null(changed.Comment);
        }

        PilotCallResult Call(PilotCallContext context, string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "userSvc", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        static bool Reply(PilotCallResult result) =>
            Assert.IsType<bool>(BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply)));
    }
}
