using System.Globalization;
using System.Security.Claims;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Infrastructure.Diagnostics;
using Eden.Server.Administration;
using Eden.Server.Administration.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Eden.Protocol.Tests.Administration;

public sealed partial class AdministrationTests
{
    [AdministrationBrowserFact]
    public async Task LiveSettingsStayInteractiveInFirefoxAndChromium()
    {
        var cases = new[]
        {
            ("firefox", "localhost", "fr-FR"),
            ("chromium", "127.0.0.1", "en-US"),
            ("firefox", "localhost", "en-ZA"),
            ("chromium", "localhost", "en-ZA"),
        };
        foreach (var (browser, host, culture) in cases)
        {
            await using var fixture = await Fixture.Start(liveWorld: true, culture: culture);
            var frames = fixture.World.Services.GetRequiredService<SessionFrameMonitor>();
            frames.Record(TimeSpan.FromMilliseconds(4), TimeSpan.FromMilliseconds(1));
            frames.Record(TimeSpan.FromMilliseconds(12), TimeSpan.FromMilliseconds(3));
            System.Diagnostics.ProcessStartInfo start = new("python")
            {
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add(
                Path.Combine(AppContext.BaseDirectory, "administration-browser-tests", "Test-AdministrationInteractivity.py")
            );
            start.ArgumentList.Add(new UriBuilder(fixture.Client.BaseAddress!) { Host = host }.Uri.ToString());
            start.ArgumentList.Add(browser);
            start.ArgumentList.Add(culture);
            start.ArgumentList.Add(CultureInfo.GetCultureInfo(culture).NumberFormat.NumberDecimalSeparator);
            using var process = System.Diagnostics.Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(90));
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            Assert.True(process.ExitCode == 0, $"{browser} at {host} ({culture}): {await output}{await errors}");
            var state = fixture.World.Services.GetRequiredService<IWorldConfiguration>().Read();
            Assert.Equal(1, state.Active.Id);
            Assert.Equal(3, state.Pending!.Id);
            Assert.Equal(3, state.Pending.Draft.Settings.Rewards.BountyMultiplier);
            Assert.Equal(new NavigationPolicy(0, 2, 1.25m), state.Pending.Draft.Settings.Navigation);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsSaveUpdatesStatusAndKeepsControlsInteractiveAcrossRepeatedSaves(bool liveWorld)
    {
        await using var fixture = await Fixture.Start(liveWorld);
        using var scope = fixture.App.Services.CreateScope();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(scope.ServiceProvider.GetRequiredService<AdministrationOperations>())
            .AddSingleton<AuthenticationStateProvider>(new AdministratorAuthentication(fixture.Accounts.Authenticate("Corey", Password)!))
            .BuildServiceProvider();
        await using InteractionRenderer renderer = new(services);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Mount<SettingsPage>();
            await renderer.Change(nameof(SettingsForm.OreYieldMultiplier), "2");
            Assert.Contains("Mining hold capacity", renderer.Text);
            await renderer.Change(nameof(SettingsForm.GeneralMiningHoldMultiplier), "2.5");
            await renderer.Change(nameof(SettingsForm.IceHoldMultiplier), "0.5");
            await renderer.Change(nameof(SettingsForm.GasHoldMultiplier), "3");
            await renderer.Click("Progression");
            await renderer.Change(nameof(SettingsForm.TrainingSpeedMultiplier), "2.5");
            Assert.Contains("60 minutes of training becomes 24 minutes of training", renderer.Text);
            await renderer.Click("Player bots");
            await renderer.Change(nameof(SettingsForm.BotExploration), false);
            await renderer.Change(nameof(SettingsForm.ActivePilotCap), "250");
            await renderer.Change(nameof(SettingsForm.PrepareUnvisitedSystems), false);
            await renderer.Change(nameof(SettingsForm.RunBotsWithoutPlayers), false);
            await renderer.Change(nameof(SettingsForm.TradeGoodsFreight), false);
            await renderer.Change(nameof(SettingsForm.AutomaticRecruitment), false);
            await renderer.Change(nameof(SettingsForm.AutomaticAlliances), false);
            await renderer.Change(nameof(SettingsForm.NewSovereigntyClaims), false);
            await renderer.Change(nameof(SettingsForm.EarnedPvpShips), true);
            await renderer.Change(nameof(SettingsForm.RatDamageReductionPercent), "40");
            await renderer.ChangeSelection("bot-region", "10000002");
            await renderer.ChangeSelection("bot-region-access", nameof(CapsuleerRegionAccess.TransitOnly));
            await renderer.ChangeSelection("bot-system", "30000142");
            await renderer.ChangeSelection("bot-system-access", nameof(CapsuleerRegionAccess.WorkAndTransit));
            Assert.Contains("The Forge", renderer.Text);
            Assert.Contains("System overrides", renderer.Text);
            await renderer.Click("Advanced");
            Assert.Contains("Disk-backed world", renderer.Text);
            await renderer.ChangeSelection("disk-backed-world", "true");
            Assert.Contains("Unsaved changes", renderer.Text);
            Assert.False(renderer.Button("Save for restart").Disabled);
            await renderer.Submit();
            Assert.Contains("Revision 2 saved · pending restart.", renderer.Text);
            Assert.True(renderer.Button("Save for restart").Disabled);
            var config = fixture.World.Services.GetRequiredService<IWorldConfiguration>();
            var saved = config.Read();
            Assert.Null(saved.Active.Draft.Settings.Simulation.DiskBackedWorld);
            Assert.True(saved.Pending!.Draft.Settings.Simulation.DiskBackedWorld);
            Assert.Equal(2, saved.Pending!.Draft.Settings.Resources.OreYieldMultiplier);
            Assert.Equal(new MiningHoldPolicy(2.5m, .5m, 3), saved.Pending.Draft.Settings.MiningHolds);
            Assert.Equal(new MiningHoldPolicy(), saved.Active.Draft.Settings.MiningHolds);
            Assert.Equal(2.5m, saved.Pending.Draft.Settings.Progression.TrainingSpeedMultiplier);
            Assert.Equal(1, saved.Active.Draft.Settings.Progression.TrainingSpeedMultiplier);
            Assert.False(saved.Pending.Draft.Settings.Capsuleers.Exploration);
            Assert.True(saved.Pending.Draft.Settings.Capsuleers.WreckSalvage);
            Assert.True(saved.Active.Draft.Settings.Capsuleers.Exploration);
            Assert.Equal(0, saved.Active.Draft.Settings.Capsuleers.ActivePilotCap);
            Assert.Equal(250, saved.Pending.Draft.Settings.Capsuleers.ActivePilotCap);
            Assert.Equal(CapsuleerRegionAccess.TransitOnly, saved.Pending.Draft.Settings.Capsuleers.RegionAccess[10000002]);
            Assert.Equal(CapsuleerRegionAccess.WorkAndTransit, saved.Pending.Draft.Settings.Capsuleers.SystemAccess[30000142]);
            var botPolicy = saved.Pending.Draft.Settings.Capsuleers;
            Assert.False(botPolicy.PrepareUnvisitedSystems);
            Assert.False(botPolicy.RunWithoutPlayers);
            Assert.False(botPolicy.TradeGoodsFreight);
            Assert.False(botPolicy.AutomaticRecruitment);
            Assert.False(botPolicy.AutomaticAlliances);
            Assert.False(botPolicy.NewSovereigntyClaims);
            Assert.True(botPolicy.EarnedPvpShips);
            Assert.Equal(40, botPolicy.RatDamageReductionPercent);
            Assert.Equal(25, saved.Active.Draft.Settings.Capsuleers.RatDamageReductionPercent);
            Assert.False(saved.Active.Draft.Settings.Capsuleers.EarnedPvpShips);
            await renderer.ChangeSelection("disk-backed-world", "false");
            await renderer.ChangeSelection("bot-region", "10000002");
            await renderer.ChangeSelection("bot-system", "30000142");
            await renderer.ChangeSelection("bot-system-access", "");
            await renderer.Change(nameof(SettingsForm.BotWreckSalvage), false);
            await renderer.Click("Rewards");
            await renderer.Change(nameof(SettingsForm.BountyMultiplier), "3");
            await renderer.Click("Fitting");
            await renderer.Change(nameof(SettingsForm.ShipCpuMultiplier), "1.25");
            await renderer.Change(nameof(SettingsForm.ShipPowerGridMultiplier), "1.5");
            await renderer.Change(nameof(SettingsForm.ShipCalibrationMultiplier), "2");
            await renderer.Change(nameof(SettingsForm.ShipDroneBandwidthMultiplier), "0.5");
            Assert.Contains("Ship power grid output", renderer.Text);
            await renderer.Submit();
            Assert.Contains("Revision 3 saved · pending restart.", renderer.Text);
            var updated = config.Read();
            Assert.False(updated.Pending!.Draft.Settings.Simulation.DiskBackedWorld);
            Assert.Equal(new MiningHoldPolicy(2.5m, .5m, 3), updated.Pending!.Draft.Settings.MiningHolds);
            Assert.False(updated.Pending.Draft.Settings.Capsuleers.Exploration);
            Assert.False(updated.Pending.Draft.Settings.Capsuleers.WreckSalvage);
            Assert.Empty(updated.Pending.Draft.Settings.Capsuleers.SystemAccess);
            Assert.Equal(CapsuleerRegionAccess.TransitOnly, updated.Pending.Draft.Settings.Capsuleers.RegionAccess[10000002]);
            Assert.Equal(new ShipFittingPolicy(1.25m, 1.5m, 2, .5m), updated.Pending.Draft.Settings.ShipFitting);
            Assert.Equal(new ShipFittingPolicy(), updated.Active.Draft.Settings.ShipFitting);
            Assert.True(updated.Active.Draft.Settings.Capsuleers.WreckSalvage);
            await renderer.Click("Gathering");
            await renderer.Click("Reset to 1×");
            Assert.False(renderer.Button("Save for restart").Disabled);
            await renderer.Click("Discard unsaved changes");
            Assert.Contains("Unsaved changes discarded.", renderer.Text);
            Assert.Equal("2", renderer.Input(nameof(SettingsForm.OreYieldMultiplier)).Attributes["value"]);
            await renderer.Click("Validate draft");
            Assert.Contains("Draft validation passed.", renderer.Text);
            await renderer.Click("Advanced");
            await renderer.ChangeSelection("disk-backed-world", "");
            Assert.False(renderer.Button("Save for restart").Disabled);
            await renderer.Submit();
            Assert.Contains("Revision 4 saved · pending restart.", renderer.Text);
            Assert.Null(config.Read().Pending!.Draft.Settings.Simulation.DiskBackedWorld);
        });
    }

