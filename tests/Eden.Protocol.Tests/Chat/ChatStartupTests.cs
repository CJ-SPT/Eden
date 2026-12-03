using System.Security.Cryptography;
using Eden.Gameplay.Chat;
using Eden.Protocol.Chat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server.Chat;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Chat;

public sealed class ChatStartupTests
{
    [Theory]
    [InlineData(false, null, "about:blank")]
    [InlineData(false, "https://portal.example.invalid/start", "https://portal.example.invalid/start")]
    [InlineData(true, "https://portal.example.invalid/start", "about:blank")]
    public void NativeBrowserPolicyReadsSiteSettingsAndUsesTheBlankPageDuringLockdown(bool locked, string? home, string expectedHome)
    {
        using TestWorld world = new();
        using CorporationTestClient client = new(world, 1000001);
        ChatSafetyHandler handler = new(BrowserAccessPolicy.Read(locked, home));
        Assert.Equal(expectedHome, BlueRead.Text(Reply("GetDefaultHomePage")));
        Assert.Equal(locked, Reply("IsBrowserInLockdown"));
        Assert.Equal(ChatSafetyHandler.EmptySitesHash, BlueRead.Text(Reply("GetFlaggedSitesHash")));
        Assert.IsType<PilotCallResult.Failure>(
            handler.Call(client.Context, "browserLockdownSvc", "GetDefaultHomePage", new object?[] { 1L }, null)
        );
        Assert.Throws<InvalidDataException>(() => BrowserAccessPolicy.Read(false, "https://user:token@example.invalid/"));
        Assert.Throws<InvalidDataException>(() => BrowserAccessPolicy.Read(false, "file:///local"));

        object? Reply(string method) =>
            BlueMarshal.Decode(
                BlueMarshal.Encode(
                    Assert
                        .IsType<PilotCallResult.Success>(
                            handler.Call(client.Context, "browserLockdownSvc", method, Array.Empty<object?>(), null)
                        )
                        .Reply
                )
            );
    }

    [Fact]
    public void NativeHelpRoutesUseConnectionLocaleAndOptionalOverride()
    {
        using TestWorld world = new();
        using var scope = world.Services.CreateScope();
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), []),
            42,
            SignedSettings.Empty
        )
        {
            LanguageId = "FR",
        };
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();

        Assert.Same(PilotCallResult.Unsupported, Call("GetHelpChannel"));
        context.Select(pilot);
        Assert.Equal("system_263238_504075", Channel(Call("GetHelpChannel")));
        Assert.Equal("system_263238_263267", Channel(Call("GetHelpChannel", "DE"u8.ToArray())));
        Assert.Equal("system_263238_263262", Channel(Call("GetHelpChannel", "ES")));
        Assert.Equal("system_263238_504075", Channel(Call("GetHelpChannel")));
        Assert.Equal("system_263238_263259", Channel(Call("GetRookieChannel")));

        Assert.Same(PilotCallResult.None, router.Call(context, "authentication", "SetLanguageID", new object?[] { "KO" }, _ => { }));
        Assert.Equal("system_263238_553782", Channel(Call("GetHelpChannel")));
        Assert.IsType<PilotCallResult.Failure>(Call("GetHelpChannel", 42L));
        Assert.IsType<PilotCallResult.Failure>(Call("GetHelpChannel", "FR", "DE"));
        Assert.IsType<PilotCallResult.Failure>(Call("GetRookieChannel", "FR"));

        PilotCallResult Call(string method, params object?[] args) =>
            router.Call(context, "XmppChatMgr", method, args, _ => { }, new() { ["machoVersion"] = 1L });

        static string Channel(PilotCallResult result) =>
            BlueMarshal.Text(BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply)));
    }

    [Fact]
    public void DiscoveryAndUrlSafetyWorkBeforeSelectionWhileChatAuthenticationRemainsGated()
    {
        using TestWorld world = new();
        using var scope = world.Services.CreateScope();
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), []),
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        object? Reply(string service, string method) =>
            Assert
                .IsType<PilotCallResult.Success>(
                    router.Call(context, service, method, Array.Empty<object?>(), _ => { }, new() { ["machoVersion"] = 1L })
                )
                .Reply.ToBlue();
        Assert.Equal("eden.chat", BlueMarshal.Text(Reply("XmppChatMgr", "Hostname")));
        Assert.Equal("127.0.0.1", BlueMarshal.Text(Reply("XmppChatMgr", "GetDeprecatedPrefsFallback")));
        string hash = BlueMarshal.Text(Reply("browserLockdownSvc", "GetFlaggedSitesHash"));
        Assert.Equal(Convert.ToHexStringLower(MD5.HashData("[]"u8)), hash);
        Assert.Empty(Assert.IsType<List<object?>>(Reply("browserLockdownSvc", "GetFlaggedSitesList")));
        Assert.Same(
            PilotCallResult.Unsupported,
            router.Call(context, "chatAuthenticationService", "GetAuthenticationToken", Array.Empty<object?>(), _ => { })
        );
        Assert.Null(world.Services.GetRequiredService<ChatRuntime>().User(pilot.PilotId));
        context.Select(pilot);
        Assert.Equal(hash, BlueMarshal.Text(Reply("browserLockdownSvc", "GetFlaggedSitesHash")));
        Assert.IsType<PilotCallResult.Failure>(
            router.Call(context, "browserLockdownSvc", "GetFlaggedSitesList", new object?[] { 1L }, _ => { })
        );
        Assert.Same(PilotCallResult.Unsupported, router.Call(context, "browserLockdownSvc", "Unknown", Array.Empty<object?>(), _ => { }));
    }
}
