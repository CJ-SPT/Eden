using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server.Launcher;

namespace Eden.Protocol.Tests.Administration;

public sealed partial class AdministrationTests
{
    [Fact]
    public async Task InformationGatheringDiagnosticsExposeOnlyAggregateCountsToAdministrator()
    {
        LauncherOptions launcher = new() { ClientInformationDiagnosticsAccounts = [1000001] };
        await using var fixture = await Fixture.Start(launcher: launcher);
        const string route = "/api/admin/client-information-diagnostics";
        using CorporationTestClient pilot = new(fixture.World, 1000001);
        var time = DateTime.UtcNow.ToFileTimeUtc();
        pilot.CallService("infoGatheringMgr", "LogInfoEventsFromClient", [InformationGatheringTests.Payload(time, 3)]);
        using var denied = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        await fixture.SignIn();
        using var authorized = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
        Assert.True(authorized.Headers.CacheControl?.NoStore);
        var body = await authorized.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            new[]
            {
                "atLeast2000Milliseconds",
                "from100Through499Milliseconds",
                "from500Through1999Milliseconds",
                "reports",
                "under100Milliseconds",
            },
            body.EnumerateObject().Select(field => field.Name).Order()
        );
        Assert.Equal(1, body.GetProperty("reports").GetInt32());
        Assert.Equal(1, body.GetProperty("atLeast2000Milliseconds").GetInt32());
    }
}
