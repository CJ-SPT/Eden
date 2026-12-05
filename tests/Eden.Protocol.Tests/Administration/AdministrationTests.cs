using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Eden.Data.Catalog;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Skills;
using Eden.Server.Administration;
using Eden.Server.Launcher;
using Eden.World.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Eden.Protocol.Tests.Administration;

public sealed partial class AdministrationTests
{
    [Fact]
    public async Task CustomPolicyControlsRenderAndSaveExportAndCompareDisabledValues()
    {
        await using var fixture = await Fixture.Start();
        await fixture.SignIn();
        string html = WebUtility.HtmlDecode(await fixture.Client.GetStringAsync("/"));
        foreach (
            string label in new[]
            {
                "Empire LP-store datacores",
                "Simulated market history",
                "Regional hub supply",
                "Beginner market supply",
                "Grant civilian starting equipment to new pilots",
                "Enable player bots",
            }
        )
        {
            Assert.Contains(label, html);
        }
        var state = (await fixture.Client.GetFromJsonAsync<ConfigurationState>("/api/admin/configuration"))!;
        var settings = state.Active.Draft.Settings with
        {
            Economy = state.Active.Draft.Settings.Economy with
            {
                EmpireLpDatacores = false,
                SimulatedMarketHistory = false,
                RegionalHubSupply = false,
                BeginnerMarketSupply = false,
            },
            Progression = state.Active.Draft.Settings.Progression with { GrantStartingEquipment = false },
            Capsuleers = state.Active.Draft.Settings.Capsuleers with { Enabled = false },
        };
        using var saved = await fixture.Client.PostAsJsonAsync(
            "/api/admin/revisions",
            new AdminSaveRequest(state.Generation, state.Active.Draft with { Settings = settings })
        );
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var pending = (await saved.Content.ReadFromJsonAsync<ConfigurationState>())!;
        Assert.Equal(settings, pending.Pending!.Draft.Settings);
        Assert.True(pending.Active.Draft.Settings.Economy.EmpireLpDatacores);
        var exported = await fixture.Client.GetFromJsonAsync<WorldConfigurationDraft>($"/api/admin/export/{pending.Pending.Id}");
        Assert.Equal(settings, exported!.Settings);
        var changes = await fixture.Client.GetFromJsonAsync<RevisionDifference[]>("/api/admin/compare?left=1&right=2");
        foreach (
            string label in new[]
            {
                "Empire LP-store datacores",
                "Simulated market history",
                "Regional hub supply",
                "Beginner market supply",
                "Starting equipment for new pilots",
                "Player bots",
            }
        )
        {
            Assert.Contains(changes!, change => change.Field == label && change.Before == "On" && change.After == "Off");
        }
    }

    [Fact]
    public async Task WorldSettingsPageRendersAllActivityTabsAndTheSharedRestartSaveBar()
    {
        await using var fixture = await Fixture.Start();
        await fixture.SignIn();
        string html = WebUtility.HtmlDecode(await fixture.Client.GetStringAsync("/"));
        foreach (
            string label in new[]
            {
                "Gathering",
                "Rewards",
                "Progression",
                "Fitting",
                "Industry",
                "Economy & market",
                "NPCs & exploration",
                "Player bots",
                "Advanced",
            }
        )
        {
            Assert.Contains(label, html);
        }
        Assert.Contains("Help for Renewal hour (UTC)", html);
        Assert.Contains("Save for restart", html);
        Assert.Contains("Discard unsaved changes", html);
        Assert.Contains("Changed values", html);
        Assert.Contains("Original, active and pending values", html);
        Assert.Contains("Active settings", html);
        Assert.Contains("aria-pressed=\"true\"", html);
        Assert.Contains("Reset Ore mining yield to 1×", html);
        Assert.Contains("Reset Ship CPU output to 1×", html);
        Assert.Contains("Reset Ship power grid output to 1×", html);
        Assert.Contains("Reset Rig calibration to 1×", html);
        Assert.Contains("Reset Drone bandwidth to 1×", html);
        Assert.Contains("Reset Mining skill points to 1\u00d7", html);
        Assert.Contains("Reference ISK per SP", html);
        Assert.Contains("Base SP rate (% of gross bounty)", html);
        Assert.Contains("Reset to 400 ISK", html);
        Assert.Contains("Active now: 2,500 SP", html);
        Assert.Contains("Reset Skill training speed to 1×", html);
        Assert.Contains("Pause and resume to apply it to ongoing training", html);
    }

