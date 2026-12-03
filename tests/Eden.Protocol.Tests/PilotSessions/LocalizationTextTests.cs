using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class LocalizationTextTests
{
    [Fact]
    public void NativeTextCacheUsesMatchingSourcesAndRetainsTheLastValidStaffReload()
    {
        const string source = "res:/localizationFSD/localization_fsd_main.pickle";
        const string label = "UI/Eden/LocalMessage";
        const int id = 9010203;
        byte[] digest = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");
        using TestWorld fixture = new();
        string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(fixture.Path)!, "localization.json");
        Write("Café Eden");
        fixture.Services.Dispose();
        using var host = ServerServices.Build(new(fixture.Path), localizationText: new(path));
        using CorporationTestClient pilot = new(host, 1000001);
        using CorporationTestClient staff = new(host, 1000002, roles: PilotRole.QualityAssurance);
        var hashes = new Dictionary<string, object?> { [source] = digest };

        Assert.Same(PilotCallResult.None, Call(pilot, "GetAllTextChanges", [new Dictionary<string, object?> { [source] = new byte[16] }]));
        Assert.Empty(pilot.Context.NotificationsBeforeFlight);
        Assert.IsType<PilotCallResult.Failure>(Call(pilot, "GetAllTextChanges", [new Dictionary<string, object?> { [source] = 42L }]));
        Assert.Equal("Café Eden", CurrentText());
        Assert.Empty(staff.Context.NotificationsBeforeFlight);

        Write("Nouveau texte");
        Assert.False(Assert.IsType<bool>(Reply(Call(pilot, "ReloadFSDPickle", []))));
        Assert.Equal("Café Eden", CurrentText());
        Assert.True(Assert.IsType<bool>(Reply(Call(staff, "ReloadFSDPickle", []))));
        Assert.Equal("Nouveau texte", CurrentText());
        File.WriteAllText(path, "{");
        Assert.False(Assert.IsType<bool>(Reply(Call(staff, "ReloadFSDPickle", []))));
        Assert.Equal("Nouveau texte", CurrentText());

        string CurrentText()
        {
            pilot.Context.NotificationsBeforeFlight.Clear();
            Assert.Same(PilotCallResult.None, Call(pilot, "GetAllTextChanges", [hashes]));
            var notification = Assert.Single(pilot.Context.NotificationsBeforeFlight);
            Assert.Equal("OnUpdateLocalizationTextCache", notification.Name);
            var payload = Assert.IsType<object?[]>(
                Assert.Single(Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(notification.Arguments))))
            );
            Assert.Equal(3, payload.Length);
            var messages = Assert.IsType<Dictionary<string, object?>>(payload[0]);
            Assert.Empty(Assert.IsType<Dictionary<string, object?>>(payload[1]));
            Assert.Equal((long)id, Assert.IsType<Dictionary<string, object?>>(payload[2])[label]);
            return Assert.IsType<string>(Assert.IsType<Dictionary<long, object?>>(messages["en-us"])[id]);
        }

        void Write(string message) =>
            File.WriteAllText(
                path,
                System.Text.Json.JsonSerializer.Serialize(
                    new
                    {
                        Sources = new Dictionary<string, string> { [source] = Convert.ToHexString(digest) },
                        Messages = new Dictionary<string, Dictionary<int, string>> { ["en-us"] = new() { [id] = message } },
                        Labels = new Dictionary<string, int> { [label] = id },
                    }
                )
            );

        static PilotCallResult Call(CorporationTestClient client, string method, object?[] args) =>
            client.CallService("localizationServer", method, args);

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }
}
