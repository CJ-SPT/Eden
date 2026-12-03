using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server.Launcher;

namespace Eden.Protocol.Tests.Administration;

public sealed partial class AdministrationTests
{
    [Fact]
    public async Task ClientHudDiagnosticsExposeOnlyAggregateCountsToAdministrator()
    {
        var launcher = new LauncherOptions { ClientHudDiagnosticsAccounts = [1000001, 1000002] };
        await using var fixture = await Fixture.Start(launcher: launcher);
        const string route = "/api/admin/client-hud-diagnostics";
        using CorporationTestClient pilot = new(fixture.World, 1000001);
        using CorporationTestClient other = new(fixture.World, 1000002);
        Assert.Same(
            PilotCallResult.None,
            pilot.CallService(
                "charMgr",
                "LogSettings",
                [new Dictionary<string, object?> { ["showModuleTooltips"] = true, ["showEmptySlots"] = true }]
            )
        );
        Assert.Same(
            PilotCallResult.None,
            other.CallService(
                "charMgr",
                "LogSettings",
                [new Dictionary<string, object?> { ["showModuleTooltips"] = false, ["showEmptySlots"] = true }]
            )
        );
        using var denied = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        await fixture.SignIn();
        using var authorized = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
        Assert.True(authorized.Headers.CacheControl?.NoStore);
        var body = await authorized.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(
            new[] { "emptySlotsShown", "moduleTooltipsEnabled", "reports" },
            body.EnumerateObject().Select(field => field.Name).Order()
        );
        Assert.Equal(2, body.GetProperty("reports").GetInt32());
        Assert.Equal(1, body.GetProperty("moduleTooltipsEnabled").GetInt32());
        Assert.Equal(2, body.GetProperty("emptySlotsShown").GetInt32());
    }
}
