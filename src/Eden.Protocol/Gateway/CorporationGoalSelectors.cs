using System.Collections;
using System.Collections.Immutable;
using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Gateway.Goals;
using Google.Protobuf;
using Field = Eden.Gameplay.Corporations.CorporationGoalMatchField;
using Kind = Eden.Gameplay.Corporations.ProjectContributionKind;
using Selector = Eden.Protocol.Gateway.Goals.GoalContributionConfiguration.KindOneofCase;

namespace Eden.Protocol.Gateway;

[Injectable]
internal sealed class CorporationGoalSelectors : ICorporationGoalCriteriaDecoder
{
    public CorporationGoalCriteria? DecodeSavedConfiguration(ImmutableArray<byte> configuration)
    {
        try
        {
            return Read(ByteString.CopyFrom(configuration.AsSpan()));
        }
        catch (Exception error) when (error is InvalidDataException or InvalidProtocolBufferException)
        {
            return null;
        }
    }

    internal static CorporationGoalCriteria? Read(ByteString payload, bool requireDisplayable = false)
    {
        var configuration = GoalContributionConfiguration.Parser.ParseFrom(payload);
        if (configuration.KindCase == Selector.Manual)
        {
            return null;
        }
        if (requireDisplayable && !IsDisplayable(configuration.KindCase))
        {
            throw new InvalidDataException("Choose a contribution method that the pinned client can display.");
        }
        var active = GoalContributionConfiguration.Descriptor.Oneofs[0].Accessor.GetCaseFieldDescriptor(configuration);
        if (active?.Accessor.GetValue(configuration) is not IMessage selector)
        {
            throw new InvalidDataException("Choose a corporation goal contribution method.");
        }
        return configuration.KindCase switch
        {
            Selector.DeliverItem => Legacy(Kind.DeliverItem, 1, row => Alternative(RequiredItem(row), Id(row, 3, Field.Office))),
            Selector.KillNpc => Legacy(Kind.KillNpc, 1, row => Alternative(Id(row, 4, Field.System))),
            Selector.DamageShip => Legacy(
                Kind.DamageShip,
                1,
                row => Alternative(Id(row, 2, Field.System), Id(row, 4, Field.Type), Ids(row, 6, IdentityFields))
            ),
            Selector.MineOre => Legacy(Kind.MineOre, 1, row => Alternative(Id(row, 2, Field.System), Id(row, 4, Field.Type))),
            Selector.DestroyPlayerShip => Legacy(Kind.DestroyPlayerShip, 4, LegacyShip),
            Selector.FwCapture => Legacy(Kind.CaptureComplex, 4, row => LegacyComplex(row, Field.PreviousFaction)),
            Selector.FwDefend => Legacy(Kind.DefendComplex, 4, row => LegacyComplex(row, Field.Faction)),
            Selector.RemoteArmorRepair => Legacy(Kind.RepairArmor, 4, LegacyShip),
            Selector.RemoteShieldRepair => Legacy(Kind.RepairShield, 4, LegacyShip),
            Selector.Manufacturing => Legacy(Kind.ManufactureItem, 3, LegacyManufacture),
            Selector.ScanSignature => Legacy(
                Kind.ScanSignature,
                3,
                row => Alternative(Single(row, 1, Field.Variant), Single(row, 2, Field.System))
            ),
            Selector.CompleteManufacturingJob => Legacy(Kind.CompleteManufacturingJob, 3, LegacyJob),
            Selector.InstallManufacturingJob => Legacy(Kind.InstallManufacturingJob, 3, LegacyInstall),
            Selector.CompleteGoal => Criteria(Kind.CompleteGoal),
            Selector.SalvageWreck => Legacy(Kind.SalvageWreck, 1, row => Alternative(Single(row, 1, Field.System))),
            Selector.EarnLoyaltyPoints => Legacy(Kind.EarnLoyaltyPoints, 1, row => Alternative(Single(row, 1, Field.Corporation))),
            Selector.ShipLostPvp => Legacy(Kind.LosePlayerShip, 1, LegacyShip),
            Selector.EarnEverMarks => Legacy(Kind.EarnEverMarks, 1, row => Alternative(Single(row, 1, Field.Corporation))),
            Selector.ShipLostPve => Legacy(
                Kind.LoseNpcShip,
                1,
                row => Alternative(Single(row, 1, Field.System), Single(row, 2, Field.Type))
            ),
            Selector.HackContainer => Criteria(
                Kind.HackContainer,
                Systems(selector, 2),
                Choice(Message(selector, 3), 3, 1, Field.Variant, 1, 2)
            ),
            Selector.HarvestGas => Criteria(Kind.HarvestGas, Systems(selector, 2), Set(selector, 3, 3, Field.Type, Field.Group)),
            Selector.WarpScramble => Ship(Kind.WarpScramble, 2),
            Selector.DamageStructure => Criteria(
                Kind.DamageStructure,
                Set(selector, 2, 1, Field.Target),
                Set(selector, 3, 1, IdentityFields),
                Systems(selector, 4),
                Set(selector, 5, 1, Field.Type, Field.Group)
            ),
            Selector.MinedOre => Criteria(Kind.MineOre, Systems(selector, 1), Set(selector, 2, 3, Field.Type, Field.Group)),
            Selector.DamagedShip => Ship(Kind.DamageShip),
            Selector.PvpDestroyedShip => Ship(Kind.DestroyPlayerShip),
            Selector.ScannedSignature => Criteria(Kind.ScanSignature, Systems(selector, 1), Set(selector, 2, 1, Field.Variant)),
            Selector.EarnedLoyaltypoints => Criteria(Kind.EarnLoyaltyPoints, Set(selector, 1, 1, Field.Corporation)),
            Selector.ShipInsurance => Ship(Kind.ShipInsurance) with { IncludeCapsules = Value(selector, 5) is true },
            Selector.KilledNpc => Criteria(Kind.KillNpc, Systems(selector, 1)),
            Selector.RepairedArmor => Ship(Kind.RepairArmor),
            Selector.RepairedShield => Ship(Kind.RepairShield),
            Selector.CapturedComplex => Complex(Kind.CaptureComplex),
            Selector.DefendedComplex => Complex(Kind.DefendComplex),
            Selector.SalvagedWreck => Criteria(Kind.SalvageWreck, Systems(selector, 1)),
            Selector.DeliveredItem => Criteria(Kind.DeliverItem, Set(selector, 1, 3, Field.Type, Field.Group), Docking(selector, 2)),
            Selector.ManufacturedItem => Criteria(
                Kind.ManufactureItem,
                Set(selector, 1, 3, Field.Type, Field.Group),
                Choice(selector, 2, 2, Field.OwnerKind, 1, 2),
                Docking(selector, 3)
            ),
            _ => throw new InvalidDataException("Choose a corporation goal contribution method."),
        };

        CorporationGoalCriteria Legacy(Kind kind, int field, Func<IMessage, CorporationGoalMatchAlternative> read)
        {
            var alternatives = Repeated(selector, field).Take(11).Select(read).ToImmutableArray();
            return alternatives.Length is > 0 and <= 10
                ? new(kind, alternatives)
                : throw new InvalidDataException("Choose one to ten corporation goal contribution methods.");
        }

        CorporationGoalCriteria Ship(Kind kind, int offset = 1) =>
            Criteria(
                kind,
                Systems(selector, offset),
                Set(selector, offset + 1, 3, Field.Type, Field.ShipClass),
                Set(selector, offset + 2, 1, IdentityFields),
                kind == Kind.ShipInsurance ? Choice(selector, 4, 2, Field.ConflictKind, 2, 3) : null
            );

        CorporationGoalCriteria Complex(Kind kind) =>
            Criteria(kind, Set(selector, 1, 1, Field.Faction), Systems(selector, 2), Set(selector, 3, 1, Field.Variant));
    }

