using System.Net;
using System.Net.Http.Json;
using Eden.Gameplay.Chat;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Administration;

public sealed partial class AdministrationTests
{
    [Fact]
    public async Task PlayerReportContentRequiresAdministratorAuthenticationAndIsNotCached()
    {
        await using var fixture = await Fixture.Start(liveWorld: true);
        const string route = "/api/admin/player-reports";
        const string comments = "Fixture evidence. <b>Literal text.</b>";
        fixture
            .World.Services.GetRequiredService<IPlayerAbuseReports>()
            .File(1000001, 90000001, new(90000002, PlayerAbuseKind.Other, comments));

        using var unauthenticated = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.DoesNotContain(comments, await unauthenticated.Content.ReadAsStringAsync());

        await fixture.SignIn();
        using var authorized = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
        Assert.True(authorized.Headers.CacheControl?.NoStore);
        var response = Assert.IsType<PlayerAbuseReportPage>(await authorized.Content.ReadFromJsonAsync<PlayerAbuseReportPage>());
        Assert.Equal(comments, Assert.Single(response.Reports).Submission.Comments);

        using var badCursor = await fixture.Client.GetAsync(route + "?before=0");
        Assert.Equal(HttpStatusCode.BadRequest, badCursor.StatusCode);
        Assert.Empty((await fixture.Client.GetFromJsonAsync<PlayerAbuseReportPage>(route + "?before=1"))!.Reports);
    }
}
