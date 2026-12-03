using System.Globalization;
using System.Text.Json;
using Eden.Modding;
using Eden.World.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Modding;

// Installed mod sets have their own catalog copy. The stock client reads the base map until the native security RPCs run.
public static class SystemSecurityProjection
{
    // Build 3662168 security/client/securitySvc.pyj calculate_pseudo_security.
    private const double MinimumDisplayedPositiveSecurity = 0.05;

    public static void Apply(string path, IReadOnlyList<ModPackage> packages)
    {
        var changes = Read(packages);
        if (changes.Count == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(path, writable: true);
        using var transaction = catalog.Database.BeginTransaction();
        foreach (var change in changes)
        {
            var system = catalog.Read(CatalogData.Client.Systems, (long)change.SystemId);
            var content = catalog.Read(CatalogData.Client.Solarsystemcontent, (long)change.SystemId);
            if (system?.SecurityStatus is not double original || content?.Security is null)
            {
                throw new InvalidDataException($"System {change.SystemId} lacks the mounted security and system-content records.");
            }
            if (original == change.Security)
            {
                continue;
            }
            string key = change.SystemId.ToString(CultureInfo.InvariantCulture);
            double baseSecurity = system.PseudoSecurity ?? original;
            double pseudoSecurity = change.Security is > 0 and < MinimumDisplayedPositiveSecurity
                ? MinimumDisplayedPositiveSecurity
                : change.Security;
            catalog.Database.ExecuteSql(
                $"""
                UPDATE SourceRecord SET Data = json_set(Data, '$.securityStatus', {change.Security},
                    '$.pseudoSecurity', {pseudoSecurity}, {CatalogProvider.SystemBaseSecurityPath}, {baseSecurity})
                WHERE Dataset = {CatalogData.Client.Systems.Name} AND Key = {key};
                UPDATE SourceRecord SET Data = json_set(Data, '$.security', {change.Security})
                WHERE Dataset = {CatalogData.Client.Solarsystemcontent.Name} AND Key = {key};
                """
            );
        }
        transaction.Commit();
    }

    private static IReadOnlyList<ModSystemSecurity> Read(IReadOnlyList<ModPackage> packages)
    {
        List<ModSystemSecurity> changes = [];
        HashSet<int> systems = [];
        foreach (var package in packages)
        {
            if (!package.Contents.TryGetValue(ModSystemSecurity.PackagePath, out var bytes))
            {
                continue;
            }
            if (package.Manifest.ApiVersion != ModFormat.SecurityApiVersion)
            {
                throw new InvalidDataException("System security packages require mod API 1.2.0.");
            }
            var entries =
                JsonSerializer.Deserialize<ModSystemSecurity[]>(bytes, ModFormat.Json)
                ?? throw new InvalidDataException("Missing system security changes.");
            ModSystemSecurity.Validate(entries);
            foreach (var change in entries)
            {
                if (!systems.Add(change.SystemId))
                {
                    throw new InvalidDataException($"More than one mod changes security in system {change.SystemId}.");
                }
                changes.Add(change);
            }
        }
        return changes;
    }
}
