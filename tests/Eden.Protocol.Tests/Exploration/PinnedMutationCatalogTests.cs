using Eden.World.Catalog;
using Eden.World.Inventory;

namespace Eden.Protocol.Tests.Exploration;

internal sealed class MutationCatalogFactAttribute : FactAttribute
{
    internal const string CatalogPathVariable = "EDEN_TEST_MUTATION_CATALOG";

    public MutationCatalogFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(CatalogPathVariable)))
        {
            Skip = $"Set {CatalogPathVariable} to the pinned catalog to verify every published mutation.";
        }
    }
}

public sealed class PinnedMutationCatalogTests
{
    [MutationCatalogFact]
    public void InstalledCatalogAdmitsEveryPublishedMutaplasmidAndDonor()
    {
        using CatalogDbContext catalog = new(Environment.GetEnvironmentVariable(MutationCatalogFactAttribute.CatalogPathVariable)!);
        var programs = catalog
            .Records(CatalogData.Client.Dynamicitemattributes)
            .Where(pair => catalog.Read(CatalogData.Client.Types, pair.Key)?.Published == 1)
            .OrderBy(pair => pair.Key)
            .ToArray();
        Assert.Equal(441, programs.Length);
        Assert.Equal(programs.Select(pair => checked((int)pair.Key)), MutationCatalog.AbyssalRewardOptions(catalog));
        HashSet<long> resultTypes = [];
        HashSet<long> donorTypes = [];
        int donorReferences = 0;
        foreach (var (_, program) in programs)
        {
            Assert.NotEmpty(program.InputOutputMapping ?? []);
            foreach (var mapping in program.InputOutputMapping ?? [])
            {
                int result = checked((int)mapping.ResultingType!.Value);
                Assert.Equal(1, catalog.Read(CatalogData.Client.Types, (long)result)?.Published);
                Assert.NotEqual(result, MutationCatalog.BaseType(catalog, result));
                Assert.True(MutationCatalog.Supports(catalog, result), $"Mutation result {result} is unsupported.");
                resultTypes.Add(result);
                foreach (long donor in mapping.ApplicableTypes ?? [])
                {
                    if (catalog.Read(CatalogData.Client.Types, donor)?.Published != 1)
                    {
                        continue;
                    }
                    Assert.True(MutationCatalog.Supports(catalog, checked((int)donor)), $"Mutation donor {donor} is unsupported.");
                    donorReferences++;
                    donorTypes.Add(donor);
                }
            }
        }
        Assert.Equal(97, resultTypes.Count);
        Assert.Equal(1027, donorTypes.Count);
        Assert.Equal(5544, donorReferences);
    }
}