    [Fact]
    public async Task PopulationControlsRenderAndSavePendingValuesThroughTheAuthenticatedEditor()
    {
        await using var fixture = await Fixture.Start();
        await fixture.SignIn();
        string html = WebUtility.HtmlDecode(await fixture.Client.GetStringAsync("/?section=player-bots"));
        Assert.Contains("aria-pressed=\"true\" aria-controls=\"settings-PlayerBots\"", html);
        Assert.Contains("Enable player bots", html);
        Assert.Contains("Simulated mining fleets", html);
        Assert.Contains("Station traffic density (×)", html);
        Assert.Contains("Visitors per watched gate", html);
        Assert.Contains("Regional conflicts", html);
        Assert.Contains("Regional operations per group", html);
        Assert.Contains("reuses them when slots reopen", html);
        Assert.Contains("Ambient traffic", html);
        Assert.Contains("Explore data and relic sites", html);
        Assert.Contains("Salvage NPC wrecks", html);
        var state = (await fixture.Client.GetFromJsonAsync<ConfigurationState>("/api/admin/configuration"))!;
        var policy = new CapsuleerPopulationPolicy(false, false, false, 0.5m, 2)
        {
            RegionalConflicts = false,
            RegionalOperationsPerGroup = 3,
            Exploration = false,
            WreckSalvage = false,
        };
        Assert.Equal(policy, SettingsForm.From(new() { Capsuleers = policy }).Build().Capsuleers);
        var draft = state.Active.Draft with { Settings = state.Active.Draft.Settings with { Capsuleers = policy } };
        using var saved = await fixture.Client.PostAsJsonAsync("/api/admin/revisions", new AdminSaveRequest(state.Generation, draft));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var pending = (await saved.Content.ReadFromJsonAsync<ConfigurationState>())!;
        Assert.Equal(new(), pending.Active.Draft.Settings.Capsuleers);
        Assert.Equal(policy, pending.Pending!.Draft.Settings.Capsuleers);
        using var export = await fixture.Client.GetAsync($"/api/admin/export/{pending.Pending.Id}");
        Assert.Equal(policy, (await export.Content.ReadFromJsonAsync<WorldConfigurationDraft>())!.Settings.Capsuleers);
        var differences = await fixture.Client.GetFromJsonAsync<RevisionDifference[]>("/api/admin/compare?left=1&right=2");
        Assert.Contains(differences!, c => c.Field == "Station traffic density");
        Assert.Contains(differences!, c => c.Field == "Explore data and relic sites" && c.After == "Off");
        Assert.Contains(differences!, c => c.Field == "Salvage NPC wrecks" && c.After == "Off");
        using var invalid = await fixture.Client.PostAsJsonAsync(
            "/api/admin/validate",
            draft with
            {
                Settings = draft.Settings with { Capsuleers = policy with { GateVisitors = 17 } },
            }
        );
        Assert.False((await invalid.Content.ReadFromJsonAsync<AdminValidationResult>())!.Valid);
        using var unknownSystem = await fixture.Client.PostAsJsonAsync(
            "/api/admin/validate",
            draft with
            {
                Settings = draft.Settings with
                {
                    Capsuleers = policy with { SystemAccess = policy.SystemAccess.Add(1, CapsuleerRegionAccess.TransitOnly) },
                },
            }
        );
        Assert.False((await unknownSystem.Content.ReadFromJsonAsync<AdminValidationResult>())!.Valid);
        using var unknownRosterLocation = await fixture.Client.PostAsJsonAsync(
            "/api/admin/validate",
            draft with
            {
                Settings = draft.Settings with
                {
                    Capsuleers = policy with { RegionRosterOverrides = policy.RegionRosterOverrides.Add(1, new(TrafficMultiplier: 1)) },
                },
            }
        );
        Assert.Contains(
            "Bot region roster overrides require region IDs from the installed catalog.",
            (await unknownRosterLocation.Content.ReadFromJsonAsync<AdminValidationResult>())!.Messages
        );
    }