    [Fact]
    public async Task ChangingOnlyBotRatDamageReductionEnablesSaveAndReportsRevisionChange()
    {
        await using var fixture = await Fixture.Start();
        using var scope = fixture.App.Services.CreateScope();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(scope.ServiceProvider.GetRequiredService<AdministrationOperations>())
            .AddSingleton<AuthenticationStateProvider>(new AdministratorAuthentication(fixture.Accounts.Authenticate("Corey", Password)!))
            .BuildServiceProvider();
        await using InteractionRenderer renderer = new(services);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Mount<SettingsPage>();
            await renderer.Click("Player bots");
            Assert.True(renderer.Button("Save for restart").Disabled);
            await renderer.Change(nameof(SettingsForm.RatDamageReductionPercent), "40");
            Assert.Contains("Unsaved changes", renderer.Text);
            Assert.False(renderer.Button("Save for restart").Disabled);
            await renderer.Submit();
            Assert.Contains("Revision 2 saved · pending restart.", renderer.Text);
            Assert.True(renderer.Button("Save for restart").Disabled);

            var state = fixture.World.Services.GetRequiredService<IWorldConfiguration>().Read();
            var pending = state.Pending!;
            Assert.Equal(25, state.Active.Draft.Settings.Capsuleers.RatDamageReductionPercent);
            Assert.Equal(40, pending.Draft.Settings.Capsuleers.RatDamageReductionPercent);
            Assert.Contains(new("Rat damage reduction (%)", "25", "40"), ConfigurationDisplay.Compare(state.Active.Draft, pending.Draft));
        });
    }

    [Fact]
    public async Task BotRosterOverridesStageAndClearEachFieldIndependently()
    {
        const int region = 10000002;
        const int system = 30000142;
        const string regionTraffic = "bot-region-traffic-multiplier";
        const string regionMining = "bot-region-mining-crew-size";
        const string systemTraffic = "bot-system-traffic-multiplier";
        const string systemMining = "bot-system-mining-crew-size";

        await using var fixture = await Fixture.Start(liveWorld: true);
        using var scope = fixture.App.Services.CreateScope();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(scope.ServiceProvider.GetRequiredService<AdministrationOperations>())
            .AddSingleton<AuthenticationStateProvider>(new AdministratorAuthentication(fixture.Accounts.Authenticate("Corey", Password)!))
            .BuildServiceProvider();
        var config = fixture.World.Services.GetRequiredService<IWorldConfiguration>();
        await using InteractionRenderer renderer = new(services);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Mount<SettingsPage>();
            await renderer.Click("Player bots");
            await SelectSystem();
            Assert.True(renderer.Button("Save for restart").Disabled);

            await renderer.Change(regionTraffic, "1.75");
            await renderer.Change(regionMining, "2");
            Assert.Contains($"Blank uses {1.75m:G29}× from the region rule.", renderer.Text);
            Assert.Contains("Blank uses 2 from the region rule.", renderer.Text);
            await renderer.Change(systemTraffic, "0");
            await renderer.Change(systemMining, "1");
            Assert.False(renderer.Button("Save for restart").Disabled);
            Assert.Null(config.Read().Pending);
            await renderer.Submit();
            Assert.Contains("Revision 2 saved · pending restart.", renderer.Text);
            Assert.True(renderer.Button("Save for restart").Disabled);

            var staged = config.Read();
            var active = staged.Active.Draft.Settings.Capsuleers;
            var pending = staged.Pending!.Draft.Settings.Capsuleers;
            Assert.Empty(active.RegionRosterOverrides);
            Assert.Empty(active.SystemRosterOverrides);
            var regionOverride = Assert.Single(pending.RegionRosterOverrides);
            Assert.Equal(region, regionOverride.Key);
            Assert.Equal(new(1.75m, 2), regionOverride.Value);
            Assert.Equal(new(0m, 1), pending.SystemRosterOverrides[system]);
            var running = fixture.World.Services.GetRequiredService<IWorldTuning>().Settings.Capsuleers;
            Assert.Empty(running.RegionRosterOverrides);
            Assert.Empty(running.SystemRosterOverrides);

            var changes = ConfigurationDisplay.Compare(staged.Active.Draft, staged.Pending.Draft);
            Assert.Contains(changes, change => change.Field == "Region population overrides");
            Assert.Contains(changes, change => change.Field == "System population overrides");

            await SelectSystem();
            Assert.Equal("0", renderer.Input(systemTraffic).Attributes["value"]);
            Assert.Equal("1", renderer.Input(systemMining).Attributes["value"]);
            await renderer.Change(systemTraffic, "");
            await renderer.Submit();
            Assert.Contains("Revision 3 saved · pending restart.", renderer.Text);
            pending = config.Read().Pending!.Draft.Settings.Capsuleers;
            Assert.Equal(new(null, 1), pending.SystemRosterOverrides[system]);
            Assert.Equal(new(1.75m, 2), pending.RegionRosterOverrides[region]);

            await SelectSystem();
            await renderer.Change(systemMining, "");
            await renderer.Submit();
            Assert.Contains("Revision 4 saved · pending restart.", renderer.Text);
            pending = config.Read().Pending!.Draft.Settings.Capsuleers;
            Assert.Empty(pending.SystemRosterOverrides);
            Assert.Equal(new(1.75m, 2), pending.RegionRosterOverrides[region]);
        });

        async Task SelectSystem()
        {
            await renderer.ChangeSelection("bot-region", region.ToString(CultureInfo.InvariantCulture));
            await renderer.ChangeSelection("bot-system", system.ToString(CultureInfo.InvariantCulture));
        }
    }

    [Theory]
    [InlineData(nameof(SettingsForm.BotTravelLocalLayoverSeconds), "Local layover (seconds)", "120", "20")]
    [InlineData(nameof(SettingsForm.MiningCrewSize), "Dedicated miners per system", "3", "2")]
    [InlineData(nameof(SettingsForm.BotPveMaximumBelts), "Belts per sortie", "3", "1")]
    [InlineData(nameof(SettingsForm.BotPatrolSoloPatrolSeconds), "Solo patrol time (seconds)", "600", "240")]
    [InlineData(nameof(SettingsForm.BotCombatGangFormationPercent), "Gang formation chance (%)", "Use ordinary roam chance", "25")]
    [InlineData(nameof(SettingsForm.BotRegionalOperationMaximumJumps), "Regional offense and escort radius (jumps)", "3", "2")]
    [InlineData(nameof(SettingsForm.BotIndustryMaximumProductionRuns), "Demand manufacturing runs per job", "5", "2")]
    [InlineData(nameof(SettingsForm.BotCareerPvpFitReviewSeconds), "Dedicated PvP fit review (seconds)", "300", "60")]
    [InlineData(nameof(SettingsForm.BotCareerReplacementOrderDays), "Replacement market order duration", "7", "3")]
    [InlineData(nameof(SettingsForm.BotOrganizationRecruitmentJumps), "Recruitment search radius (jumps)", "7", "4")]
    [InlineData(nameof(SettingsForm.BotOrganizationSovereigntySupplyMaximumJumps), "Sovereignty supply radius (jumps)", "3", "2")]
    public async Task AStandaloneBotRoutineEditStagesAndReportsThePendingChange(string field, string label, string previous, string entered)
    {
        await using var fixture = await Fixture.Start();
        using var scope = fixture.App.Services.CreateScope();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(scope.ServiceProvider.GetRequiredService<AdministrationOperations>())
            .AddSingleton<AuthenticationStateProvider>(new AdministratorAuthentication(fixture.Accounts.Authenticate("Corey", Password)!))
            .BuildServiceProvider();
        await using InteractionRenderer renderer = new(services);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Mount<SettingsPage>();
            await renderer.Click("Player bots");
            Assert.True(renderer.Button("Save for restart").Disabled);
            await renderer.Change(field, entered);
            Assert.Contains("Unsaved changes", renderer.Text);
            Assert.False(renderer.Button("Save for restart").Disabled);
            await renderer.Submit();
            Assert.Contains("Revision 2 saved · pending restart.", renderer.Text);

            var state = fixture.World.Services.GetRequiredService<IWorldConfiguration>().Read();
            var active = state.Active.Draft;
            var baseline = active with { Settings = SettingsForm.From(active.Settings).Build() };
            var change = Assert.Single(ConfigurationDisplay.Compare(baseline, state.Pending!.Draft));
            Assert.Equal(new(label, previous, entered), change);
        });
    }

    [Fact]
    public async Task ProgressionBaseRatesAndPresetsUpdatePreviewsValidateAndSaveForRestart()
    {
        await using var fixture = await Fixture.Start(liveWorld: true);
        using var scope = fixture.App.Services.CreateScope();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(scope.ServiceProvider.GetRequiredService<AdministrationOperations>())
            .AddSingleton<AuthenticationStateProvider>(new AdministratorAuthentication(fixture.Accounts.Authenticate("Corey", Password)!))
            .BuildServiceProvider();
        await using InteractionRenderer renderer = new(services);
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.Mount<SettingsPage>();
            await renderer.Click("Progression");
            await renderer.Change(nameof(SettingsForm.KillSkillPointPercent), "1");
            await renderer.Change(nameof(SettingsForm.MiningIskPerSkillPoint), "100");
            await renderer.Change(nameof(SettingsForm.KillSkillPointMultiplier), "20");
            await renderer.Change(nameof(SettingsForm.MiningSkillPointMultiplier), "20");
            await renderer.Click("Edit bounty in Rewards");
            await renderer.Change(nameof(SettingsForm.BountyMultiplier), "10");
            await renderer.Change(nameof(SettingsForm.BountyTickSeconds), "45");
            await renderer.Click("Progression");
            await renderer.Click("Edit yields in Gathering");
            await renderer.Change(nameof(SettingsForm.OreYieldMultiplier), "10");
            await renderer.Click("Progression");
            Assert.Contains("2,000,000", renderer.Text);
            Assert.Contains("200× combined multipliers", renderer.Text);
            Assert.Contains("Active now: 2,500 SP", renderer.Text);
            Assert.Contains("Unsaved changes", renderer.Text);
            await renderer.Click("Off");
            Assert.Equal("0", renderer.Input(nameof(SettingsForm.KillSkillPointMultiplier)).Attributes["value"]);
            await renderer.Click("20×");
            await renderer.Change(nameof(SettingsForm.KillSkillPointPercent), "101");
            await renderer.Change(nameof(SettingsForm.MiningIskPerSkillPoint), "0");
            await renderer.Submit();
            Assert.Contains("Review the validation messages", renderer.Text);
            Assert.Null(fixture.World.Services.GetRequiredService<IWorldConfiguration>().Read().Pending);
            await renderer.Click("Reset to 0.25%");
            await renderer.Click("Reset to 400 ISK");
            Assert.Equal("0.25", renderer.Input(nameof(SettingsForm.KillSkillPointPercent)).Attributes["value"]);
            Assert.Equal("400", renderer.Input(nameof(SettingsForm.MiningIskPerSkillPoint)).Attributes["value"]);
            await renderer.Change(nameof(SettingsForm.KillSkillPointPercent), "1");
            await renderer.Change(nameof(SettingsForm.MiningIskPerSkillPoint), "100");
            await renderer.Submit();
            Assert.Contains("Revision 2 saved · pending restart.", renderer.Text);
            var state = fixture.World.Services.GetRequiredService<IWorldConfiguration>().Read();
            Assert.Equal(0.25m, state.Active.Draft.Settings.Progression.KillSkillPointPercent);
            Assert.Equal(400, state.Active.Draft.Settings.Progression.MiningIskPerSkillPoint);
            Assert.Equal(1200, state.Active.Draft.Settings.Rewards.BountyTickSeconds);
            Assert.Equal(45, state.Pending!.Draft.Settings.Rewards.BountyTickSeconds);
            Assert.Equal(1, state.Pending!.Draft.Settings.Progression.KillSkillPointPercent);
            Assert.Equal(100, state.Pending.Draft.Settings.Progression.MiningIskPerSkillPoint);
            Assert.True(renderer.Button("Save for restart").Disabled);
            await renderer.Change(nameof(SettingsForm.MiningIskPerSkillPoint), "50");
            await renderer.Click("Discard unsaved changes");
            Assert.Equal("100", renderer.Input(nameof(SettingsForm.MiningIskPerSkillPoint)).Attributes["value"]);
        });
    }

    private sealed class AdministratorAuthentication(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(user));
    }

    private sealed class AdministrationBrowserFactAttribute : FactAttribute
    {
        public AdministrationBrowserFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("EDEN_TEST_ADMIN_BROWSER") != "1")
            {
                Skip = "Set EDEN_TEST_ADMIN_BROWSER=1 with Python Playwright, Firefox and Chromium installed.";
            }
        }
    }

    // Exercise Blazor's real event dispatch and render lifecycle without a browser or an extra test framework.
