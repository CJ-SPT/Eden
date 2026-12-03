using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Chat;

public sealed class PlayerAbuseReportTests
{
    private const long Account = 1000001;
    private const long Reporter = 90000001;
    private const long Target = 90000002;

    [Fact]
    public async Task NativeReportsAuthenticateRateLimitAndExpireAcrossCheckpoints()
    {
        TestClock clock = new(new DateTimeOffset(2030, 3, 2, 8, 0, 0, TimeSpan.Zero));
        using TestWorld db = new(clock: clock, simulationObjects: false);
        var directory = db.Services.GetRequiredService<WorldDatabase>();
        var inbox = db.Services.GetRequiredService<IPlayerAbuseReportInbox>();
        var store = db.Services.GetRequiredService<IPlayerAbuseReports>();
        PlayerAbuseReport[] firstPage;
        var ordinary = new (string Method, PlayerAbuseKind Kind)[]
        {
            ("report_exploit_abuse", PlayerAbuseKind.ExploitAbuse),
            ("report_gambling", PlayerAbuseKind.Gambling),
            ("report_inappropriate_character_name", PlayerAbuseKind.InappropriateCharacterName),
            ("report_macro_use", PlayerAbuseKind.MacroUse),
            ("report_offensive_mail", PlayerAbuseKind.OffensiveMail),
            ("report_other", PlayerAbuseKind.Other),
            ("report_questionable_transaction", PlayerAbuseKind.QuestionableTransaction),
        };

        using (LiveWorld live = new(directory, clock, combatObjects: false))
        using (CourierServiceTests.Client client = new(db, clock, Account))
        {
            Assert.Same(PilotCallResult.Unsupported, client.Call("ReportBot", [Target], "userSvc"));
            client.Refresh();
            Assert.IsType<PilotCallResult.Failure>(client.Call("ReportBot", [Reporter], "userSvc"));
            Assert.IsType<PilotCallResult.Failure>(client.Call("ReportBot", [42L], "userSvc"));
            Assert.IsType<PilotCallResult.Failure>(client.Call("ReportBot", [Target], "userSvc", new() { ["reporter"] = Target }));
            Assert.IsType<PilotCallResult.Failure>(client.Call("report_offensive_mail", [Target, new string('x', 2049)], "ingamereport"));
            Assert.Throws<InvalidDataException>(() => store.File(1000002, Reporter, new(Target, PlayerAbuseKind.Botting, "")));
            Assert.Empty(inbox.Read(null).Reports);

            Assert.True(Reply(client.Call("ReportBot", [Target], "userSvc")));
            Assert.True(Reply(client.Call("ReportBot", [Target], "userSvc")));
            Assert.Single(inbox.Read(null).Reports);
            List<object?> chat = ["latest line", "earlier line"];
            Assert.True(Reply(client.Call("ReportISKSpammer", [Target, new object?[] { "solarsystemid2", 30000142L }, chat], "userSvc")));
            const string finalLine = "A newer unreconciled line";
            Assert.Same(
                PilotCallResult.None,
                client.Call(
                    "report_inappropriate_language",
                    [Target, "Context", "2030-03-02", "Local", new string('x', 9000) + finalLine],
                    "ingamereport"
                )
            );
            for (int index = 0; index < 2; index++)
            {
                Assert.Same(PilotCallResult.None, client.Call(ordinary[index].Method, [Target, "Fixture comments"], "ingamereport"));
            }
            Assert.IsType<PilotCallResult.Failure>(client.Call(ordinary[2].Method, [Target, "Fixture comments"], "ingamereport"));
            Assert.Same(PilotCallResult.Unsupported, client.Call("GetReports", [], "ingamereport"));
            Assert.Empty(client.Context.Notifications);

            firstPage = inbox.Read(null).Reports.ToArray();
            Assert.Equal(PlayerAbuseReportRules.MaximumReportsPerWindow, firstPage.Length);
            Assert.All(
                firstPage,
                row =>
                {
                    Assert.Equal(Account, row.ReporterAccountId);
                    Assert.Equal(Reporter, row.ReporterPilotId);
                    Assert.Equal(Target, row.Submission.TargetPilotId);
                    Assert.Equal(clock.Now, row.SubmittedAt);
                }
            );
            var spam = Assert.Single(firstPage, row => row.Submission.Kind == PlayerAbuseKind.IskSpam).Submission.Evidence!;
            Assert.Equal(new PlayerAbuseEvidence("solarsystemid2:30000142", null, "latest line\nearlier line"), spam);
            var language = Assert
                .Single(firstPage, row => row.Submission.Kind == PlayerAbuseKind.InappropriateLanguage)
                .Submission.Evidence!;
            Assert.Equal("Local", language.ChatChannel);
            Assert.Equal("2030-03-02", language.ChatTime);
            Assert.EndsWith(finalLine, language.ChatContent);
            Assert.Equal(PlayerAbuseReportRules.MaximumEvidence, language.ChatContent.Length);
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(directory, clock, combatObjects: false))
        using (CourierServiceTests.Client client = new(db, clock, Account))
        {
            client.Refresh();
            Assert.Equal(firstPage, inbox.Read(null).Reports);
            Assert.IsType<PilotCallResult.Failure>(client.Call(ordinary[2].Method, [Target, "Fixture comments"], "ingamereport"));
            clock.AdvanceWallTime(TimeSpan.FromTicks(PlayerAbuseReportRules.Window));
            foreach (var (method, kind) in ordinary.Skip(2))
            {
                Assert.Same(PilotCallResult.None, client.Call(method, [Target, "Fixture comments"], "ingamereport"));
                Assert.Equal(kind, inbox.Read(null).Reports[0].Submission.Kind);
            }
            Assert.Equal(10, inbox.Read(null).Reports.Count);

            clock.AdvanceWallTime(TimeSpan.FromTicks(PlayerAbuseReportRules.Retention));
            Assert.Empty(inbox.Read(null).Reports);
            inbox.PruneExpired();
            await reopened.FlushAsync();
        }
        using WorldDbContext saved = new(db.Path);
        Assert.Empty(saved.Set<SavedPlayerAbuseReport>());

        static bool Reply(PilotCallResult result) =>
            Assert.IsType<bool>(BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply)));
    }
}
