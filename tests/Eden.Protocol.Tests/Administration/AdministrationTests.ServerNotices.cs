using System.Net;
using System.Net.Http.Json;
using Eden.Gameplay.Notifications;
using Eden.Server.Administration;

namespace Eden.Protocol.Tests.Administration;

public sealed partial class AdministrationTests
{
    [Fact]
    public async Task ServerNoticePublishingAndReceiptsRequireAdministratorWithBoundedRetry()
    {
        await using var fixture = await Fixture.Start(liveWorld: true);
        const string route = "/api/admin/server-notices";
        var request = new ServerNoticePublication(90000001, Guid.NewGuid(), "Maintenance", "Server restarts later today.");
        using var deniedPost = await fixture.Client.PostAsJsonAsync(route, request);
        using var deniedRead = await fixture.Client.GetAsync(route + "/1");
        Assert.Equal(HttpStatusCode.Unauthorized, deniedPost.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, deniedRead.StatusCode);

        await fixture.SignIn();
        fixture.Client.DefaultRequestHeaders.Remove(AdministrationHost.CsrfHeader);
        using var noToken = await fixture.Client.PostAsJsonAsync(route, request);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        await fixture.SignIn();
        using var spoofed = await fixture.Client.PostAsJsonAsync(
            route,
            new
            {
                request.PilotId,
                request.RequestId,
                request.Title,
                request.Text,
                publishedBy = "Forged operator",
            }
        );
        Assert.Equal(HttpStatusCode.BadRequest, spoofed.StatusCode);
        using var published = await fixture.Client.PostAsJsonAsync(route, request);
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        Assert.True(published.Headers.CacheControl?.NoStore);
        var result = Assert.IsType<PublishedServerNotice>(await published.Content.ReadFromJsonAsync<PublishedServerNotice>());
        Assert.Equal("Corey", result.PublishedBy);
        Assert.Equal(request.PilotId, result.PilotId);
        Assert.Null(result.OpenedAt);
        Assert.Equal(route + "/" + result.Id, published.Headers.Location?.OriginalString);
        using var receipt = await fixture.Client.GetAsync(published.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
        Assert.True(receipt.Headers.CacheControl?.NoStore);
        Assert.Equal(result, await receipt.Content.ReadFromJsonAsync<PublishedServerNotice>());

        using var conflict = await fixture.Client.PostAsJsonAsync(route, request with { Text = "Changed content" });
        Assert.Equal(HttpStatusCode.BadRequest, conflict.StatusCode);
        using var invalidPilot = await fixture.Client.PostAsJsonAsync(route, request with { PilotId = long.MaxValue });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPilot.StatusCode);
        using var invalidText = await fixture.Client.PostAsJsonAsync(route, request with { Title = "A\nB" });
        Assert.Equal(HttpStatusCode.BadRequest, invalidText.StatusCode);
        for (var index = 0; index < 9; index++)
        {
            using var another = await fixture.Client.PostAsJsonAsync(route, request with { RequestId = Guid.NewGuid() });
            Assert.Equal(HttpStatusCode.Created, another.StatusCode);
        }
        using var overLimit = await fixture.Client.PostAsJsonAsync(route, request with { RequestId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, overLimit.StatusCode);
        using var replay = await fixture.Client.PostAsJsonAsync(route, request);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(result, await replay.Content.ReadFromJsonAsync<PublishedServerNotice>());
        using var missing = await fixture.Client.GetAsync(route + "/" + long.MaxValue);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
