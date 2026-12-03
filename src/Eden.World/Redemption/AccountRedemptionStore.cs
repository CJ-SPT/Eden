using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Redemption;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Redemption;

[Injectable]
internal sealed partial class AccountRedemptionStore(
    WorldDatabase database,
    TimeProvider clock,
    PilotExpertSystemsStore expertSystems,
    PilotBoosterStore? boosters = null
) : IAccountRedemption
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public RedeemToken Grant(RedeemGrant grant)
    {
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var token = Grant(transaction.World, catalog, grant, Now);
        transaction.Commit();
        return token;
    }

    internal static RedeemToken Grant(WorldDbContext world, CatalogDbContext catalog, RedeemGrant grant, long now) =>
        Grant(new SqlWorldAction(world), catalog, grant, now);

    internal static RedeemToken Grant(WorldAction world, CatalogDbContext catalog, RedeemGrant grant, long now)
    {
        RedemptionRules.Check(grant);
        Account(world, grant.AccountId);
        bool expert = ActivatesExpertSystem(catalog, grant.TypeId);
        if (grant.QaOptions is { } options)
        {
            grant = grant with { QaOptions = CheckQaReward(catalog, grant, options, expert) };
        }
        var prior = world.Filter<SavedRedeemToken>(t => t.AccountId == grant.AccountId && t.Reference == grant.Reference).SingleOrDefault();
        if (prior is not null)
        {
            if (
                (prior.TypeId != grant.TypeId && RetiredMiningForemanLinks.Replacement(grant.TypeId) != prior.TypeId)
                || prior.Quantity != grant.Quantity
                || prior.Label != grant.Label
                || prior.Description != grant.Description
                || prior.StationId != grant.StationId
                || prior.ExpiresAt != grant.ExpiresAt
                || prior.QaOptions != grant.QaOptions
            )
            {
                throw new InvalidDataException("This grant reference already has a different reward.");
            }
            return Snapshot(catalog, prior);
        }
        if (grant.ExpiresAt <= now)
        {
            throw new InvalidDataException("The redeem grant must expire in the future.");
        }
        if (grant.QaOptions?.Blueprint is null)
        {
            CheckType(catalog, grant.TypeId, expert, grant.QaOptions is not null);
        }
        if (
            grant.QaOptions is not null
            && world
                .Filter<SavedRedeemToken>(t => t.AccountId == grant.AccountId && t.State == RedeemTokenState.Pending)
                .AsEnumerable()
                .Count(t => t.QaOptions is not null && !(t.ExpiresAt <= now)) >= RedemptionRules.MaximumBatch
        )
        {
            throw new InvalidDataException("Claim or trash existing QA rewards before creating another.");
        }
        if (
            (
                SkillPointRewards.Amount(grant.TypeId) > 0
                || CurrencyRewardRules.Kind(grant.TypeId).HasValue
                || grant.TypeId == AccountEntitlementRules.AccountBoundTrainingCertificateType
            ) && grant.StationId.HasValue
        )
        {
            throw new InvalidDataException("Automatic rewards have no fixed station.");
        }
        if (grant.StationId is int station)
        {
            CheckStation(catalog, station);
        }
        var token = world
            .Add(
                new SavedRedeemToken
                {
                    AccountId = grant.AccountId,
                    Reference = grant.Reference,
                    TypeId = grant.TypeId,
                    Quantity = grant.Quantity,
                    Label = grant.Label,
                    Description = grant.Description,
                    StationId = grant.StationId,
                    CreatedAt = now,
                    ExpiresAt = grant.ExpiresAt,
                    QaOptions = grant.QaOptions,
                }
            )
            .Entity;
        world.SaveChanges();
        return Snapshot(catalog, token);
    }

    public IReadOnlyList<RedeemToken> Read(long accountId)
    {
        long now = Now;
        var tokens = LiveReadModels.Find(database.Path)?.RedeemTokens(accountId, now, () => ReadTokens(accountId)) ?? ReadTokens(accountId);
        return tokens.Any(token => token.QaOptions?.AvailableAt > now)
            ? tokens.Where(token => !(token.QaOptions?.AvailableAt > now)).ToArray()
            : tokens;
    }

    private IReadOnlyList<RedeemToken> ReadTokens(long accountId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                Account(world, accountId);
                long now = Now;
                var pending = world
                    .Filter<SavedRedeemToken>(t =>
                        t.AccountId == accountId && t.State == RedeemTokenState.Pending && (t.ExpiresAt == null || t.ExpiresAt > now)
                    )
                    .OrderBy(t => t.Id)
                    .ToArray();
                if (pending.Length == 0)
                {
                    return Array.Empty<RedeemToken>();
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                return pending.Select(t => Snapshot(catalog, t)).ToArray();
            }
        );

    public RedeemResult Claim(long accountId, long pilotId, IReadOnlyList<RedeemSelection> tokens, bool useHomeStation)
    {
        RedemptionRules.CheckBatch(tokens.Select(t => t.TokenId).ToArray());
        using WorldActionScope transaction = new(
            database,
            new(pilots: [pilotId]),
            useHomeStation
                ? world =>
                    new(
                        pilots: [pilotId],
                        systems: world.Set<SavedHomeStation>().Find(pilotId) is { } home && world.Structure(home.StationId) is { } structure
                            ? [structure.SystemId]
                            : []
                    )
                : null
        );
        var world = transaction.World;
        var pilot = Pilot(world, accountId, pilotId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        long? destination = null;
        bool destinationResolved = false;
        long now = Now;
        List<RedeemedItem> items = [];
        List<RedeemFailure> errors = [];
        List<RedeemedCurrency> currencies = [];
        List<ExpertSystemEvent> expertEvents = [];
        List<int> skinLicenses = [];
        RedeemedBooster? boosterActivation = null;
        ExpertSystemState? expertsBefore = null;
        ExpertSystemState? expertsAfter = null;
        long skillPoints = 0;
        long? freeSkillPoints = null;
        long? freePointRevision = null;
        TrainingState? training = null;
        foreach (var selected in tokens)
        {
            var token = world.Set<SavedRedeemToken>().Find(selected.TokenId);
            if (
                token is null
                || token.AccountId != accountId
                || token.State != RedeemTokenState.Pending
                || token.TypeId != selected.TypeId
                || token.ExpiresAt <= now
                || token.QaOptions?.AvailableAt > now
            )
            {
                errors.Add(new(selected.TokenId, selected.TypeId, "This redeem token is unavailable or expired."));
                continue;
            }
            if (token.QaOptions is { Soulbound: true } && PilotShipSkinLicenseStore.IsPublishedShipLicense(catalog, token.TypeId))
            {
                try
                {
                    skinLicenses.Add(PilotShipSkinLicenseStore.RedeemLicense(world, catalog, pilotId, token.TypeId, now).SkinId);
                }
                catch (InvalidDataException error)
                {
                    errors.Add(new(token.Id, token.TypeId, error.Message));
                    continue;
                }
                token.State = RedeemTokenState.Claimed;
                token.FinishedAt = now;
                token.PilotId = pilotId;
                continue;
            }
            long reward = SkillPointRewards.Amount(token.TypeId);
            if (token.TypeId == AccountEntitlementRules.AccountBoundTrainingCertificateType)
            {
                errors.Add(new(token.Id, token.TypeId, "Activate this certificate through Multiple Character Training."));
                continue;
            }
            if (CurrencyRewardRules.Kind(token.TypeId) is { } currency)
            {
                CheckType(catalog, token.TypeId);
                currencies.Add(PilotLoyaltyWalletStore.Credit(world, pilotId, token, currency, now));
                token.State = RedeemTokenState.Claimed;
                token.FinishedAt = now;
                token.PilotId = pilotId;
                continue;
            }
            if (reward > 0)
            {
                CheckType(catalog, token.TypeId);
                var credit = new PilotTrainingStore(database, clock).Credit(world, pilotId, checked(reward * token.Quantity), now);
                skillPoints = checked(skillPoints + reward * token.Quantity);
                freeSkillPoints = credit.Remaining;
                freePointRevision = credit.Revision;
                training = new(
                    credit.Training.Queue,
                    (training?.ChangedSkills ?? []).Concat(credit.Training.ChangedSkills).Distinct().ToArray()
                );
                token.State = RedeemTokenState.Claimed;
                token.FinishedAt = now;
                token.PilotId = pilotId;
                continue;
            }
            if (IsExpertSystemType(catalog, token.TypeId))
            {
                if (world is not EconomyTransaction resident)
                {
                    errors.Add(new(token.Id, token.TypeId, "Expert Systems require the resident world."));
                    continue;
                }
                PilotExpertSystemsStore.Installation plan;
                try
                {
                    plan = PilotExpertSystemsStore.PrepareInstallation(resident, catalog, pilotId, token.TypeId, token.Quantity, now);
                }
                catch (InvalidDataException error)
                {
                    errors.Add(new(token.Id, token.TypeId, error.Message));
                    continue;
                }
                var change = expertSystems.Install(resident, plan);
                expertsBefore ??= change.Before;
                expertsAfter = change.After;
                expertEvents.AddRange(change.Events);
                token.State = RedeemTokenState.Claimed;
                token.FinishedAt = now;
                token.PilotId = pilotId;
                token.ItemId = null;
                continue;
            }
            if (token.QaOptions?.Soulbound == true)
            {
                if (boosters is null || !PilotBoosterStore.IsPublishedBooster(catalog, token.TypeId))
                {
                    errors.Add(new(token.Id, token.TypeId, "This soulbound QA reward has no available activation."));
                    continue;
                }
                try
                {
                    var activation = boosters.Redeem(world, catalog, pilot, token.TypeId, now);
                    boosterActivation = new(
                        activation.Snapshot,
                        activation.Training with
                        {
                            ChangedSkills = (boosterActivation?.Training.ChangedSkills ?? [])
                                .Concat(activation.Training.ChangedSkills)
                                .Distinct()
                                .ToArray(),
                        }
                    );
                }
                catch (InvalidDataException error)
                {
                    errors.Add(new(token.Id, token.TypeId, error.Message));
                    continue;
                }
                token.State = RedeemTokenState.Claimed;
                token.FinishedAt = now;
                token.PilotId = pilotId;
                continue;
            }
            if (!destinationResolved)
            {
                destination =
                    useHomeStation ? PilotHomeStationStore.Read(world, catalog, pilot, now).Id
                    : pilot.ActiveShip is { Position: null, StructureId: null } ship ? ship.StationId
                    : null;
                destinationResolved = true;
            }
            if (destination is null)
            {
                errors.Add(new(token.Id, token.TypeId, "Dock the destination pilot or choose its home station."));
                continue;
            }
            long station = token.StationId is int fixedStation ? fixedStation : destination.Value;
            InventoryItem snapshot;
            OwnedItem item = new()
            {
                Id = world.NextItemId(),
                OwnerId = pilotId,
                LocationId = station,
                FlagId = (int)InventoryFlag.Hangar,
                TypeId = token.TypeId,
                Quantity = token.Quantity,
            };
            try
            {
                if (token.QaOptions?.Blueprint is { } blueprint)
                {
                    CheckBlueprint(catalog, token.TypeId, blueprint);
                    item.BlueprintRuns = blueprint.Runs;
                    item.MaterialEfficiency = blueprint.MaterialEfficiency;
                    item.TimeEfficiency = blueprint.TimeEfficiency;
                    item.Singleton = blueprint is not { Runs: -1, MaterialEfficiency: 0, TimeEfficiency: 0 };
                }
                else
                {
                    CheckType(catalog, token.TypeId, qa: token.QaOptions is not null);
                }
                if (!useHomeStation || token.StationId.HasValue)
                {
                    CheckStation(catalog, checked((int)station));
                }
                snapshot = PilotInventoryStore.Read(catalog, item);
            }
            catch (InvalidDataException error)
            {
                errors.Add(new(token.Id, token.TypeId, error.Message));
                continue;
            }
            world.Add(item);
            token.State = RedeemTokenState.Claimed;
            token.FinishedAt = now;
            token.PilotId = pilotId;
            token.ItemId = item.Id;
            items.Add(new(token.Id, snapshot));
        }
        world.SaveChanges();
        transaction.Commit();
        return new(pilotId, items, errors, skillPoints, freeSkillPoints, training, freePointRevision)
        {
            Currencies = currencies,
            ExpertSystems = expertsBefore is null ? null : new(expertsBefore, expertsAfter!, null, expertEvents),
            ActivatedSkins = skinLicenses,
            ActivatedBooster = boosterActivation,
        };
    }

    public void Trash(long accountId, IReadOnlyList<long> tokens)
    {
        RedemptionRules.CheckBatch(tokens);
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        var world = transaction.World;
        Account(world, accountId);
        long now = Now;
        foreach (long id in tokens)
        {
            var token = world.Set<SavedRedeemToken>().Find(id);
            if (
                token is null
                || token.AccountId != accountId
                || token.State != RedeemTokenState.Pending
                || token.ExpiresAt <= now
                || token.QaOptions?.AvailableAt > now
            )
            {
                throw new InvalidDataException("This redeem token is unavailable or expired.");
            }
            token.State = RedeemTokenState.Trashed;
            token.FinishedAt = now;
        }
        world.SaveChanges();
        transaction.Commit();
    }

    public InventoryChange Reverse(long accountId, long pilotId, long itemId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var pilot = Pilot(world, accountId, pilotId);
        var item = world.Set<OwnedItem>().Find(itemId);
        var original = world
            .Filter<SavedRedeemToken>(t =>
                t.AccountId == accountId && t.ItemId == itemId && t.State == RedeemTokenState.Claimed && t.ReversedAt == null
            )
            .SingleOrDefault();
        long now = Now;
        if (
            original is null
            || original.ExpiresAt <= now
            || item is null
            || original.PilotId != pilotId
            || item.OwnerId != pilotId
            || (item.TypeId != original.TypeId && RetiredMiningForemanLinks.Replacement(original.TypeId) != item.TypeId)
            || item.Quantity != original.Quantity
            || item.Singleton
            || item.Online
            || pilot.ActiveShip.Position is not null
            || item.LocationId != pilot.ActiveShip.DockedLocationId
            || item.FlagId != (int)InventoryFlag.Hangar
        )
        {
            throw new InvalidDataException(
                "Reverse only an intact redeemed stack in your current station hangar before its token expires."
            );
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var previous = PilotInventoryStore.Read(catalog, item);
        original.ReversedAt = now;
        world.Remove(item);
        world.Add(
            new SavedRedeemToken
            {
                AccountId = accountId,
                Reference = $"#reverse/{original.Id}",
                TypeId = item.TypeId,
                Quantity = original.Quantity,
                Label = original.Label,
                Description = original.Description,
                StationId = original.StationId,
                CreatedAt = now,
                ExpiresAt = original.ExpiresAt,
                QaOptions = original.QaOptions,
            }
        );
        world.SaveChanges();
        transaction.Commit();
        return new(previous with { Quantity = 0 }, previous);
    }

    private static void Account(WorldAction world, long accountId)
    {
        if (world.Set<Account>().Find(accountId) is null)
        {
            throw new InvalidDataException("Unknown redeem account.");
        }
    }

    private static Pilot Pilot(WorldAction world, long accountId, long pilotId) =>
        world.Pilots.Find(pilotId) is { } pilot && pilot.AccountId == accountId
            ? pilot
            : throw new InvalidDataException("Choose a character on this account.");

    private static void CheckStation(CatalogDbContext catalog, int id)
    {
        if (catalog.FindStation(id) is null)
        {
            throw new InvalidDataException("The redeem station is unavailable.");
        }
    }

    private static RedeemToken Snapshot(CatalogDbContext catalog, SavedRedeemToken token) =>
        ActivatesExpertSystem(catalog, token.TypeId)
            ? token.Snapshot() with
            {
                ActivatesExpertSystem = true,
                StationId = null,
            }
            : token.Snapshot();

    private static bool IsExpertSystemType(CatalogDbContext catalog, int id) =>
        catalog.FittingType(id)?.CategoryId == (int)InventoryCategory.ExpertSystem;

    private static bool ActivatesExpertSystem(CatalogDbContext catalog, int id) =>
        IsExpertSystemType(catalog, id) && ExpertSystemCatalog.Read(catalog, id) is { Activatable: true };

    private static void CheckType(CatalogDbContext catalog, int id, bool expert = false, bool qa = false)
    {
        var type = catalog.FittingType(id);
        if (
            type is not null
            && (
                expert
                || SkillPointRewards.Amount(id) > 0
                || CurrencyRewardRules.Kind(id).HasValue
                || id == AccountEntitlementRules.AccountBoundTrainingCertificateType
            )
        )
        {
            return;
        }
        if (
            type is null
            || !RedemptionRules.Deliverable((InventoryCategory)type.CategoryId)
                && !WarpathRewardTypes.Physical(id, (InventoryCategory)type.CategoryId)
                && !(qa && type.CategoryId == (int)InventoryCategory.SpecialEditionAssets)
                && id is not (AccountEntitlementRules.CharacterResculptCertificateType or AccountEntitlementRules.TrainingCertificateType)
        )
        {
            throw new InvalidDataException("This reward requires a redemption mechanic that is not implemented yet.");
        }
        _ = PilotInventoryStore.Volume(catalog, id);
    }
}
