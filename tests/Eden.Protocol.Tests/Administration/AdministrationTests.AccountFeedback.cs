using System.Net;
using System.Net.Http.Json;
using Eden.Gameplay.Characters;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Administration;

public sealed partial class AdministrationTests
{
    [Fact]
    public async Task AccountFeedbackRequiresAdministratorAuthenticationAndIsNotCached()
    {
        await using var fixture = await Fixture.Start(liveWorld: true);
        const string route = "/api/admin/account-feedback";
        const string text = "Private feedback for this Eden host. <b>Literal text.</b>";
        fixture.World.Services.GetRequiredService<IAccountFeedback>().Record(1000001, new(false, text));

        using var unauthenticated = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.DoesNotContain(text, await unauthenticated.Content.ReadAsStringAsync());

        await fixture.SignIn();
        using var authorized = await fixture.Client.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
        Assert.True(authorized.Headers.CacheControl?.NoStore);
        var response = Assert.IsType<AccountFeedbackPage>(await authorized.Content.ReadFromJsonAsync<AccountFeedbackPage>());
        Assert.Equal(text, Assert.Single(response.Responses).Comment);
        using var badCursor = await fixture.Client.GetAsync(route + "?beforeAccount=0");
        Assert.Equal(HttpStatusCode.BadRequest, badCursor.StatusCode);
        Assert.Empty((await fixture.Client.GetFromJsonAsync<AccountFeedbackPage>(route + "?beforeAccount=1"))!.Responses);
    }
}
