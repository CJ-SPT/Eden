using Eden.Gameplay.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.Persistence;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CharacterSearchTests
{
    [Theory]
    [InlineData(CharacterSearchMatch.PartialTerms, "eden pil", "Eden Pilot", true)]
    [InlineData(CharacterSearchMatch.PartialTerms, "pi", "Eden Pilot", false)]
    [InlineData(CharacterSearchMatch.PartialTerms, "pilot", "Eden Pilot", true)]
    [InlineData(CharacterSearchMatch.ExactTerms, "pilot eden", "Eden Pilot", true)]
    [InlineData(CharacterSearchMatch.ExactTerms, "pil", "Eden Pilot", false)]
    [InlineData(CharacterSearchMatch.ExactPhrase, "eden pilot", "Eden Pilot", true)]
    [InlineData(CharacterSearchMatch.ExactPhrase, "den", "Eden Pilot", false)]
    [InlineData(CharacterSearchMatch.ExactPhrase, "pilot", "Eden Pilot", true)]
    [InlineData(CharacterSearchMatch.ExactPhrase, "pilot eden", "Eden Pilot", false)]
    [InlineData(CharacterSearchMatch.ExactName, "Eden Pilot", "eden pilot", true)]
    [InlineData(CharacterSearchMatch.ExactName, "pilot", "Eden Pilot", false)]
    [InlineData(CharacterSearchMatch.ExactPhrase, "学習", "Ada 学習 Pilot", true)]
    public void NativeMatchingModesRespectTermsOrderBoundariesAndUnicode(
        CharacterSearchMatch match,
        string query,
        string name,
        bool result
    ) => Assert.Equal(result, CharacterSearchRules.Matches(query, name, match));

    [Fact]
    public void NativeRecipientSearchReturnsResolvableLocalIdsInGroupedAndFlatForms()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock);
        using CourierServiceTests.Client client = new(db, clock, 1000001);
        object?[] args = [new BlueUnicode("Eden Wing"), new List<object?> { 2L }];
        Assert.Same(PilotCallResult.Unsupported, client.Call("QuickQuery", args, "search"));
        client.Refresh();
        var ids = Assert.IsType<List<object?>>(
            Reply(
                client.Call(
                    "QuickQuery",
                    args,
                    "search",
                    new()
                    {
                        ["exact"] = 2L,
                        ["hideNPC"] = 1L,
                        ["onlyAltName"] = false,
                    }
                )
            )
        );
        Assert.Equal(MailTestData.Recipient, Assert.Single(ids));
        var grouped = Assert.IsType<Dictionary<long, object?>>(
            Reply(client.Call("Query", ["Eden", new List<object?> { 2L }], "search", new() { ["exact"] = 2L }))
        );
        Assert.Equal(new List<object?> { MailTestData.Sender, MailTestData.Recipient }, Assert.IsType<List<object?>>(grouped[2]));
        Assert.Empty(Assert.IsType<List<object?>>(Reply(client.Call("QuickQuery", args, "search", new() { ["onlyAltName"] = true }))));
        Assert.Empty(
            Assert.IsType<Dictionary<string, object?>>(Reply(client.Call("Query", ["missing", new List<object?> { 2L }], "search")))
        );
    }

    [Fact]
    public void InvalidSearchShapesCategoriesModesAndKeywordsReject()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock);
        using CourierServiceTests.Client client = new(db, clock, 1000001);
        client.Refresh();
        foreach (
            var args in new object?[][]
            {
                ["", new List<object?> { 2L }],
                [new string('a', 100), new List<object?> { 2L }],
                ["Eden", new List<object?> { 14L }],
                ["Eden", new List<object?> { 2L, 2L }],
                ["Eden"],
            }
        )
        {
            Assert.IsType<PilotCallResult.Failure>(client.Call("QuickQuery", args, "search"));
        }
        Assert.Empty(
            Assert.IsType<List<object?>>(Reply(client.Call("QuickQuery", [new string('a', 99), new List<object?> { 2L }], "search")))
        );
        Assert.IsType<PilotCallResult.Failure>(
            client.Call("Query", ["Eden", new List<object?> { 2L }], "search", new() { ["exact"] = 4L })
        );
        Assert.IsType<PilotCallResult.Failure>(
            client.Call("Query", ["Eden", new List<object?> { 2L }], "search", new() { ["ownerID"] = 1L })
        );
    }

    [Fact]
    public void NativeCorporateInviteAndWalletRecipientLookupsReturnEligibleOwners()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock, liveWorld: true);
        var setup = AllianceSocialTests.Admit(db, clock);
        using CourierServiceTests.Client client = new(db, clock, 1000001);
        const string Lookup = "lookupSvc";
        const string FindCharacter = "LookupEvePlayerCharacters";
        const string FindRecipient = "LookupNoneNPCAccountOwners";
        object?[] pilotQuery = [new BlueUnicode("Eden Wing"), 0L];
        Assert.Same(PilotCallResult.Unsupported, client.Call(FindCharacter, pilotQuery, Lookup));
        client.Refresh();

        var pilot = Assert.Single(Rows(FindCharacter, pilotQuery));
        Assert.Equal(MailTestData.Recipient, pilot["characterID"]);
        Assert.Equal("Eden Wing", pilot["characterName"]);
        Assert.Equal((long)setup.Member, pilot["corporationID"]);
        Assert.Equal((long)setup.Alliance, pilot["allianceID"]);
        Assert.Equal(
            BlueMarshal.Encode(Reply(client.Call(FindCharacter, pilotQuery, Lookup))),
            BlueMarshal.Encode(Reply(client.Call("LookupCharacters", pilotQuery, Lookup)))
        );
        Assert.Empty(Rows(FindCharacter, ["Applicant Corporation", 3L]));

        Assert.Equal(MailTestData.Recipient, Assert.Single(Rows(FindRecipient, pilotQuery))["ownerID"]);
        var corporation = Assert.Single(Rows(FindRecipient, ["Applicant Corporation", 3L]));
        Assert.Equal((long)setup.Member, corporation["ownerID"]);
        Assert.Equal(2L, corporation["groupID"]);
        Assert.Empty(Rows(FindRecipient, ["Eden Alliance", 3L]));
        Assert.Equal((long)setup.Alliance, Assert.Single(Rows("LookupPCOwners", ["Eden Alliance", 3L]))["ownerID"]);
        Assert.IsType<PilotCallResult.Failure>(client.Call(FindCharacter, ["Eden Wing", 4L], Lookup));
        Assert.IsType<PilotCallResult.Failure>(client.Call(FindRecipient, ["Eden Wing", 0L], Lookup, new() { ["invalid"] = true }));

        IEnumerable<Dictionary<string, object?>> Rows(string method, object?[] args) =>
            Assert
                .IsType<List<object?>>(Reply(client.Call(method, args, Lookup)))
                .Select(row => BlueRead.Fields(Assert.IsType<BlueInstance>(row).State));
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
