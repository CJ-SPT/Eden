using Eden.Data.World.AccessGroups;
using Eden.Data.World.Structures;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.AccessGroups;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable]
internal sealed class StructureAccessProfileStore(WorldDatabase database, IStructureProfileChangeEvents? events = null)
    : IStructureAccessProfiles
{
    private const string ProfileTable = "WorldStructureAccessProfile";
    private const long FirstCustomProfileId = 1L << 32;
    private const int MaximumNameLength = 100;
    private const string BuiltinName = "Corporation members";
    private const string BuiltinDescription = "Access for members of the owning corporation.";

    public IReadOnlyList<StructureAccessProfile> List(long pilotId) =>
        WorldActionScope.Inspect<IReadOnlyList<StructureAccessProfile>>(
            database,
            world =>
            {
                int corporation = world.Pilots.Find(pilotId)?.CorporationId ?? 0;
                if (!CanManage(world, pilotId, corporation))
                {
                    return [];
                }
                var custom = Profiles(world, corporation).ToArray();
                return custom
                    .Where(row => row.Id != corporation)
                    .Select(row => View(row, row.IsDefault))
                    .Prepend(
                        View(
                            custom.FirstOrDefault(row => row.Id == corporation) ?? Builtin(corporation),
                            !custom.Any(row => row.Id != corporation && row.IsDefault)
                        )
                    )
                    .ToArray();
            }
        );

    public long Create(long pilotId, string name, string description) =>
        Write(
            pilotId,
            (world, corporation) =>
            {
                long id = NewProfile(world, corporation, name, description).Id;
                Notify(world, pilotId, corporation, [id]);
                return id;
            }
        );

    public long Duplicate(long pilotId, long profileId) =>
        Write(
            pilotId,
            (world, corporation) =>
            {
                var source = Require(world, corporation, profileId);
                const string copySuffix = " Copy";
                var copy = NewProfile(
                    world,
                    corporation,
                    source.Name[..Math.Min(source.Name.Length, MaximumNameLength - copySuffix.Length)] + copySuffix,
                    source.Description
                );
                var rules = ReadRules(world, corporation, profileId);
                if (profileId == corporation)
                {
                    long? group = world
                        .Filter<SavedAccessGroup>(row => row.IsCorporation && row.CreatorId == corporation)
                        .Select(row => (long?)row.Id)
                        .FirstOrDefault();
                    if (group is long id)
                    {
                        var configured = rules.Select(rule => rule.Setting).ToHashSet();
                        rules = rules
                            .Concat(
                                Enum.GetValues<StructureSetting>()
                                    .Where(setting => StructureProfileRules.Maximum(setting) >= 0 && !configured.Contains(setting))
                                    .Select(setting => new StructureProfileRule(setting, id, DefaultValue(setting)))
                            )
                            .ToArray();
                    }
                }
                ReplaceRules(world, copy.Id, rules);
                Notify(world, pilotId, corporation, [copy.Id]);
                return copy.Id;
            }
        );

    public void Update(long pilotId, long profileId, string name, string description) =>
        Write(
            pilotId,
            (world, corporation) =>
            {
                var profile = Require(world, corporation, profileId, materializeBuiltin: true);
                SetText(world, profile, name, description);
                Notify(world, pilotId, corporation, [profileId]);
                return true;
            }
        );

    public void Delete(long pilotId, long profileId) =>
        Write(
            pilotId,
            (world, corporation) =>
            {
                var profile = Require(world, corporation, profileId);
                if (profileId == corporation)
                {
                    throw new InvalidDataException("The built-in corporation profile cannot be deleted.");
                }
                Notify(world, pilotId, corporation, ProfileIds(world, corporation), AffectedSystems(world, corporation, profileId), true);
                world.RemoveRange(StoredRules(world, profileId));
                world.RemoveRange(world.Filter<SavedStructureProfileAssignment>(row => row.ProfileId == profileId));
                world.Remove(profile);
                return true;
            }
        );

    public void SetDefault(long pilotId, long profileId) =>
        Write(
            pilotId,
            (world, corporation) =>
            {
                Require(world, corporation, profileId);
                foreach (var profile in Profiles(world, corporation))
                {
                    profile.IsDefault = profile.Id != corporation && profile.Id == profileId;
                }
                Notify(world, pilotId, corporation, ProfileIds(world, corporation));
                return true;
            }
        );

    public void Assign(long pilotId, long profileId, IReadOnlyList<long> structureIds) =>
        Write(
            pilotId,
            (world, corporation) =>
            {
                Require(world, corporation, profileId);
                HashSet<int> systems = [];
                foreach (long id in structureIds.Distinct())
                {
                    var structure = PilotStructureStore.Require(world, id);
                    PilotStructureStore.Manage(world, structure, pilotId);
                    if (ForStructure(world, structure) != profileId)
                    {
                        systems.Add(structure.SystemId);
                    }
                    Assign(world, id, profileId);
                }
                Notify(world, pilotId, corporation, [], systems.ToArray(), directoryChanged: true);
                return true;
            }
        );

    public IReadOnlyList<StructureProfileRule> Settings(long pilotId, long profileId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                int corporation = RequireManager(world, pilotId);
                Require(world, corporation, profileId);
                return ReadRules(world, corporation, profileId);
            }
        );

    public void SaveSettings(long pilotId, long profileId, IReadOnlyList<StructureProfileRule> rules) =>
        Write(
            pilotId,
            (world, corporation) =>
            {
                Require(world, corporation, profileId);
                if (
                    rules.DistinctBy(rule => (rule.Setting, rule.GroupId)).Count() != rules.Count
                    || rules.Any(rule => rule.GroupId < 0 || rule.Value < 0 || rule.Value > StructureProfileRules.Maximum(rule.Setting))
                )
                {
                    throw new InvalidDataException("Choose one valid setting for each access list.");
                }
                var existing = ReadRules(world, corporation, profileId).Select(rule => (rule.Setting, rule.GroupId)).ToHashSet();
                foreach (var rule in rules.Where(rule => rule.GroupId != 0))
                {
                    long group = rule.GroupId;
                    if (
                        world.Set<SavedAccessGroup>().Find(group) is not { } list
                        || !existing.Contains((rule.Setting, group))
                            && !(list.IsCorporation && list.CreatorId == corporation)
                            && !AccessGroupRules.CanManage(AccessGroupStore.Role(world, pilotId, group))
                    )
                    {
                        throw new InvalidDataException("Choose an access list you can manage.");
                    }
                }
                if (profileId == corporation)
                {
                    SaveLegacyFees(world, corporation, rules);
                    var grants = rules.Where(rule => StructureProfileRules.AccessOnly(rule.Setting)).ToArray();
                    ReplaceRules(world, profileId, grants);
                }
                else
                {
                    ReplaceRules(world, profileId, rules);
                }
                Notify(world, pilotId, corporation, [profileId], AffectedSystems(world, corporation, profileId));
                return true;
            }
        );

    internal static void DeploymentProfile(WorldAction world, SavedStructure structure, long? requested)
    {
        long id = requested ?? Default(world, structure.CorporationId);
        Require(world, structure.CorporationId, id);
        if (id != structure.CorporationId || requested.HasValue)
        {
            Assign(world, structure.Id, id);
        }
    }

    internal static void Reset(WorldAction world, long structureId)
    {
        if (world.Set<SavedStructureProfileAssignment>().Find(structureId) is { } assignment)
        {
            world.Remove(assignment);
        }
    }

    internal static void TransferProfile(WorldAction world, SavedStructure structure)
    {
        long profile = Default(world, structure.CorporationId);
        if (profile == structure.CorporationId)
        {
            Reset(world, structure.Id);
        }
        else
        {
            Assign(world, structure.Id, profile);
        }
    }

    internal static long ForStructure(WorldAction world, SavedStructure structure)
    {
        if (world.Set<SavedStructureProfileAssignment>().Find(structure.Id) is { } assigned)
        {
            return assigned.ProfileId;
        }
        // Saved structures from the corporation-profile foundation keep their original profile.
        return structure.CorporationId;
    }

    internal static bool? Grants(WorldAction world, SavedStructure structure, long pilotId, StructureSetting setting)
    {
        long profile = ForStructure(world, structure);
        var rows = SettingRows(world, profile, setting).ToArray();
        if (rows.Length == 0)
        {
            return profile == structure.CorporationId ? null : false;
        }
        return StructureProfileFees.Cost(world, pilotId, rows.Select(row => (row.GroupId, 0L))) is not null;
    }

    internal static long? Price(WorldAction world, SavedStructure structure, long pilotId, StructureSetting setting)
    {
        long profile = ForStructure(world, structure);
        var rows = SettingRows(world, profile, setting).ToArray();
        return rows.Length == 0 ? null : StructureProfileFees.Cost(world, pilotId, rows.Select(row => (row.GroupId, row.Value)));
    }

    internal static long? PublicOfficeRent(WorldAction world, SavedStructure structure) =>
        ForStructure(world, structure) == structure.CorporationId
            ? world.Set<SavedStructureOfficeFee>().Find(structure.CorporationId, 0L)?.Isk
            : SettingRows(world, ForStructure(world, structure), StructureSetting.RentOffice)
                .FirstOrDefault(row => row.GroupId == 0)
                ?.Value;

    private static SavedStructureAccessProfile Builtin(int corporation) =>
        new()
        {
            Id = corporation,
            CorporationId = corporation,
            Name = BuiltinName,
            Description = BuiltinDescription,
        };

    private static StructureAccessProfile View(SavedStructureAccessProfile row, bool isDefault) =>
        new(row.Id, row.Name, row.Description, isDefault);

    private static IQueryable<SavedStructureAccessProfile> Profiles(WorldAction world, int corporation) =>
        world.Filter<SavedStructureAccessProfile>(row => row.CorporationId == corporation);

    private static IQueryable<SavedStructureProfileRule> StoredRules(WorldAction world, long profileId) =>
        world.Filter<SavedStructureProfileRule>(row => row.ProfileId == profileId);

    private static IQueryable<SavedStructureProfileRule> SettingRows(WorldAction world, long profileId, StructureSetting setting) =>
        StoredRules(world, profileId).Where(row => row.Setting == setting);

    private static long Default(WorldAction world, int corporation) =>
        Profiles(world, corporation).Where(row => row.IsDefault).Select(row => (long?)row.Id).FirstOrDefault() ?? corporation;

    private static long DefaultValue(StructureSetting setting) =>
        setting switch
        {
            StructureSetting.CloneBayTax => Eden.Gameplay.Characters.JumpCloneRules.FeeCents
                / Eden.Gameplay.Market.MarketDefinitions.CentsPerIsk,
            StructureSetting.MarketTax => 100,
            _ when Enum.IsDefined((UpwellIndustryFeeKind)setting) && setting != StructureSetting.ReprocessingTax => 25,
            _ => 0,
        };

    private static SavedStructureAccessProfile Require(WorldAction world, int corporation, long id, bool materializeBuiltin = false)
    {
        if (world.Set<SavedStructureAccessProfile>().Find(id) is { } row && row.CorporationId == corporation)
        {
            return row;
        }
        if (id != corporation)
        {
            throw new InvalidDataException("Choose a profile owned by your corporation.");
        }
        var builtin = Builtin(corporation);
        if (materializeBuiltin)
        {
            world.Add(builtin);
        }
        return builtin;
    }

    private static SavedStructureAccessProfile NewProfile(WorldAction world, int corporation, string name, string description)
    {
        var row = new SavedStructureAccessProfile { Id = world.Next(ProfileTable, FirstCustomProfileId - 1), CorporationId = corporation };
        SetText(world, row, name, description);
        world.Add(row);
        return row;
    }

    private static void SetText(WorldAction world, SavedStructureAccessProfile row, string name, string description)
    {
        name = name.Trim();
        if (name.Length is < 1 or > MaximumNameLength || description.Length > 1_000)
        {
            throw new InvalidDataException("Choose a profile name of up to 100 characters and description of up to 1,000 characters.");
        }
        var names = Profiles(world, row.CorporationId)
            .Where(other => other.Id != row.Id)
            .Select(other => other.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (row.Id != row.CorporationId)
        {
            names.Add(BuiltinName);
        }
        string unique = name;
        for (int suffix = 2; names.Contains(unique); suffix++)
        {
            string end = $" ({suffix})";
            unique = name[..Math.Min(name.Length, MaximumNameLength - end.Length)] + end;
        }
        row.Name = unique;
        row.Description = description;
    }

    private static void Assign(WorldAction world, long structureId, long profileId)
    {
        if (world.Set<SavedStructureProfileAssignment>().Find(structureId) is { } assignment)
        {
            assignment.ProfileId = profileId;
        }
        else
        {
            world.Add(new SavedStructureProfileAssignment { StructureId = structureId, ProfileId = profileId });
        }
    }

    private static StructureProfileRule[] ReadRules(WorldAction world, int corporation, long profile)
    {
        IEnumerable<StructureProfileRule> rules = StoredRules(world, profile)
            .AsEnumerable()
            .Select(row => new StructureProfileRule(row.Setting, row.GroupId, row.Value));
        if (profile == corporation)
        {
            rules = rules
                .Concat(
                    world
                        .Filter<SavedStructureOfficeFee>(row => row.CorporationId == corporation)
                        .AsEnumerable()
                        .Select(row => new StructureProfileRule(StructureSetting.RentOffice, row.GroupId, row.Isk))
                )
                .Concat(
                    world
                        .Filter<SavedStructureCloneFee>(row => row.CorporationId == corporation)
                        .AsEnumerable()
                        .Select(row => new StructureProfileRule(StructureSetting.CloneBayTax, row.GroupId, row.Isk))
                )
                .Concat(
                    world
                        .Filter<SavedStructureMarketFee>(row => row.CorporationId == corporation)
                        .AsEnumerable()
                        .Select(row => new StructureProfileRule(StructureSetting.MarketTax, row.GroupId, row.BasisPoints))
                )
                .Concat(
                    world
                        .Filter<SavedStructureIndustryFee>(row => row.CorporationId == corporation)
                        .AsEnumerable()
                        .Select(row => new StructureProfileRule((StructureSetting)row.Kind, row.GroupId, row.BasisPoints))
                );
        }
        return rules.OrderBy(rule => rule.Setting).ThenBy(rule => rule.GroupId).ToArray();
    }

    private static void SaveLegacyFees(WorldAction world, int corporation, IReadOnlyList<StructureProfileRule> rules)
    {
        var offices = rules
            .Where(rule => rule.Setting == StructureSetting.RentOffice)
            .Select(rule => new UpwellOfficeFee(rule.GroupId, rule.Value))
            .ToArray();
        var clones = rules
            .Where(rule => rule.Setting == StructureSetting.CloneBayTax)
            .Select(rule => new UpwellCloneFee(rule.GroupId, rule.Value))
            .ToArray();
        var market = rules
            .Where(rule => rule.Setting == StructureSetting.MarketTax)
            .Select(rule => new UpwellMarketFee(rule.GroupId, rule.Value))
            .ToArray();
        var industry = rules
            .Where(rule => Enum.IsDefined((UpwellIndustryFeeKind)rule.Setting))
            .Select(rule => new UpwellIndustryFee((UpwellIndustryFeeKind)rule.Setting, rule.GroupId, rule.Value))
            .ToArray();
        UpwellOfficeFees.Save(world, corporation, offices);
        StructureCloneFees.Save(world, corporation, clones);
        UpwellMarketFees.Save(world, corporation, market);
        UpwellIndustryFees.Save(world, corporation, industry);
    }

    private static void ReplaceRules(WorldAction world, long profileId, IReadOnlyList<StructureProfileRule> rules)
    {
        var previous = StoredRules(world, profileId).ToDictionary(row => (row.Setting, row.GroupId));
        foreach (var rule in rules)
        {
            if (previous.Remove((rule.Setting, rule.GroupId), out var row))
            {
                row.Value = rule.Value;
            }
            else
            {
                world.Add(
                    new SavedStructureProfileRule
                    {
                        ProfileId = profileId,
                        GroupId = rule.GroupId,
                        Setting = rule.Setting,
                        Value = rule.Value,
                    }
                );
            }
        }
        world.RemoveRange(previous.Values);
    }

    private static bool CanManage(WorldAction world, long pilot, int corporation) =>
        world.Set<Eden.Data.World.Corporations.SavedCorporation>().Find(corporation) is { } corp
        && CorporationRoleStore.Has(world, pilot, corp, CorporationRole.StationManager);

    private static int RequireManager(WorldAction world, long pilotId)
    {
        int corporation = CorporationRoleStore.Current(world, pilotId).Id;
        return StructureProfileFees.ManagedProfile(world, pilotId, corporation);
    }

    private static long[] ProfileIds(WorldAction world, int corporation) =>
        Profiles(world, corporation).Select(profile => profile.Id).AsEnumerable().Append(corporation).Distinct().ToArray();

    private static int[] AffectedSystems(WorldAction world, int corporation, long profileId) =>
        world
            .Filter<SavedStructure>(structure =>
                structure.CorporationId == corporation
                && structure.State != StructureState.Destroyed
                && structure.State != StructureState.Unanchored
            )
            .AsEnumerable()
            .Where(structure => ForStructure(world, structure) == profileId)
            .Select(structure => structure.SystemId)
            .Distinct()
            .ToArray();

    private void Notify(
        WorldAction world,
        long pilotId,
        int corporation,
        IReadOnlyList<long> profiles,
        IReadOnlyList<int>? systems = null,
        bool directoryChanged = false
    )
    {
        if (events is { } signal)
        {
            StructureProfileChange change = new(pilotId, corporation, profiles, systems ?? [], directoryChanged);
            world.AfterCommit(() => signal.Publish(change));
        }
    }

    private T Write<T>(long pilotId, Func<WorldAction, int, T> update)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Structure profiles require the resident world.");
        using var world = live.Economy.Begin(TransactionParticipants.None);
        T result = update(world, RequireManager(world, pilotId));
        world.Commit();
        return result;
    }
}
