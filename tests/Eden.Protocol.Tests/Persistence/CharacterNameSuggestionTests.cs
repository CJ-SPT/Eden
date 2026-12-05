using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eden.Protocol.Tests.Persistence;

public sealed class CharacterNameSuggestionTests
{
    private const long AgentIdBase = 3_000_000;
    private const int BloodlineCaldari = 4;
    private const int BloodlineGallente = 5;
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

    [Fact]
    public void SuggestsNamesMatchingBloodlineFactionAndGender()
    {
        using TestWorld world = new();
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 2, "John Smith", 1, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 3, "Jana Doe", 0, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        var suggestion = world.Services.GetRequiredService<CharacterNameSuggestion>();
        var names = suggestion.SuggestNames(BloodlineCaldari, 0, FactionCaldariState, 10);

        Assert.NotEmpty(names);
        foreach (var name in names)
        {
            Assert.Matches(@"^(Jane|John|Jana) (Calder|Smith|Doe)$", name);
            Assert.DoesNotContain(name, new[] { "Jane Calder", "John Smith", "Jana Doe" }, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ExcludesNpcTakenNames()
    {
        using TestWorld world = new();
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Npc Only Name", 0, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 2, "Other Name", 1, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        var suggestion = world.Services.GetRequiredService<CharacterNameSuggestion>();
        var names = suggestion.SuggestNames(BloodlineCaldari, 0, FactionCaldariState, 10);

        Assert.DoesNotContain("Npc Only Name", names, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeduplicatesSuggestions()
    {
        using TestWorld world = new();
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            AddNpcCharacter(catalog, AgentIdBase + 2, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        var suggestion = world.Services.GetRequiredService<CharacterNameSuggestion>();
        var names = suggestion.SuggestNames(BloodlineCaldari, 0, FactionCaldariState, 10);

        Assert.Equal(names.Distinct(StringComparer.OrdinalIgnoreCase).Count(), names.Count);
    }

    [Fact]
    public void ReturnsEmptyWhenNoMatchingAgents()
    {
        using TestWorld world = new();
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        var suggestion = world.Services.GetRequiredService<CharacterNameSuggestion>();
        var names = suggestion.SuggestNames(BloodlineGallente, 0, FactionCaldariState, 10);
        Assert.Empty(names);
    }

    [Fact]
    public void ReturnsEmptyWhenFactionExcludesAll()
    {
        using TestWorld world = new();
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            EnsureCorporation(catalog, CorporationCaldari, FactionCaldariState);
            AddNpcCharacter(catalog, AgentIdBase + 1, "Jane Calder", 0, BloodlineCaldari, CorporationCaldari);
            catalog.SaveChanges();
        }

        var suggestion = world.Services.GetRequiredService<CharacterNameSuggestion>();
        var names = suggestion.SuggestNames(BloodlineCaldari, 0, 999999, 10);
        Assert.Empty(names);
    }
}
