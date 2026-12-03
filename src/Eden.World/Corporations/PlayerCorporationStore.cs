using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Alliances;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.FactionWarfare;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Corporations;

[Injectable]
internal sealed class PlayerCorporationStore(WorldDatabase database, TimeProvider clock) : IPlayerCorporations
{
    public PlayerCorporation? Read(int corporationId) =>
        LiveReadModels.Find(database.Path) is { } resident
            ? resident.Corporation(corporationId, () => ReadCorporation(corporationId))
            : ReadCorporation(corporationId);

    public IReadOnlyDictionary<int, CorporationAggressionSettings> ReadAggressionSettings(IReadOnlyList<int> corporationIds) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var records = world.Set<SavedCorporation>();
                return corporationIds.ToDictionary(
                    id => id,
                    id =>
                        CorporationAggressionSettings.From(
                            records.Find(id) is { ClosedAt: null } corporation ? corporation.Snapshot(0).Details : null
                        )
                );
            }
        );

    private PlayerCorporation? ReadCorporation(int corporationId)
    {
        return WorldActionScope.Inspect<PlayerCorporation?>(
            database,
            world =>
            {
                var snapshot = world
                    .Set<SavedCorporation>()
                    .Find(corporationId)
                    ?.Snapshot(world.Pilots.Count(p => p.CorporationId == corporationId));
                return snapshot is null
                    ? null
                    : snapshot with
                    {
                        AllianceId = world is EconomyTransaction ? world.Set<SavedAllianceMember>().Find(corporationId)?.AllianceId : null,
                        Shares = world.Set<SavedCorporationShareIssue>().Find(corporationId)?.Shares ?? CorporationRules.InitialShares,
                    };
            }
        );
    }

    public CorporationIdentity Identity(long pilotId) =>
        LiveReadModels.Find(database.Path)?.CorporationIdentity(pilotId, () => ReadIdentity(pilotId)) ?? ReadIdentity(pilotId);

    private CorporationIdentity ReadIdentity(long pilotId)
    {
        return WorldActionScope.Inspect<CorporationIdentity>(
            database,
            world =>
            {
                var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
                var corporation = world.Set<SavedCorporation>().Find(pilot.CorporationId);
                string ticker;
                if (corporation is not null)
                {
                    ticker = corporation.Ticker;
                }
                else
                {
                    using CatalogDbContext catalog = new(database.CatalogPath);
                    ticker = catalog.Read(CatalogData.Client.Npccorporations, (long)pilot.CorporationId)?.TickerName ?? "";
                }
                long joined =
                    world
                        .Set<SavedCorporationEmployment>()
                        .Where(e => e.PilotId == pilotId)
                        .OrderByDescending(e => e.Id)
                        .Select(e => (long?)e.StartedAt)
                        .FirstOrDefault()
                    ?? pilot.CreatedAt;
                var access = CorporationRoleStore.Effective(world, pilotId, corporation);
                var ship = world.Ships.Single(s => s.Id == pilot.ActiveShipId);
                long currentRoles = access.Roles.At(
                    ship.Position is null ? ship.DockedLocationId : null,
                    corporation?.StationId ?? 0,
                    access.BaseId
                );
                var militia = world is EconomyTransaction ? MilitiaEnlistmentStore.Affiliation(world, pilot) : null;
                return new(
                    pilot.CorporationId,
                    ticker,
                    currentRoles,
                    joined,
                    access,
                    CorporationWalletStore.SelectedKey(world, pilotId, corporation),
                    world is EconomyTransaction ? world.Set<SavedAllianceMember>().Find(pilot.CorporationId)?.AllianceId : null,
                    militia?.Effective,
                    militia is { Effective: not null } or { DirectCooldownUntil: > 0 } ? militia : null
                );
            }
        );
    }

    public IReadOnlyList<CorporationEmployment> Employment(long pilotId)
    {
        return WorldActionScope.Inspect<IReadOnlyList<CorporationEmployment>>(
            database,
            world =>
            {
                var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
                var history = world
                    .Set<SavedCorporationEmployment>()
                    .Where(e => e.PilotId == pilotId)
                    .OrderByDescending(e => e.Id)
                    .Select(e => new CorporationEmployment(e.CorporationId, e.StartedAt))
                    .ToArray();
                return history.Length == 0 ? [new(pilot.CorporationId, pilot.CreatedAt)] : history;
            }
        );
    }

    public IReadOnlyList<CorporationMemberName> MemberNames(long viewerId) =>
        WorldActionScope.Inspect<IReadOnlyList<CorporationMemberName>>(
            database,
            world =>
            {
                int corporation =
                    world.Pilots.Where(p => p.Id == viewerId).Select(p => (int?)p.CorporationId).SingleOrDefault()
                    ?? throw new InvalidDataException("Unknown pilot.");
                return world
                    .Pilots.Where(p => p.CorporationId == corporation)
                    .Select(p => new CorporationMemberName(p.Id, p.Name, p.GenderId))
                    .OrderBy(p => p.PilotId)
                    .ToArray();
            },
            consistentFileRead: true
        );

    public IReadOnlyList<CorporationMember> Members(long viewerId)
    {
        return WorldActionScope.Inspect<IReadOnlyList<CorporationMember>>(
            database,
            world =>
            {
                var viewer = world.Pilots.Find(viewerId) ?? throw new InvalidDataException("Unknown pilot.");
                var corporation = world.Set<SavedCorporation>().Find(viewer.CorporationId);
                return world
                    .Pilots.Where(p => p.CorporationId == viewer.CorporationId)
                    .OrderBy(p => p.Id)
                    .AsEnumerable()
                    .Select(p => new CorporationMember(
                        p.Id,
                        p.Name,
                        p.CorporationId,
                        world
                            .Set<SavedCorporationEmployment>()
                            .Where(e => e.PilotId == p.Id)
                            .OrderByDescending(e => e.Id)
                            .Select(e => (long?)e.StartedAt)
                            .FirstOrDefault()
                            ?? p.CreatedAt,
                        CorporationRoleStore.Effective(world, p.Id, corporation).Roles.Roles,
                        CorporationRoleStore.Effective(world, p.Id, corporation)
                    ))
                    .ToArray();
            }
        );
    }

    public CorporationCreation Create(long pilotId, CorporationDetails details)
    {
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = Create(world, catalog, pilotId, details, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        transaction.Commit();
        database.NotifyAccessGroupsChanged();
        return result;
    }

    internal static CorporationCreation Create(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        CorporationDetails details,
        long now
    )
    {
        details = CorporationRules.Validate(details);
        var pilot = world.Pilots.SingleOrDefault(p => p.Id == pilotId) ?? throw new InvalidDataException("Unknown pilot.");
        double rank = catalog
            .FittingAttributes(CorporationRules.ManagementSkill)
            .TryGetValue(DogmaAttributeId.SkillTimeConstant, out double value)
            ? value
            : throw new InvalidDataException("Missing Corporation Management catalog data.");
        long points = world.Set<PilotSkill>().Find(pilotId, CorporationRules.ManagementSkill)?.Points ?? 0;
        int level = new TrainedSkill(CorporationRules.ManagementSkill, points, rank).Level;
        var wallet = world.Set<PilotWallet>().Find(pilotId);
        long balance = CorporationRules.Pay(
            wallet?.Cents ?? 0,
            world.Positions.Find(pilot.ActiveShipId) is null,
            world.Set<SavedCorporation>().Any(c => c.CeoId == pilotId && c.ClosedAt == null),
            level
        );
        if (IdentityTaken(world, catalog, details))
        {
            throw new InvalidDataException("That corporation name or ticker is already taken.");
        }
        if (pilot.ActiveShip.StructureId.HasValue)
        {
            throw new InvalidDataException("Establish a new corporation's headquarters from an NPC station.");
        }
        var station = catalog.RequireStation(pilot.ActiveShip.StationId);
        int id = checked((world.Set<SavedCorporation>().Max(c => (int?)c.Id) ?? CorporationRules.FirstCorporationId - 1) + 1);
        var corporation = world
            .Add(
                new SavedCorporation
                {
                    Id = id,
                    Name = details.Name,
                    Ticker = details.Ticker,
                    DetailsJson = JsonSerializer.Serialize(details),
                    CeoId = pilotId,
                    CreatorId = pilotId,
                    StationId = station.Id,
                    SystemId = station.SolarSystemId,
                    CreatedAt = now,
                    MemberLimit = level * CorporationRules.MembersPerManagementLevel,
                }
            )
            .Entity;
        if (world is EconomyTransaction)
        {
            world.Add(new InventoryOwner { Id = id });
        }
        CorporationMembershipStore.Move(world, pilot, id, now);
        CorporationShareStore.Issue(world, id);
        CorporationMembershipStore.WithdrawOtherApplications(world, pilotId, null, now);
        wallet!.Cents = balance;
        world.Add(
            new SavedCorporationPayment
            {
                PilotId = pilotId,
                CorporationId = id,
                Time = now,
                BalanceCents = balance,
            }
        );
        world.SaveChanges();
        Eden.World.Bookmarks.SharedBookmarkSchema.EnsureCorporation(world, corporation.Id, corporation.Name);
        Eden.World.Bookmarks.PilotBookmarksStore.PruneUnavailableConnections(world, pilotId);
        return new(corporation.Snapshot(1), balance);
    }

    internal static bool IdentityTaken(WorldAction world, CatalogDbContext catalog, CorporationDetails details, int? exceptId = null) =>
        world
            .Set<SavedCorporation>()
            .Any(c =>
                c.Id != exceptId
                && (
                    c.ClosedAt == null && string.Equals(c.Name, details.Name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(c.Ticker, details.Ticker, StringComparison.OrdinalIgnoreCase)
                )
            )
        || catalog.NpcCorporationNameExists(details.Name)
        || catalog
            .Records(CatalogData.Client.Npccorporations)
            .Values.Any(corporation => string.Equals(corporation.TickerName, details.Ticker, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<string> SuggestTickers(string name)
    {
        string letters = new(name.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).Take(CorporationRules.MaximumTickerLength).ToArray());
        if (letters.Length == 0)
        {
            return [];
        }
        return WorldActionScope.Inspect<IReadOnlyList<string>>(
            database,
            world =>
            {
                using CatalogDbContext catalog = new(database.CatalogPath);
                var used = world
                    .Set<SavedCorporation>()
                    .Select(c => c.Ticker)
                    .AsEnumerable()
                    .Concat(catalog.Records(CatalogData.Client.Npccorporations).Values.Select(corporation => corporation.TickerName ?? ""))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                return used.Contains(letters) ? [] : [letters];
            }
        );
    }
}
