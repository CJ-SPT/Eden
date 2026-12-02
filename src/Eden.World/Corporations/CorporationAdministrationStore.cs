using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Dogma;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Corporations;

[Injectable]
internal sealed class CorporationAdministrationStore(WorldDatabase database, TimeProvider clock) : ICorporationAdministration
{
    private static readonly int[] s_capacitySkills =
    [
        CorporationRules.ManagementSkill,
        CorporationRules.MegacorpManagementSkill,
        AllianceRules.EmpireControlSkill,
        CorporationRules.SovereigntySkill,
    ];

    public void Update(long actorId, CorporationProperties properties) =>
        Change(
            actorId,
            details =>
                details with
                {
                    Description = properties.Description,
                    Url = properties.Url,
                    TaxRate = properties.TaxRate,
                    ApplicationsEnabled = properties.IsRecruiting,
                    LoyaltyPointTaxRate = properties.LoyaltyPointTaxRate,
                }
        );

    public int UpdateAbilities(long actorId)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation abilities require the resident world.");
        using var world = live.Economy.Begin(TransactionParticipants.None);
        var corporation = CorporationLeadershipStore.RequireCeo(world, actorId);
        using CatalogDbContext catalog = new(database.CatalogPath);
        int limit = CorporationRules.MemberCapacity(
            s_capacitySkills.Select(skill =>
                (
                    PilotSkillReader.Level(world, catalog, actorId, skill),
                    catalog.FittingAttributes(skill).GetValueOrDefault(DogmaAttributeId.CorporationMemberBonus)
                )
            )
        );
        int previous = corporation.MemberLimit;
        if (previous != limit)
        {
            corporation.MemberLimit = limit;
            var details = corporation.Snapshot(0).Details;
            Publish(world, new(corporation.Id, details, details, PreviousMemberLimit: previous, MemberLimit: limit));
            world.Commit();
        }
        return limit;
    }

    public void UpdateLogo(long actorId, CorporationLogo logo) => Change(actorId, details => details with { Logo = logo });

    public void UpdatePalette(long accountId, long actorId, CorporationPaletteColors colors) =>
        Change(actorId, details => details with { Palette = new(colors, actorId, clock.GetUtcNow()) }, accountId);

    public void UpdateDivisions(long actorId, CorporationDivisions divisions) =>
        Change(actorId, details => details with { Divisions = divisions });

    public bool RestrictsCorpMails(long actorId) =>
        LiveWorld
            .Find(database.Path)
            ?.Economy.Inspect(world =>
            {
                var actor = world.Pilots.Find(actorId) ?? throw new InvalidDataException("Unknown pilot.");
                return world.Set<SavedCorporation>().Find(actor.CorporationId) is { ClosedAt: null } corporation
                    && corporation.Snapshot(0).Details.RestrictCorpMails;
            })
        ?? false;

    public void SetCorpMailRestriction(long actorId, bool restricted)
    {
        var world =
            LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation mail settings require the resident world.");
        using var action = world.Economy.Begin(TransactionParticipants.None);
        var corporation = CorporationRoleStore.Current(action, actorId);
        CorporationRoleStore.RequireDirector(action, actorId, corporation);
        var details = corporation.Snapshot(0).Details;
        if (corporation.ClosedAt.HasValue)
        {
            throw new InvalidDataException("This corporation is closed.");
        }
        if (details.RestrictCorpMails != restricted)
        {
            corporation.DetailsJson = JsonSerializer.Serialize(details with { RestrictCorpMails = restricted });
        }
        action.Commit();
    }

    public bool AcceptsStructureTransfers(long actorId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var actor = world.Pilots.Find(actorId) ?? throw new InvalidDataException("Unknown pilot.");
                return world.Set<SavedCorporation>().Find(actor.CorporationId) is { ClosedAt: null } corporation
                    && AcceptsStructureTransfers(corporation);
            }
        );

    internal static bool AcceptsStructureTransfers(SavedCorporation corporation) =>
        !string.IsNullOrEmpty(corporation.DetailsJson) && corporation.Snapshot(0).Details.AcceptsStructureTransfers;

    public void SetAcceptStructureTransfers(long actorId, bool accepts) =>
        ChangeSettings(actorId, details => details with { AcceptsStructureTransfers = accepts });

    public CorporationAggressionSettings SetFriendlyFire(long actorId, bool enabled) =>
        CorporationAggressionSettings.From(
            ChangeSettings(
                actorId,
                details =>
                {
                    var previous = CorporationAggressionSettings.From(details);
                    var next = previous.Schedule(enabled, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
                    return previous == next ? details : details with { AggressionSettings = next };
                }
            )
        );

    private LiveWorld Resident =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Corporation settings require the resident world.");

    private CorporationDetails ChangeSettings(long actorId, Func<CorporationDetails, CorporationDetails> update)
    {
        using var world = Resident.Economy.Begin(TransactionParticipants.None);
        var after = Change(world, actorId, update);
        world.Commit();
        return after;
    }

    private void Change(long actorId, Func<CorporationDetails, CorporationDetails> update, long? accountId = null)
    {
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        Change(transaction.World, actorId, details => CorporationRules.Validate(update(details)), accountId);
        transaction.Commit();
    }

    private static CorporationDetails Change(
        WorldAction world,
        long actorId,
        Func<CorporationDetails, CorporationDetails> update,
        long? accountId = null
    )
    {
        var actor = world.Pilots.Find(actorId) ?? throw new InvalidDataException("Unknown pilot.");
        if (accountId is long expectedAccountId && actor.AccountId != expectedAccountId)
        {
            throw new UnauthorizedAccessException("The selected pilot does not belong to the authenticated account.");
        }
        if (world.Set<SavedCorporation>().Find(actor.CorporationId) is not { ClosedAt: null } corporation)
        {
            throw new InvalidDataException("Join a player corporation before editing its details.");
        }
        CorporationRoleStore.RequireDirector(world, actorId, corporation);
        var before = corporation.Snapshot(0).Details;
        var after = update(before);
        if (before != after)
        {
            corporation.DetailsJson = JsonSerializer.Serialize(after);
            Publish(world, new(corporation.Id, before, after));
        }
        return after;
    }

    private static void Publish(WorldAction world, CorporationAdministrationChange change)
    {
        string json = JsonSerializer.Serialize(change);
        foreach (long member in world.Pilots.Where(p => p.CorporationId == change.CorporationId).Select(p => p.Id))
        {
            world.Add(new SavedCorporationChange { PilotId = member, AdministrationJson = json });
        }
    }
}