    private static bool IsDisplayable(Selector kind) =>
        kind
            is Selector.DeliverItem
                or Selector.KillNpc
                or Selector.DamageShip
                or Selector.MineOre
                or Selector.DestroyPlayerShip
                or Selector.FwCapture
                or Selector.FwDefend
                or Selector.RemoteArmorRepair
                or Selector.RemoteShieldRepair
                or Selector.ScanSignature
                or Selector.InstallManufacturingJob
                or Selector.CompleteGoal
                or Selector.SalvageWreck
                or Selector.EarnLoyaltyPoints
                or Selector.ShipLostPvp
                or Selector.MinedOre
                or Selector.DamagedShip
                or Selector.PvpDestroyedShip
                or Selector.EarnedLoyaltypoints
                or Selector.ShipInsurance;

    private static readonly Field[] IdentityFields = [Field.Character, Field.Corporation, Field.Alliance, Field.Faction];

    private static CorporationGoalMatchAlternative LegacyShip(IMessage row) =>
        Alternative(Single(row, 1, Field.System), Single(row, 2, Field.Type), Single(row, 3, IdentityFields));

    private static CorporationGoalMatchAlternative LegacyComplex(IMessage row, Field owner) =>
        Alternative(Single(row, 1, owner), Single(row, 2, Field.System), Single(row, 3, Field.Variant));

