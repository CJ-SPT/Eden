using Eden.Data.Catalog.Exploration;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class PirateExplorationStore
{
    // Live NPC types admitted by the pinned direct-weapon catalog.
    private static readonly int[] s_droneDefenders = [3749, 18086, 18564];
    private static readonly int[] s_aegisDefenders = [57582, 57582, 57584];
    private const int HazardControlIndex = 1;

    private void ReadRareSites(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        NpcPirateFaction? faction,
        int band,
        long now,
        IReadOnlyList<ExplorationDefinition> definitions,
        List<CombatAnomaly> sites,
        ref long deadline
    )
    {
        foreach (var kind in Enum.GetValues<RareExplorationKind>())
        {
            var eligible = definitions
                .Where(definition =>
                    definition.RareKind == kind
                    && kind switch
                    {
                        RareExplorationKind.SleeperCache => true,
                        RareExplorationKind.DroneResearch => band == definition.Band && faction == NpcPirateFaction.RogueDrones,
                        RareExplorationKind.ChemicalLab => band == definition.Band && definition.FactionId == (int?)faction,
                        RareExplorationKind.AegisVault => band == definition.Band,
                        _ => false,
                    }
                )
                .ToArray();
            if (eligible.Length == 0)
            {
                continue;
            }
            long? siteId = world
                .Filter<SavedExplorationSite>(row => row.SystemId == system && row.SovereigntySlot == (int)kind)
                .Select(row => (long?)row.Id)
                .OrderByDescending(id => id)
                .FirstOrDefault();
            var row = siteId is long selected ? world.Set<SavedExplorationSite>().Find(selected) : null;
            if (row is { ReplaceAt: null } && row.ExpiresAt <= now)
            {
                Retire(world, row, row.ExpiresAt);
            }
            if (row?.ReplaceAt is long replacement && replacement > now)
            {
                deadline = Math.Min(deadline, replacement);
                continue;
            }
            if (row is null || row.ReplaceAt is not null)
            {
                uint roll = RareExplorationRules.PlacementRoll(system, now, kind);
                if (!RareExplorationRules.Eligible(roll, kind) || (row?.ExpiresAt - 1) / TimeSpan.TicksPerDay == now / TimeSpan.TicksPerDay)
                {
                    deadline = Math.Min(deadline, now - now % TimeSpan.TicksPerDay + TimeSpan.TicksPerDay);
                    continue;
                }
                var candidate =
                    kind == RareExplorationKind.SleeperCache
                        ? eligible.FirstOrDefault(definition => definition.Band == RareExplorationRules.CacheTier(roll, band))
                        : eligible[(roll / 8) % eligible.Length];
                if (candidate is null)
                {
                    continue;
                }
                long id = Math.Max(
                    HackingRules.FirstSiteId,
                    (world.Filter<SavedExplorationSite>(_ => true).Max(s => (long?)s.Id) ?? 0) + 1
                );
                row = CreateSite(world, catalog, system, (int)kind, candidate, id, now);
                if (row is null)
                {
                    continue;
                }
                // Retire this generation at the end of its eligible day. A following generation has its own daily roll.
                row.ExpiresAt = now - now % TimeSpan.TicksPerDay + TimeSpan.TicksPerDay;
            }
            var profile = eligible.Single(definition => definition.DungeonId == row.DungeonId);
            var containers = world
                .Filter<SavedHackingContainer>(container => container.SiteId == row.Id)
                .OrderBy(container => container.Index)
                .ToArray();
            RecoverExplorationHacks(world, catalog, row, containers, now);
            if (containers.All(c => c.Destroyed || c.Hacked && c.Empty))
            {
                Retire(world, row, now);
                deadline = Math.Min(deadline, row.ReplaceAt!.Value);
                continue;
            }
            deadline = Math.Min(deadline, AdvanceRareSite(world, catalog, row, profile, containers, now));
            deadline = Math.Min(deadline, row.ExpiresAt);
            sites.Add(SiteContact(world, catalog, row, profile, containers));
        }
    }

    private long AdvanceRareSite(
        WorldAction world,
        CatalogDbContext catalog,
        SavedExplorationSite site,
        ExplorationDefinition profile,
        IReadOnlyList<SavedHackingContainer> containers,
        long now
    )
    {
        if (site.ResponseAt is not long response || response > now)
        {
            return site.ResponseAt ?? long.MaxValue;
        }
        if (profile.RareKind is RareExplorationKind.DroneResearch or RareExplorationKind.AegisVault)
        {
            long departure = response + RareExplorationRules.DefenderLifetime;
            if (now >= departure)
            {
                RetireResponse(world, site, now);
                site.Detonated = true;
                return long.MaxValue;
            }
            if (!site.ResponseSpawned)
            {
                var defenders = profile.RareKind == RareExplorationKind.DroneResearch ? s_droneDefenders : s_aegisDefenders;
                SpawnResponseShips(world, catalog, site, defenders, now, profile.FactionId);
                site.ResponseSpawned = true;
            }
            return departure;
        }
        var source = profile.RareKind == RareExplorationKind.SleeperCache ? containers[HazardControlIndex] : containers[0];
        var emitter = Object(catalog, site, source, profile: profile);
        ApplyHazardDamage(
            world,
            catalog,
            site,
            profile,
            emitter,
            RareExplorationRules.HazardRadius,
            RareExplorationRules.Hazard(profile.Band),
            now
        );
        site.ResponseAt =
            profile.RareKind == RareExplorationKind.SleeperCache
                ? response + ((now - response) / RareExplorationRules.HazardPeriod + 1) * RareExplorationRules.HazardPeriod
                : null;
        return site.ResponseAt ?? long.MaxValue;
    }

    private static void CompleteRareControl(
        SavedExplorationSite site,
        SavedHackingContainer container,
        ExplorationContainerDefinition definition,
        long now
    )
    {
        container.Empty = true;
        if (definition.Control == ExplorationControl.Entry)
        {
            site.ResponseAt ??= now + RareExplorationRules.AlarmDelay;
        }
        if (definition.Control == ExplorationControl.HazardShutdown)
        {
            site.ResponseAt = null;
        }
    }

    private static void FailRareHack(
        WorldAction world,
        SavedExplorationSite site,
        SavedHackingContainer container,
        ExplorationDefinition profile,
        long now
    )
    {
        bool canTrigger = profile.RareKind switch
        {
            RareExplorationKind.SleeperCache => world.Set<SavedHackingContainer>().Find(ContainerId(site.Id, HazardControlIndex))
                is { Hacked: false },
            RareExplorationKind.DroneResearch or RareExplorationKind.AegisVault => !site.Detonated,
            _ => true,
        };
        if (canTrigger)
        {
            site.ResponseAt ??= now + RareExplorationRules.AlarmDelay;
        }
        container.Destroyed =
            profile.RareKind != RareExplorationKind.DroneResearch
            && profile.Containers[container.Index].Control == ExplorationControl.None
            && container.Failures >= HackingRules.MaximumFailures;
    }
}
