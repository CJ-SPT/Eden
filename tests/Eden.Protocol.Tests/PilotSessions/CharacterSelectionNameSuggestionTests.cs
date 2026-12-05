using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CharacterSelectionNameSuggestionTests
{
    private const long AgentIdBase = 3_000_000;
    private const int BloodlineCaldari = 4;
    private const int FactionCaldariState = 500001;
    private const int CorporationCaldari = 1000166;

    private static void EnsureCorporation(CatalogDbContext catalog, int corporation, int? faction = null)
    {
        catalog.Add(
            new SourceRecord
            {
                Dataset = "client/npccorporations",
                Key = corporation.ToString(CultureInfo.InvariantCulture),
                Data = faction is null ? "{}" : $"{{\"factionID\":{faction}}}",
            }
        );
    }

    private static void AddNpcCharacter(
        CatalogDbContext catalog,
        long id,
        string name,
        int gender,
        int bloodline,
        int corporation
    )
    {
        long nameId = id + 1_000_000;
        catalog.Add(
            new SourceRecord
            {
                Dataset = "client/npccharacters",
                Key = id.ToString(CultureInfo.InvariantCulture),
                Data = JsonSerializer.Serialize(
                    new
                    {
                        deleted = 0,
                        nameID = nameId,
                        corporationID = corporation,
                        agent = new
                        {
                            agentType = (int)AgentType.Basic,
                            agentLevel = 3,
                            agentDivisionID = 22,
                            agentLocateCharacter = 1,
                        },
                        startDate = "2003-05-04 00:32:00",
                        gender = gender,
                        raceID = 1,
                        bloodlineID = bloodline,
                        schoolID = 19,
                        ancestryID = 11,
                        description = "Pinned NPC biography",
                    }
                ),
            }
        );
        catalog.Add(
            new SourceRecord
            {
                Dataset = "sde/npcCharacters",
                Key = id.ToString(CultureInfo.InvariantCulture),
                Data = JsonSerializer.Serialize(new { name = new { en = name } }),
            }
        );
        catalog.Add(
            new SourceRecord
            {
                Dataset = "client/localization_fsd_en-us",
                Key = nameId.ToString(CultureInfo.InvariantCulture),
                Data = JsonSerializer.Serialize(new { text = name, language = "en-us" }),
            }
        );
    }

    private sealed class Fixture : IDisposable
    {
        public TestWorld Db { get; } = new();
        public IServiceScope Scope { get; }
        public PilotCallContext Context { get; }
        public PilotCallRouter Router => Scope.ServiceProvider.GetRequiredService<PilotCallRouter>();

        public Fixture()
        {
            Scope = Db.Services.CreateScope();
            var pilot = Db.Store.FindPilot(1000001)!;
            Context = new(
                1000001,
                pilot.Account,
                [pilot],
                p => new(Db.Store, p, TimeProvider.System, new(), Db.Objects),
                42,
                SignedSettings.Empty
            );
        }

        public PilotCallResult Call(string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            Router.Call(Context, "charUnboundMgr", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        public void Dispose()
        {
            Context.Dispose();
            Scope.Dispose();
            Db.Dispose();
        }
    }

    [Fact]
    public void GetSuggestedNamesReturnsListOfStrings()
    {
        using var fixture = new Fixture();
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 2, "John Smith", 1, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 3, "Jana Doe", 0, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        var result = fixture.Call("GetSuggestedNames", [4L, 0L, 500001L, 5L]);
        var reply = Assert.IsType<PilotCallResult.Success>(result);
        var blueList = Assert.IsType<List<object?>>(reply.Reply.ToBlue());
        Assert.NotEmpty(blueList);
        Assert.All(blueList, item => Assert.IsType<string>(item));
    }

    [Fact]
    public void GetSuggestedNamesRejectsTooFewArguments()
    {
        using var fixture = new Fixture();
        var result = fixture.Call("GetSuggestedNames", [4L]);
        Assert.IsType<PilotCallResult.UnsupportedCall>(result);
    }

    [Fact]
    public void GetSuggestedNamesRejectsWrongTypes()
    {
        using var fixture = new Fixture();
        var result = fixture.Call("GetSuggestedNames", ["not_a_long", 0L]);
        Assert.IsType<PilotCallResult.UnsupportedCall>(result);
    }

    [Fact]
    public void GetSuggestedNamesReturnsUniqueNames()
    {
        using var fixture = new Fixture();
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 2, "John Smith", 0, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        var result = fixture.Call("GetSuggestedNames", [4L, 0L, 500001L, 10L]);
        var reply = Assert.IsType<PilotCallResult.Success>(result);
        var blueList = Assert.IsType<List<object?>>(reply.Reply.ToBlue());
        var names = blueList.Cast<string>().ToList();
        Assert.Equal(names.Distinct(StringComparer.OrdinalIgnoreCase).Count(), names.Count);
    }

    [Fact]
    public void GetSuggestedNamesRespectsCountLimit()
    {
        using var fixture = new Fixture();
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            var testNames = new[] { ("John", "Smith"), ("Jane", "Doe"), ("Bob", "Wilson"), ("Alice", "Brown"), ("Charlie", "Davis") };
            for (int i = 0; i < testNames.Length; i++)
            {
                var (first, last) = testNames[i];
                AddNpcCharacter(catalog, AgentIdBase + i, $"{first} {last}", i % 2, BloodlineCaldari, CorporationCaldari);
            }
            catalog.SaveChanges();
        }

        var result = fixture.Call("GetSuggestedNames", [4L, 0L, 500001L, 3L]);
        var reply = Assert.IsType<PilotCallResult.Success>(result);
        var blueList = Assert.IsType<List<object?>>(reply.Reply.ToBlue());
        Assert.Equal(3, blueList.Count);
    }

    [Fact]
    public void GetValidRandomNameStillWorksAsFallback()
    {
        using var fixture = new Fixture();
        var result = fixture.Call("GetValidRandomName", []);
        var reply = Assert.IsType<PilotCallResult.Success>(result);
        Assert.IsType<string>(reply.Reply.ToBlue());
    }

    [Fact]
    public void GetValidRandomNameWithBloodlineReturnsSuggestions()
    {
        using var fixture = new Fixture();
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 2, "John Smith", 1, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 3, "Jana Doe", 0, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        // The compiled client calls GetValidRandomName(2) where 2 is the chosen bloodlineID.
        var result = fixture.Call("GetValidRandomName", [BloodlineCaldari]);
        var reply = Assert.IsType<PilotCallResult.Success>(result);
        var name = Assert.IsType<string>(reply.Reply.ToBlue());
        Assert.False(string.IsNullOrWhiteSpace(name));
        // Suggestion must not match existing NPC names.
        Assert.DoesNotContain(name, new[] { "Jane Calder", "John Smith", "Jana Doe" }, StringComparer.OrdinalIgnoreCase);
    }
}
