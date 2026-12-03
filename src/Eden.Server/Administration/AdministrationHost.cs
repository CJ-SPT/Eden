using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Chat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Notifications;
using Eden.Infrastructure.Diagnostics;
using Eden.Server.Administration.Components;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

namespace Eden.Server.Administration;

internal static class AdministrationHost
{
    internal const int DefaultPort = 26003;
    internal const string CsrfHeader = "X-Eden-Admin-Csrf";

    internal static WebApplication Create(
        IServiceProvider? worldServices,
        string worldPath,
        int port = DefaultPort,
        string? publicOrigin = null,
        IPAddress? listenAddress = null,
        string? certificatePath = null,
        WorldWipeRequest? worldWipe = null,
        WorldSetupRequest? worldSetup = null
    )
    {
        if (port is < 0 or > 65535)
        {
            throw new InvalidDataException("Invalid administration port.");
        }
        Uri? httpsOrigin = null;
        if (!string.IsNullOrEmpty(publicOrigin))
        {
            httpsOrigin = ParseOrigin(publicOrigin);
            if (httpsOrigin?.Scheme != Uri.UriSchemeHttps || listenAddress is null || string.IsNullOrWhiteSpace(certificatePath))
            {
                throw new InvalidDataException("Remote administration requires an HTTPS origin, a listen address, and a TLS certificate.");
            }
        }
        var secureCookies = httpsOrigin is null ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        AdministratorAccounts administrators = new(worldPath);
        if (!administrators.Provisioned)
        {
            throw new InvalidDataException("Provision a local administrator before starting administration.");
        }
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                ApplicationName = typeof(AdministrationHost).Assembly.GetName().Name,
                ContentRootPath = AppContext.BaseDirectory,
            }
        );
        // Inherited Kestrel endpoints and URLs cannot add an administration listener.
        builder.Configuration.Sources.Clear();
        builder.WebHost.UseStaticWebAssets();
        builder.Logging.ClearProviders();
        // Blazor handles circuit exceptions internally and reports them through the framework logger.
        builder.Logging.SetMinimumLevel(LogLevel.None);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Components.Server.Circuits", LogLevel.Warning);
        builder.Logging.AddConsole(options =>
        {
            options.LogToStandardErrorThreshold = LogLevel.Warning;
            options.QueueFullMode = ConsoleLoggerQueueFullMode.DropWrite;
        });
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxRequestBodySize = 8 * 1024 * 1024;
            if (httpsOrigin is null)
            {
                options.Listen(IPAddress.Loopback, port);
            }
            else
            {
                options.Listen(
                    listenAddress!,
                    port,
                    endpoint => endpoint.UseHttps(certificatePath!, Environment.GetEnvironmentVariable("EDEN_CERTIFICATE_PASSWORD"))
                );
            }
        });
        builder.Services.AddSingleton(administrators);
        builder.Services.AddSingleton(worldWipe ?? new WorldWipeRequest(worldPath));
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        );
        builder.Services.AddSingleton(new AdministrationSite(worldSetup));
        if (worldServices is not null)
        {
            builder.Services.AddSingleton(worldServices.GetRequiredService<IWorldConfiguration>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<WorldDatabase>());
            builder.Services.AddSingleton<OptionalDataImporter>();
            builder.Services.AddSingleton(provider => new OptionalDataImports(
                provider.GetRequiredService<OptionalDataImporter>().Import,
                provider.GetRequiredService<WorldDatabase>().TrafficSnapshotPath,
                provider.GetRequiredService<IHostApplicationLifetime>()
            ));
            builder.Services.AddHostedService(provider => provider.GetRequiredService<OptionalDataImports>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<CatalogProvider>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<IServerKillboard>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<IPlayerAbuseReportInbox>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<IAccountFeedbackInbox>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<IClientHudDiagnosticsReport>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<IClientInformationDiagnosticsReport>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<IServerNoticeAdministration>());
            builder.Services.AddSingleton(provider => new CatalogBrowser(provider.GetRequiredService<CatalogProvider>()));
            builder.Services.AddScoped<AdministrationOperations>();
            builder.Services.AddSingleton(worldServices.GetRequiredService<Eden.World.Modding.ModStore>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<Eden.Server.Modding.ModPublisher>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<ICapsuleerPopulation>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<ICapsuleerDiagnostics>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<ICapsuleerInspection>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<ICapsuleerScene>());
            builder.Services.AddSingleton(worldServices.GetRequiredService<Eden.World.Capsuleers.CapsuleerCorporationIdentityStore>());
            builder.Services.AddSingleton(
                new ServerPerformanceMonitor(
                    TimeProvider.System,
                    worldServices.GetRequiredService<PilotGate>(),
                    worldServices.GetService<LiveWorld>(),
                    readCapsuleers: () =>
                        new(
                            worldServices.GetRequiredService<ICapsuleerDiagnostics>().Read(),
                            worldServices.GetRequiredService<ICapsuleerScene>().MaterializedPilots
                        ),
                    frames: worldServices.GetService<Eden.Infrastructure.Diagnostics.SessionFrameMonitor>()
                )
            );
        }
        var protection = builder
            .Services.AddDataProtection()
            .SetApplicationName("Eden.Administration." + administrators.Realm)
            .PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(worldPath) + ".admin-keys"));
        if (OperatingSystem.IsWindows())
        {
            protection.ProtectKeysWithDpapi();
        }
        builder
            .Services.AddAuthentication(AdministratorAccounts.Scheme)
            .AddCookie(
                AdministratorAccounts.Scheme,
                options =>
                {
                    options.Cookie.Name = ".Eden.Admin." + administrators.Realm;
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Strict;
                    options.Cookie.SecurePolicy = secureCookies;
                    options.LoginPath = "/login";
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
                    options.SlidingExpiration = false;
                    options.Events.OnValidatePrincipal = async context =>
                    {
                        if (context.Principal is not { } user || !administrators.IsCurrent(user))
                        {
                            context.RejectPrincipal();
                            await context.HttpContext.SignOutAsync(AdministratorAccounts.Scheme);
                        }
                    };
                    options.Events.OnRedirectToLogin = context =>
                    {
                        if (context.Request.Path.StartsWithSegments("/api"))
                        {
                            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        }
                        else
                        {
                            context.Response.Redirect(context.RedirectUri);
                        }
                        return Task.CompletedTask;
                    };
                }
            );
        builder.Services.AddAuthorization(options =>
            options.AddPolicy(
                AdministratorAccounts.Policy,
                policy =>
                    policy
                        .AddAuthenticationSchemes(AdministratorAccounts.Scheme)
                        .RequireAuthenticatedUser()
                        .RequireRole(AdministratorAccounts.Role)
            )
        );
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = CsrfHeader;
            options.Cookie.Name = ".Eden.Admin.Csrf." + administrators.Realm;
            options.Cookie.SameSite = SameSiteMode.Strict;
            if (httpsOrigin is not null)
            {
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            }
        });
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(
                "administrator-login",
                _ =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        "administration",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }
                    )
            );
        });
        var app = builder.Build();
        app.Use(
            async (context, next) =>
            {
                if (!AllowedRequest(context, httpsOrigin))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
                context.Response.Headers.CacheControl = "no-store";
                context.Response.Headers.XFrameOptions = "DENY";
                context.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
                try
                {
                    await next(context);
                }
                catch (AntiforgeryValidationException)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                }
                catch (UnauthorizedAccessException)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                }
                catch (Exception error) when (error is InvalidDataException or JsonException or ArgumentException or KeyNotFoundException)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsJsonAsync(new AdminValidationResult(false, [error.Message]));
                }
                catch (InvalidOperationException error)
                {
                    context.Response.StatusCode = StatusCodes.Status409Conflict;
                    await context.Response.WriteAsJsonAsync(new AdminValidationResult(false, [error.Message]));
                }
                catch (Exception error)
                {
                    ServerLog.Console.Error($"Administration request failed: {error}");
                    throw;
                }
            }
        );
        app.Use(
            async (context, next) =>
            {
                var path = context.Request.Path;
                if (
                    worldSetup is not null
                    && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
                    && !path.StartsWithSegments("/api")
                    && !System.IO.Path.HasExtension(path)
                    && path != "/login"
                    && path != "/world/setup"
                )
                {
                    context.Response.Redirect("/world/setup");
                    return;
                }
                await next(context);
            }
        );
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
        app.UseRateLimiter();
        app.MapPost(
                "/session/login",
                async (HttpContext context, IAntiforgery antiforgery) =>
                {
                    await antiforgery.ValidateRequestAsync(context);
                    if (context.Request.ContentLength is > 4096)
                    {
                        return Results.BadRequest();
                    }
                    var form = await context.Request.ReadFormAsync();
                    var user = administrators.Authenticate(form["name"].ToString(), form["password"].ToString());
                    if (user is null)
                    {
                        return Results.Redirect("/login?failed=true");
                    }
                    await context.SignInAsync(AdministratorAccounts.Scheme, user, new AuthenticationProperties { IsPersistent = false });
                    return Results.Redirect(worldSetup is null ? "/" : "/world/setup");
                }
            )
            .AllowAnonymous()
            .RequireRateLimiting("administrator-login");
        app.MapPost(
                "/logout",
                async (HttpContext context, IAntiforgery antiforgery) =>
                {
                    await antiforgery.ValidateRequestAsync(context);
                    await context.SignOutAsync(AdministratorAccounts.Scheme);
                    return Results.Redirect("/login");
                }
            )
            .RequireAuthorization(AdministratorAccounts.Policy);
        var api = app.MapGroup("/api/admin").RequireAuthorization(AdministratorAccounts.Policy);
        api.AddEndpointFilter(
            async (context, next) =>
            {
                if (HttpMethods.IsPost(context.HttpContext.Request.Method))
                {
                    await context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context.HttpContext);
                }
                return await next(context);
            }
        );
        api.MapGet(
            "/antiforgery",
            (HttpContext context, IAntiforgery antiforgery) => new { token = antiforgery.GetAndStoreTokens(context).RequestToken }
        );
        if (worldSetup is not null)
        {
            api.MapGet(
                "/world/setup-draft",
                (string? profile) =>
                {
                    WorldSetupRequest.RequireEstablished(profile);
                    return Results.Text(WorldSetupStore.Export(worldSetup.Draft()), "application/json");
                }
            );
            api.MapPost(
                "/world/setup",
                async (HttpContext context) =>
                {
                    var form = await context.Request.ReadFormAsync();
                    WorldSetupRequest.RequireEstablished(form["profile"].ToString());
                    worldSetup.Prepare(form["document"].ToString(), context.User.Identity!.Name!);
                    context.Response.OnCompleted(worldSetup.BeginStartup);
                    return Results.Content(
                        "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Starting world</title>"
                            + "<h1>Starting world</h1><p>Eden saved your settings and is preparing the world.</p>"
                            + "<p>In the launcher, choose Check again to see when accounts are open.</p></html>",
                        "text/html"
                    );
                }
            );
        }
        else
        {
            MapWorldEndpoints(api);
        }
        app.MapStaticAssets();
        app.MapRazorComponents<AdministrationApp>().AddInteractiveServerRenderMode().RequireAuthorization(AdministratorAccounts.Policy);
        return app;
    }

    private static void MapWorldEndpoints(RouteGroupBuilder api)
    {
        api.MapGet("/performance", (ClaimsPrincipal user, AdministrationOperations operations) => operations.Performance(user));
        api.MapGet(
            "/client-hud-diagnostics",
            (HttpContext context, IClientHudDiagnosticsReport diagnostics) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return Results.Ok(diagnostics.Read());
            }
        );
        api.MapGet(
            "/client-information-diagnostics",
            (HttpContext context, IClientInformationDiagnosticsReport diagnostics) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return Results.Ok(diagnostics.Read());
            }
        );
        MapServerNotices(api);
        api.MapGet(
            "/account-feedback",
            (HttpContext context, long? beforeAccount, IAccountFeedbackInbox feedback) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return beforeAccount is <= 0 ? Results.BadRequest() : Results.Ok(feedback.Read(beforeAccount));
            }
        );
        api.MapGet(
            "/player-reports",
            (HttpContext context, long? before, IPlayerAbuseReportInbox reports) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return before is <= 0 ? Results.BadRequest() : Results.Ok(reports.Read(before));
            }
        );
        api.MapPost(
            "/optional-data/{dataset}",
            async (string dataset, ClaimsPrincipal user, AdministrationOperations operations) =>
            {
                var source = dataset switch
                {
                    "market" => OptionalDataset.Market,
                    "traffic" => OptionalDataset.Traffic,
                    _ => (OptionalDataset?)null,
                };
                if (source is null)
                {
                    return Results.NotFound();
                }
                await operations.StartOptionalDataImport(user, source.Value);
                return Results.Redirect("/optional-data");
            }
        );
        api.MapPost(
            "/world/wipe",
            async (HttpContext context, AdministrationOperations operations, WorldWipeRequest wipe) =>
            {
                var form = await context.Request.ReadFormAsync();
                var choice = form["recreation"].ToString() switch
                {
                    "reuse" => WorldRecreation.Reuse,
                    "configure" => WorldRecreation.Configure,
                    _ => throw new InvalidDataException("Choose how to recreate the world."),
                };
                if (!long.TryParse(form["generation"], out long generation))
                {
                    throw new InvalidDataException("Reload the World page before requesting a wipe.");
                }
                var plan = await operations.WipeWorld(context.User, form["confirmation"].ToString(), choice, generation, wipe);
                context.Response.OnCompleted(wipe.BeginShutdown);
                string backup = WebUtility.HtmlEncode(plan.BackupDirectory);
                return Results.Content(
                    "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>World wipe requested</title>"
                        + "<h1>World wipe requested</h1><p>Eden is stopping. The wipe will run only after a successful shutdown "
                        + "and verified backup.</p><p>Backup directory: <code>"
                        + backup
                        + "</code></p>"
                        + "<p>Wait for the server console to report completion before restarting. "
                        + "If it reports a failure, keep the server stopped and inspect the error.</p></html>",
                    "text/html"
                );
            }
        );
        api.MapGet("/population", (ClaimsPrincipal user, AdministrationOperations operations) => operations.Population(user));
        api.MapGet(
            "/population/directory",
            async (ClaimsPrincipal user, AdministrationOperations operations, CapsuleerDirectory directory, string? search, int? page) =>
                Enum.IsDefined(directory)
                    ? Results.Ok(await operations.BrowsePopulation(user, directory, search, page ?? 0))
                    : Results.BadRequest()
        );
        api.MapGet(
            "/population/bots/{id:long}",
            async (ClaimsPrincipal user, AdministrationOperations operations, long id) =>
                await operations.InspectBot(user, id) is { } bot ? Results.Ok(bot) : Results.NotFound()
        );
        api.MapGet(
            "/population/corporations/{id:int}",
            async (ClaimsPrincipal user, AdministrationOperations operations, int id) =>
                await operations.InspectBotCorporation(user, id) is { } corporation ? Results.Ok(corporation) : Results.NotFound()
        );
        api.MapGet(
            "/population/alliances/{id:int}",
            async (ClaimsPrincipal user, AdministrationOperations operations, int id) =>
                await operations.InspectBotAlliance(user, id) is { } alliance ? Results.Ok(alliance) : Results.NotFound()
        );
        api.MapGet(
            "/population/corporations/{id:int}/name",
            (ClaimsPrincipal user, AdministrationOperations operations, int id) => operations.PreviewCorporationName(user, id)
        );
        api.MapGet(
            "/population/corporations/{id:int}/roster",
            (ClaimsPrincipal user, AdministrationOperations operations, int id) => operations.CorporationRoster(user, id)
        );
        api.MapPost(
            "/population/corporations/name",
            async (
                ClaimsPrincipal user,
                AdministrationOperations operations,
                Eden.World.Capsuleers.CapsuleerCorporationNamePreview preview
            ) => await operations.ApplyCorporationName(user, preview) ? Results.NoContent() : Results.Conflict()
        );
        api.MapGet("/mods", (ClaimsPrincipal user, AdministrationOperations operations) => operations.Mods(user));
        api.MapPost(
            "/mods/install",
            (AdminModInstall request, ClaimsPrincipal user, AdministrationOperations operations) => operations.InstallMod(user, request)
        );
        api.MapPost(
            "/mods/select",
            (AdminModSelection request, ClaimsPrincipal user, AdministrationOperations operations) => operations.SelectMod(user, request)
        );
        api.MapPost(
            "/mods/build",
            (AdminModBuild request, ClaimsPrincipal user, AdministrationOperations operations) => operations.BuildMods(user, request)
        );
        api.MapGet("/configuration", (ClaimsPrincipal user, AdministrationOperations operations) => operations.Read(user));
        api.MapGet(
            "/revisions",
            (ClaimsPrincipal user, AdministrationOperations operations, int skip = 0) => operations.History(user, skip)
        );
        api.MapGet(
            "/revisions/{id:long}",
            (long id, ClaimsPrincipal user, AdministrationOperations operations) => operations.Revision(user, id)
        );
        api.MapGet(
            "/export/{id:long}",
            async (long id, ClaimsPrincipal user, AdministrationOperations operations) =>
                Results.File(
                    JsonSerializer.SerializeToUtf8Bytes((await operations.Revision(user, id)).Draft, JsonSerializerOptions.Web),
                    "application/json",
                    $"eden-configuration-{id}.json"
                )
        );
        api.MapPost(
            "/validate",
            (WorldConfigurationDraft draft, ClaimsPrincipal user, AdministrationOperations operations) => operations.Validate(user, draft)
        );
        api.MapPost(
            "/revisions",
            (AdminSaveRequest request, ClaimsPrincipal user, AdministrationOperations operations) => operations.Save(user, request)
        );
        api.MapPost(
            "/restore",
            (AdminRestoreRequest request, ClaimsPrincipal user, AdministrationOperations operations) => operations.Restore(user, request)
        );
        api.MapPost(
            "/import",
            (AdminImportRequest request, ClaimsPrincipal user, AdministrationOperations operations) =>
                operations.Import(user, request.Generation, request.Document)
        );
        api.MapGet(
            "/compare",
            (long left, long right, ClaimsPrincipal user, AdministrationOperations operations) => operations.Compare(user, left, right)
        );
        api.MapGet("/datasets", (ClaimsPrincipal user, AdministrationOperations operations) => operations.Datasets(user));
        api.MapGet(
            "/catalog",
            (
                ClaimsPrincipal user,
                AdministrationOperations operations,
                string dataset,
                string? after = null,
                int limit = 50,
                string? search = null,
                string? key = null
            ) => operations.Page(user, dataset, after, limit, search, key)
        );
    }

    private static void MapServerNotices(RouteGroupBuilder api)
    {
        api.MapPost(
            "/server-notices",
            (HttpContext context, ServerNoticePublication request, IServerNoticeAdministration notices) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                try
                {
                    var notice = notices.Publish(request, context.User.Identity!.Name!);
                    return Results.Created($"/api/admin/server-notices/{notice.Id}", notice);
                }
                catch (InvalidDataException error)
                {
                    return Results.BadRequest(new { error = error.Message });
                }
            }
        );
        api.MapGet(
            "/server-notices/{id:long}",
            (HttpContext context, long id, IServerNoticeAdministration notices) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return notices.Read(id) is { } notice ? Results.Ok(notice) : Results.NotFound();
            }
        );
    }

    private static bool AllowedRequest(HttpContext context, Uri? httpsOrigin)
    {
        var request = context.Request;
        if (httpsOrigin is not null)
        {
            if (!MatchesOrigin(request, httpsOrigin))
            {
                return false;
            }
        }
        else
        {
            string host = request.Host.Host;
            bool localHost =
                host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
            if (!localHost || context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote))
            {
                return false;
            }
        }
        return !request.Headers.TryGetValue("Origin", out var origin)
            || ParseOrigin(origin.ToString()) is { } uri && MatchesOrigin(request, uri);
    }

    private static Uri? ParseOrigin(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.IsWellFormedOriginalString()
        && uri.Scheme is "http" or "https"
        && uri.UserInfo.Length == 0
        && uri.AbsolutePath == "/"
        && uri.Query.Length == 0
        && uri.Fragment.Length == 0
            ? uri
            : null;

    private static bool MatchesOrigin(HttpRequest request, Uri origin)
    {
        var host = HostString.FromUriComponent(origin);
        return origin.Scheme == request.Scheme
            && (request.Host.Port is { } port ? port == origin.Port : origin.IsDefaultPort)
            && host.Host.Equals(request.Host.Host, StringComparison.OrdinalIgnoreCase);
    }
}