    [Fact]
    public async Task ProgressionControlsSaveExportAndComparePendingRates()
    {
        await using var fixture = await Fixture.Start();
        await fixture.SignIn();
        var state = (await fixture.Client.GetFromJsonAsync<ConfigurationState>("/api/admin/configuration"))!;
        var policy = state.Active.Draft.Settings.Progression with
        {
            MiningSkillPointMultiplier = 2.5m,
            KillSkillPointPercent = 1.25m,
            MiningIskPerSkillPoint = 125.5m,
            TrainingSpeedMultiplier = 10,
        };
        var draft = state.Active.Draft with { Settings = state.Active.Draft.Settings with { Progression = policy } };
        using var saved = await fixture.Client.PostAsJsonAsync("/api/admin/revisions", new AdminSaveRequest(state.Generation, draft));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var pending = (await saved.Content.ReadFromJsonAsync<ConfigurationState>())!;
        Assert.Equal(1, pending.Active.Draft.Settings.Progression.MiningSkillPointMultiplier);
        Assert.Equal(1, pending.Active.Draft.Settings.Progression.TrainingSpeedMultiplier);
        Assert.Equal(policy, pending.Pending!.Draft.Settings.Progression);
        using var export = await fixture.Client.GetAsync($"/api/admin/export/{pending.Pending.Id}");
        Assert.Equal(policy, (await export.Content.ReadFromJsonAsync<WorldConfigurationDraft>())!.Settings.Progression);
        var differences = await fixture.Client.GetFromJsonAsync<RevisionDifference[]>("/api/admin/compare?left=1&right=2");
        Assert.Contains(differences!, c => c.Field == "Mining skill points" && c.After == "2.5\u00d7");
        Assert.Contains(differences!, c => c.Field == "NPC kill base SP rate (%)" && c.After == "1.25");
        Assert.Contains(differences!, c => c.Field == "Mining reference ISK per SP" && c.After == "125.5");
        Assert.Contains(differences!, c => c.Field == "Skill training speed" && c.After == "10×");
        using var invalid = await fixture.Client.PostAsJsonAsync(
            "/api/admin/validate",
            draft with
            {
                Settings = draft.Settings with { Progression = policy with { TrainingSpeedMultiplier = 0 } },
            }
        );
        Assert.False((await invalid.Content.ReadFromJsonAsync<AdminValidationResult>())!.Valid);
    }

    private const string Password = "local administrator password";

    private sealed class Fixture : IAsyncDisposable
    {
        internal TestWorld World { get; }
        internal AdministratorAccounts Accounts { get; }
        internal WebApplication App { get; }
        internal HttpClient Client { get; }

        internal Fixture(
            bool liveWorld,
            string? publicOrigin = null,
            string? certificatePath = null,
            HttpClientHandler? handler = null,
            LauncherOptions? launcher = null
        )
        {
            World = new(liveWorld: liveWorld, launcher: launcher);
            Accounts = new(World.Path);
            Accounts.SetPassword("Corey", Password);
            App = AdministrationHost.Create(World.Services, World.Path, 0, publicOrigin, IPAddress.Any, certificatePath);
            handler ??= new();
            handler.AllowAutoRedirect = false;
            Client = new(handler);
        }

