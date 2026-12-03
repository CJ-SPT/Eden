using System.Security.Cryptography;
using System.Text;
using Eden.Gameplay.Chat;
using Eden.Protocol.Chat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.Server.Chat;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Chat;

public sealed class BannedWordsTests
{
    [Fact]
    public void NativeWordChecksAdvertiseSeparateRulesAndEnforceTheChatList()
    {
        using TestWorld fixture = new();
        var policy = ChatWordPolicy.Read("""["promo+code"]""", """["sensitive query"]""");
        using var services = ServerServices.Build(new(fixture.Path), wordPolicy: policy, liveWorld: true);
        using CorporationTestClient client = new(services, 1000001);
        var configuration = BlueRead.Fields(Reply(client.CallService("machoNet", "GetGlobalConfig", [])));
        Assert.Equal(true, configuration["banned_words_enabled"]);
        Assert.Equal(true, configuration["banned_words_search_enabled"]);
        Pattern("blocked", "(?iu)promo\\+code");
        Pattern("intercepted", "(?iu)sensitive\\ query");
        Assert.IsType<PilotCallResult.Failure>(Call("fetch_regexes", ["unconfigured"]));
        Assert.Same(PilotCallResult.None, Call("check_words_allowed", ["sensitive query", "promo-code"]));
        Assert.Same(PilotCallResult.None, Call("check_search_words_allowed", ["PROMO+CODE"]));
        Assert.Equal(
            "LocationNameInvalidBannedWord",
            Assert.IsType<PilotCallResult.NamedFailure>(Call("check_words_allowed", ["please use PROMO+CODE"])).Name
        );
        Assert.Equal(
            "SearchStringContainsBannedWord",
            Assert.IsType<PilotCallResult.NamedFailure>(Call("check_search_words_allowed", ["A SENSITIVE QUERY"])).Name
        );
        var options = new Dictionary<string, object?> { ["err_message"] = "ChatContentInvalidBannedWords" };
        Assert.Equal(
            "ChatContentInvalidBannedWords",
            Assert
                .IsType<PilotCallResult.NamedFailure>(client.CallService("bannedwords", "check_words_allowed", ["Promo+Code"], options))
                .Name
        );
        options["err_message"] = "ArbitraryError";
        Assert.IsType<PilotCallResult.Failure>(client.CallService("bannedwords", "check_words_allowed", ["Promo+Code"], options));

        var chat = services.GetRequiredService<ChatRuntime>();
        string token = BlueRead.Text(Reply(client.CallService("chatAuthenticationService", "GetAuthenticationToken", [])));
        var connection = chat.Authenticate("90000001", token);
        var room = HelpChatChannels.Rookie;
        chat.Join(connection.Id, room, "join");
        Assert.Throws<InvalidDataException>(() => chat.Send(connection.Id, room, "Here is a PROMO+CODE", "rejected"));
        chat.Send(connection.Id, room, "A sensitive query", "accepted");

        PilotCallResult Call(string method, object?[] args) => client.CallService("bannedwords", method, args);

        void Pattern(string category, string expected)
        {
            var rows = Assert.IsType<List<object?>>(Reply(Call("fetch_regexes", [category])));
            var entry = BlueRead.Fields(Assert.Single(rows));
            Assert.Equal(expected, BlueRead.Text(entry["regex"]));
            string hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(expected))).ToLowerInvariant();
            Assert.Equal(hash, BlueRead.Text(entry["hash"]));
        }

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }
}