    private static CorporationGoalMatchAlternative LegacyManufacture(IMessage row) =>
        Alternative(Id(row, 1, Field.Type), Choice(row, 2, 1, Field.OwnerKind, 1, 2), Single(row, 4, Field.Office));

    private static CorporationGoalMatchAlternative LegacyJob(IMessage row) =>
        Alternative(Id(row, 1, Field.Type), Choice(row, 2, 1, Field.OwnerKind, 1, 2), Single(row, 3, Field.Location, Field.Location));

    private static CorporationGoalMatchAlternative LegacyInstall(IMessage row) =>
        Alternative(
            Id(row, 1, Field.Type),
            Choice(row, 2, 1, Field.OwnerKind, 1, 2),
            Single(row, 3, Field.Location, Field.Location),
            Single(row, 4, Field.Type)
        );

    private static CorporationGoalCriteria Criteria(Kind kind, params CorporationGoalMatchGroup?[] filters) =>
        new(kind, [Alternative(filters)]);

    private static CorporationGoalMatchAlternative Alternative(params CorporationGoalMatchGroup?[] filters) =>
        new([.. filters.OfType<CorporationGoalMatchGroup>()]);

    private static CorporationGoalMatchGroup? Systems(IMessage message, int field) =>
        Set(message, field, 4, Field.System, Field.Constellation, Field.Region);

    private static CorporationGoalMatchGroup? Docking(IMessage message, int field) =>
        Set(message, field, 1, Field.Location, Field.Location);

    private static CorporationGoalMatchGroup? Single(IMessage message, int field, params Field[] fields) =>
        Ids(Message(message, field), 2, fields);

    private static CorporationGoalMatchGroup? Id(IMessage? message, int field, Field key) => Ids(message, field, [key]);

    private static CorporationGoalMatchGroup RequiredItem(IMessage method) =>
        Id(method, 1, Field.Type) ?? throw new InvalidDataException("Choose an item type for the delivery project.");

    private static CorporationGoalMatchGroup? Ids(IMessage? message, int start, Field[] fields)
    {
        foreach (var value in Values(message, start, fields))
        {
            return new([value]);
        }
        return null;
    }

    private static CorporationGoalMatchGroup? Set(IMessage message, int field, int repeated, params Field[] fields)
    {
        var container = Message(Message(message, field), 2);
        if (container is null)
        {
            return null;
        }
        var values = Repeated(container, repeated)
            .Take(11)
            .SelectMany(row => row is GoalSelectorIdentifier id ? [Match(fields[0], id)] : Values(row, 1, fields))
            .Distinct()
            .ToImmutableArray();
        return values.Length is > 0 and <= 10
            ? new(values)
            : throw new InvalidDataException("Choose one to ten valid corporation goal filter values.");
    }

    private static IEnumerable<CorporationGoalMatchValue> Values(IMessage? message, int start, Field[] fields)
    {
        for (int index = 0; index < fields.Length; index++)
        {
            if (Message(message, start + index) is GoalSelectorIdentifier id)
            {
                yield return Match(fields[index], id);
            }
        }
    }

    private static CorporationGoalMatchValue Match(Field field, GoalSelectorIdentifier identifier) =>
        identifier.Sequential is > 0 and <= long.MaxValue
            ? new(field, (long)identifier.Sequential)
            : throw new InvalidDataException("Choose a valid corporation goal filter value.");

    private static CorporationGoalMatchGroup? Choice(IMessage? message, int field, int start, Field key, long first, long second)
    {
        var matcher = Message(message, field);
        return Value(matcher, start) is true ? new([new(key, first)])
            : Value(matcher, start + 1) is true ? new([new(key, second)])
            : null;
    }

    private static IEnumerable<IMessage> Repeated(IMessage message, int field) =>
        Value(message, field) is IEnumerable list ? list.Cast<IMessage>() : [];

    private static IMessage? Message(IMessage? message, int field) => Value(message, field) as IMessage;

    private static object? Value(IMessage? message, int field) => message?.Descriptor.FindFieldByNumber(field)?.Accessor.GetValue(message);
}