#pragma warning disable BL0006
    private sealed class InteractionRenderer(IServiceProvider services) : Renderer(services, services.GetRequiredService<ILoggerFactory>())
    {
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();
        private int Root;
        private readonly List<Exception> Errors = [];
        internal string Text => ReadText(GetCurrentRenderTreeFrames(Root));

        internal async Task Mount<T>()
            where T : IComponent
        {
            Root = AssignRootComponentId(InstantiateComponent(typeof(T)));
            await RenderRootComponentAsync(Root);
            Assert.Empty(Errors);
        }

        protected override void HandleException(Exception exception) => Errors.Add(exception);

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        internal Element Button(string text) => Elements(Root).First(element => element.Name == "button" && element.Text == text);

        internal Element Input(string property) =>
            Elements(Root)
                .Single(element =>
                    (element.Name is "input" or "select")
                    && element.Attributes.GetValueOrDefault("name") is string name
                    && (name == property || name.EndsWith("." + property, StringComparison.Ordinal))
                );

        internal Task Click(string text) => Dispatch(Button(text), "onclick", new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        internal Task Change(string property, object value) => Dispatch(Input(property), "onchange", new ChangeEventArgs { Value = value });

        internal Task ChangeSelection(string name, string value) =>
            Dispatch(
                Elements(Root).Single(element => element.Name == "select" && Equals(element.Attributes.GetValueOrDefault("name"), name)),
                "onchange",
                new ChangeEventArgs { Value = value }
            );

        internal Task Submit() => Dispatch(Elements(Root).Single(element => element.Name == "form"), "onsubmit", EventArgs.Empty);

        private async Task Dispatch(Element element, string eventName, EventArgs args)
        {
            await DispatchEventAsync(element.Events[eventName], null, args);
            Assert.Empty(Errors);
        }

        private IEnumerable<Element> Elements(int componentId)
        {
            var frames = GetCurrentRenderTreeFrames(componentId);
            for (int index = 0; index < frames.Count; index++)
            {
                var frame = frames.Array[index];
                if (frame.FrameType == RenderTreeFrameType.Component)
                {
                    foreach (var element in Elements(frame.ComponentId))
                    {
                        yield return element;
                    }
                    index += frame.ComponentSubtreeLength - 1;
                }
                else if (frame.FrameType == RenderTreeFrameType.Element)
                {
                    Dictionary<string, object?> attributes = [];
                    Dictionary<string, ulong> events = [];
                    for (int attributeIndex = index + 1; attributeIndex < frames.Count; attributeIndex++)
                    {
                        var attribute = frames.Array[attributeIndex];
                        if (attribute.FrameType != RenderTreeFrameType.Attribute)
                        {
                            break;
                        }
                        attributes[attribute.AttributeName] = attribute.AttributeValue;
                        events[attribute.AttributeName] = attribute.AttributeEventHandlerId;
                    }
                    yield return new(
                        frame.ElementName,
                        attributes,
                        events,
                        ReadText(frames, index + 1, index + frame.ElementSubtreeLength)
                    );
                }
            }
        }

        private string ReadText(ArrayRange<RenderTreeFrame> frames, int start = 0, int? end = null)
        {
            System.Text.StringBuilder text = new();
            for (int index = start; index < (end ?? frames.Count); index++)
            {
                var frame = frames.Array[index];
                if (frame.FrameType == RenderTreeFrameType.Component)
                {
                    text.Append(ReadText(GetCurrentRenderTreeFrames(frame.ComponentId)));
                    index += frame.ComponentSubtreeLength - 1;
                }
                else if (frame.FrameType == RenderTreeFrameType.Text)
                {
                    text.Append(frame.TextContent);
                }
                else if (frame.FrameType == RenderTreeFrameType.Markup)
                {
                    text.Append(frame.MarkupContent);
                }
            }
            return text.ToString();
        }

        internal sealed record Element(string Name, Dictionary<string, object?> Attributes, Dictionary<string, ulong> Events, string Text)
        {
            internal bool Disabled => Attributes.GetValueOrDefault("disabled") is true;
        }
    }
#pragma warning restore BL0006
}