        internal static async Task<Fixture> Start(bool liveWorld = false, string? culture = null, LauncherOptions? launcher = null)
        {
            Fixture fixture = new(liveWorld, launcher: launcher);
            if (culture is not null)
            {
                fixture.App.UseRequestLocalization(
                    new RequestLocalizationOptions()
                        .SetDefaultCulture(culture)
                        .AddSupportedCultures(culture)
                        .AddSupportedUICultures(culture)
                );
            }
            await fixture.App.StartAsync();
            fixture.Client.BaseAddress = new Uri(Assert.Single(fixture.App.Urls));
            return fixture;
        }

        internal async Task SignIn()
        {
            string page = await Client.GetStringAsync("/login");
            string token = WebUtility.HtmlDecode(
                Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value
            );
            Assert.NotEmpty(token);
            using var reply = await Client.PostAsync(
                "/session/login",
                new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["name"] = "Corey",
                        ["password"] = Password,
                        ["__RequestVerificationToken"] = token,
                    }
                )
            );
            Assert.Equal(HttpStatusCode.Redirect, reply.StatusCode);
            Assert.Equal("/", reply.Headers.Location!.OriginalString);
            var csrf = await Client.GetFromJsonAsync<JsonElement>("/api/admin/antiforgery");
            Client.DefaultRequestHeaders.Add(AdministrationHost.CsrfHeader, csrf.GetProperty("token").GetString());
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            World.Dispose();
        }
    }

    [Fact]
    public async Task AdministrationLogsCircuitFailuresWithoutEnablingRoutineFrameworkMessages()
    {
        await using var fixture = await Fixture.Start();
        var logs = fixture.App.Services.GetRequiredService<ILoggerFactory>();
        var circuit = logs.CreateLogger("Microsoft.AspNetCore.Components.Server.Circuits.CircuitHost");
        Assert.True(circuit.IsEnabled(LogLevel.Warning));
        Assert.True(circuit.IsEnabled(LogLevel.Error));
        Assert.False(circuit.IsEnabled(LogLevel.Information));
        Assert.False(logs.CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics").IsEnabled(LogLevel.Warning));
    }

    [Fact]
    public async Task AuthenticationProtectsEveryOperationAndRequiresLocalHostAndAntiforgery()
    {
        await using var fixture = await Fixture.Start();
        using var unauthenticated = await fixture.Client.GetAsync("/api/admin/configuration");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var noToken = await fixture.Client.PostAsync(
            "/session/login",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["name"] = "Corey", ["password"] = Password })
        );
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        using var externalHost = new HttpRequestMessage(HttpMethod.Get, "/login");
        externalHost.Headers.Host = "outside.example";
        using var denied = await fixture.Client.SendAsync(externalHost);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await fixture.SignIn();
        using var script = await fixture.Client.GetAsync("/_framework/blazor.web.js");
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
        Assert.Contains("javascript", script.Content.Headers.ContentType?.MediaType ?? "missing content type");
        Assert.True((await script.Content.ReadAsByteArrayAsync()).Length > 1000);
        string html = await fixture.Client.GetStringAsync("/");
        Assert.Contains("World settings", html);
        Assert.Contains("Original, active and pending values", html);
        using var crossOrigin = new HttpRequestMessage(HttpMethod.Get, "/api/admin/configuration");
        crossOrigin.Headers.Add("Origin", "https://outside.example");
        using var blocked = await fixture.Client.SendAsync(crossOrigin);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        fixture.Client.DefaultRequestHeaders.Remove(AdministrationHost.CsrfHeader);
        var state = await fixture.Client.GetFromJsonAsync<ConfigurationState>("/api/admin/configuration");
        using var noSaveToken = await fixture.Client.PostAsJsonAsync(
            "/api/admin/revisions",
            new AdminSaveRequest(state!.Generation, state.Active.Draft)
        );
        Assert.Equal(HttpStatusCode.BadRequest, noSaveToken.StatusCode);
    }

    [Fact]
    public async Task ModManagementRequiresCurrentAdministratorAndAntiforgeryAndRemovesWebSkillAuthoring()
    {
        await using var fixture = await Fixture.Start();
        using var denied = await fixture.Client.GetAsync("/api/admin/mods");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        await fixture.SignIn();
        string html = await fixture.Client.GetStringAsync("/mods");
        Assert.Contains("Eden Modding SDK", html);
        Assert.Contains("Build selected mod set", html);
        Assert.DoesNotContain("href=\"/skills\"", html);
        using var oldApi = await fixture.Client.GetAsync("/api/admin/skills");
        Assert.Equal(HttpStatusCode.NotFound, oldApi.StatusCode);
        fixture.Client.DefaultRequestHeaders.Remove(AdministrationHost.CsrfHeader);
        using var noToken = await fixture.Client.PostAsJsonAsync(
            "/api/admin/mods/select",
            new AdminModSelection(new string('A', 64), false)
        );
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        await fixture.SignIn();
        using var selected = await fixture.Client.PostAsJsonAsync(
            "/api/admin/mods/select",
            new AdminModSelection(new string('A', 64), false)
        );
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        var principal = fixture.Accounts.Authenticate("Corey", Password)!;
        using var scope = fixture.App.Services.CreateScope();
        var operations = scope.ServiceProvider.GetRequiredService<AdministrationOperations>();
        fixture.Accounts.SetPassword("Corey", "rotated administrator password");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Mods(principal));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.BuildMods(principal, new("unused")));
    }

    [Fact]
    public async Task PopulationRequiresAdministratorAndReportsSavedCoverageWithoutAdvancingJobs()
    {
        await using var fixture = await Fixture.Start();
        using var denied = await fixture.Client.GetAsync("/api/admin/population");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var pageDenied = await fixture.Client.GetAsync("/population");
        Assert.Equal(HttpStatusCode.Redirect, pageDenied.StatusCode);
        await fixture.SignIn();
        var population = fixture.World.Services.GetRequiredService<ICapsuleerPopulation>();
        var scheduler = fixture.World.Services.GetRequiredService<ICapsuleerScheduler>();
        var before = scheduler.Jobs().ToArray();
        var snapshot = (await fixture.Client.GetFromJsonAsync<AdminPopulationSnapshot>("/api/admin/population"))!;
        Assert.Equal(population.Summary(), snapshot.Population);
        Assert.Equal(population.Systems().Count, snapshot.Systems.Count);
        Assert.Equal(before, scheduler.Jobs());
        string html = await fixture.Client.GetStringAsync("/population");
        Assert.Contains("Autonomous population", html);
        Assert.Contains("Regional conflicts", html);
        Assert.Contains("No regional operations have been established yet", html);
        Assert.Empty(snapshot.RegionalConflicts);
        Assert.Contains("href=\"/population\"", html);
        Assert.Contains("href=\"/?section=player-bots\">Edit bot settings</a>", html);
        Assert.Contains("Active population settings", html);
        Assert.Contains("<th>Station traffic</th><th>Mining crew cap</th>", html);
        Assert.Contains("Data and relic exploration: On", html);
        Assert.Contains("Prepare bots in unvisited systems: On", html);
        Assert.Contains("Saved pilots", html);
        Assert.DoesNotContain("Recent system returns", html);
        Assert.DoesNotContain("Forgone remote seconds on return", html);
        Assert.Contains("Paused pilots", html);
        Assert.Contains("Enabled pilots", html);
        Assert.Contains("Scheduled pilots", html);
        Assert.Contains("Pilots in watched systems", html);
        Assert.Contains("Prepared systems", html);
        Assert.Contains("Refresh population", html);
        Assert.DoesNotContain("One miner and hauler per supported system", html);
        Assert.Equal(snapshot.Population.Agents, snapshot.Population.EnabledAgents + snapshot.Population.PausedAgents);
        Assert.True(snapshot.Systems.Count(system => system.CurrentPolicy) == snapshot.Population.PreparedSystems);
    }

    [Fact]
    public async Task PerformanceRequiresAdministratorAndServesLiveProcessDiagnosticsInDarkEditor()
    {
        await using var fixture = await Fixture.Start();
        using var denied = await fixture.Client.GetAsync("/api/admin/performance");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var pageDenied = await fixture.Client.GetAsync("/performance");
        Assert.Equal(HttpStatusCode.Redirect, pageDenied.StatusCode);
        await fixture.SignIn();
        fixture
            .World.Services.GetRequiredService<ICapsuleerUpdateDiagnostics>()
            .RecordUpdate(new(TimeSpan.FromMilliseconds(15), TimeSpan.FromMilliseconds(4)));
        using var response = await fixture.Client.GetAsync("/api/admin/performance");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var snapshot = (await response.Content.ReadFromJsonAsync<ServerPerformanceSnapshot>())!;
        Assert.True(snapshot.Resources.WorkingSetBytes > 0);
        Assert.True(snapshot.Resources.ProcessorCount > 0);
        Assert.True(snapshot.Resources.Uptime > TimeSpan.Zero);
        Assert.True(snapshot.Resources.ProcessThreads > 0);
        Assert.Equal(0, snapshot.ActiveSessions);
        Assert.Equal(Eden.Infrastructure.Diagnostics.SessionFrameMonitor.HistoryLength, snapshot.FrameHistory.Length);
        Assert.All(snapshot.FrameHistory, interval => Assert.Equal(0, interval.Count));
        Assert.False(snapshot.ResidentWorld);
        Assert.Null(snapshot.LastCheckpoint);
        Assert.Equal(TimeSpan.FromMilliseconds(11), snapshot.Capsuleers!.Runtime.LastSimulation);
        string html = await fixture.Client.GetStringAsync("/performance");
        Assert.Contains("Server performance", html);
        Assert.Contains("Memory in RAM", html);
        Assert.Contains("Estimated .NET heap usage.", html);
        Assert.Contains("Session frame latency", html);
        Assert.Contains("No completed pilot frames", html);
        Assert.Contains("<dt>Managed allocation rate</dt>", html);
        Assert.Contains("including short-lived objects whose memory can be reused after collection", html);
        Assert.Contains("Last traffic maintenance pass", html);
        Assert.Contains("Saved communities / pilots", html);
        Assert.Contains("Scheduled pilots", html);
        Assert.Contains("Occupied systems", html);
        Assert.DoesNotContain("Oldest remote update age", html);
        Assert.DoesNotContain("Background budget overruns", html);
        Assert.DoesNotContain("Remote time forgone on return", html);
        Assert.DoesNotContain("Observed / background systems", html);
        Assert.Contains("Simulation and preparation", html);
        Assert.Contains("Scene and Local updates", html);
        Assert.Contains("color-scheme: dark", html);
        Assert.Contains("--background: #0d141e", html);
        Assert.Contains("href=\"/performance\"", html);
        foreach (string page in new[] { "/", "/catalog", "/revisions", "/login" })
        {
            Assert.Contains("color-scheme: dark", await fixture.Client.GetStringAsync(page));
        }
    }

    [Fact]
    public async Task BrowsingValidationSavingComparisonAndRestoreRetainPendingRestart()
    {
        await using var fixture = await Fixture.Start();
        await fixture.SignIn();
        var datasets = await fixture.Client.GetFromJsonAsync<CatalogDatasetDescriptor[]>("/api/admin/datasets");
        Assert.Equal(442, datasets!.Length);
        var page = await fixture.Client.GetFromJsonAsync<CatalogBrowsePage>("/api/admin/catalog?dataset=client/types&limit=1");
        Assert.Single(page!.Rows);
        Assert.NotNull(page.NextCursor);
        using var invalidPage = await fixture.Client.GetAsync("/api/admin/catalog?dataset=client/types&limit=501");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);
        var state = await fixture.Client.GetFromJsonAsync<ConfigurationState>("/api/admin/configuration");
        var draft = state!.Active.Draft with { Settings = state.Active.Draft.Settings with { Resources = new(false, 7) } };
        string unknownField = JsonSerializer
            .Serialize(new AdminSaveRequest(state.Generation, draft), JsonSerializerOptions.Web)
            .Insert(1, "\"volume\":12,");
        using var nativeField = await fixture.Client.PostAsync(
            "/api/admin/revisions",
            new StringContent(unknownField, Encoding.UTF8, "application/json")
        );
        Assert.Equal(HttpStatusCode.BadRequest, nativeField.StatusCode);
        using var invalid = await fixture.Client.PostAsJsonAsync(
            "/api/admin/validate",
            draft with
            {
                Settings = draft.Settings with { Resources = new(false, 99) },
            }
        );
        Assert.False((await invalid.Content.ReadFromJsonAsync<AdminValidationResult>())!.Valid);
        using var saved = await fixture.Client.PostAsJsonAsync("/api/admin/revisions", new AdminSaveRequest(state.Generation, draft));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var pending = (await saved.Content.ReadFromJsonAsync<ConfigurationState>())!;
        Assert.Equal(state.Active.Id, pending.Active.Id);
        Assert.NotNull(pending.Pending);
        string html = await fixture.Client.GetStringAsync("/");
        Assert.Contains("pending restart", html);
        Assert.Contains("Revision 2", html);
        var differences = await fixture.Client.GetFromJsonAsync<RevisionDifference[]>("/api/admin/compare?left=1&right=2");
        Assert.Contains(differences!, difference => difference.Field == "Belt renewal");
        using var stale = await fixture.Client.PostAsJsonAsync("/api/admin/revisions", new AdminSaveRequest(state.Generation, draft));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var restored = await fixture.Client.PostAsJsonAsync(
            "/api/admin/restore",
            new AdminRestoreRequest(pending.Generation, state.Active.Id)
        );
        var restore = (await restored.Content.ReadFromJsonAsync<ConfigurationState>())!;
        Assert.Equal(3, restore.Pending!.Id);
        Assert.Equal(1, restore.Active.Id);
        using var export = await fixture.Client.GetAsync("/api/admin/export/1");
        Assert.Equal("attachment", export.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(1, (await export.Content.ReadFromJsonAsync<WorldConfigurationDraft>())!.FormatVersion);
    }

    [Fact]
    public async Task PasswordRotationRevokesHttpAndCircuitOperationsAndGameAccountsHaveNoAccess()
    {
        await using var fixture = await Fixture.Start();
        await fixture.SignIn();
        var principal = fixture.Accounts.Authenticate("Corey", Password)!;
        using var scope = fixture.App.Services.CreateScope();
        var operations = scope.ServiceProvider.GetRequiredService<AdministrationOperations>();
        var gameAccount = new ClaimsPrincipal(
            new ClaimsIdentity([new(ClaimTypes.Name, "Corey"), new(ClaimTypes.Role, "Administrator")], "game")
        );
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Read(gameAccount));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Performance(gameAccount));
        fixture.Accounts.SetPassword("Corey", "replacement administrator password");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Read(principal));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => operations.Performance(principal));
        using var revoked = await fixture.Client.GetAsync("/api/admin/configuration");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        using var performanceRevoked = await fixture.Client.GetAsync("/api/admin/performance");
        Assert.Equal(HttpStatusCode.Unauthorized, performanceRevoked.StatusCode);
        Assert.Null(fixture.Accounts.Authenticate("Corey", Password));
    }
}
