using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Drones;

internal static class DroneWire
{
    internal static void NotifyControl(PilotCallContext context, DroneControl control, long now) =>
        context.Notifications.Add(new ModuleAttributesChanged(ControlChanges(context, control, now)));

    internal static IReadOnlyList<ModuleAttributeChange> ControlChanges(PilotCallContext context, DroneControl control, long now) =>
        [
            new(
                context.Pilot.PilotId,
                new DogmaItemKey.Item(context.Pilot.PilotId),
                DogmaAttributeId.MaxActiveDrones,
                now,
                control.MaximumDrones
            ),
            new(
                context.Pilot.PilotId,
                new DogmaItemKey.Item(context.Pilot.PilotId),
                DogmaAttributeId.DroneControlDistance,
                now,
                control.Range
            ),
            new(
                context.Pilot.PilotId,
                new DogmaItemKey.Item(context.Pilot.ShipId),
                DogmaAttributeId.DroneBandwidthLoad,
                now,
                control.UsedBandwidth
            ),
            new(
                context.Pilot.PilotId,
                new DogmaItemKey.Item(context.Pilot.ShipId),
                DogmaAttributeId.DroneIsAggressive,
                now,
                control.Settings.Aggressive ? 1 : 0
            ),
            new(
                context.Pilot.PilotId,
                new DogmaItemKey.Item(context.Pilot.ShipId),
                DogmaAttributeId.DroneFocusFire,
                now,
                control.Settings.FocusFire ? 1 : 0
            ),
        ];

    internal static IReadOnlyDictionary<DogmaAttributeId, double> Attributes(
        DroneProfile profile,
        IReadOnlyDictionary<DogmaAttributeId, double> basis
    )
    {
        double damageBasis =
            profile.ItemDamageBasis
            ?? basis.GetValueOrDefault(DogmaAttributeId.EmDamage)
                + basis.GetValueOrDefault(DogmaAttributeId.ExplosiveDamage)
                + basis.GetValueOrDefault(DogmaAttributeId.KineticDamage)
                + basis.GetValueOrDefault(DogmaAttributeId.ThermalDamage);
        var attributes = new Dictionary<DogmaAttributeId, double>
        {
            [DogmaAttributeId.StructureHitPoints] = profile.Defense.Structure,
            [DogmaAttributeId.ArmorHitPoints] = profile.Defense.Armor,
            [DogmaAttributeId.ShieldCapacity] = profile.Defense.Shield,
            [DogmaAttributeId.MaxVelocity] = profile.MaximumSpeed,
            [DogmaAttributeId.MaxRange] = profile.Optimal,
            [DogmaAttributeId.AccuracyFalloff] = profile.Falloff,
            [DogmaAttributeId.TrackingSpeed] = profile.Tracking,
            [DogmaAttributeId.DamageMultiplier] =
                damageBasis > 0 && profile.Damage.Total > 0
                    ? profile.Damage.Total / damageBasis
                    : basis.GetValueOrDefault(DogmaAttributeId.DamageMultiplier),
        };
        if (profile.Utility is { } utility)
        {
            attributes[DogmaAttributeId.Duration] = utility.DurationMilliseconds;
            var amount = utility.Kind switch
            {
                UtilityDroneKind.ShieldRepair => DogmaAttributeId.ShieldBonus,
                UtilityDroneKind.ArmorRepair => DogmaAttributeId.ArmorRepairAmount,
                UtilityDroneKind.HullRepair => DogmaAttributeId.HullRepairAmount,
                UtilityDroneKind.Neutralizing => DogmaAttributeId.EnergyNeutralizerAmount,
                UtilityDroneKind.Salvaging => DogmaAttributeId.AccessDifficultyBonus,
                UtilityDroneKind.Webifying => DogmaAttributeId.SpeedFactor,
                _ => DogmaAttributeId.MiningAmount,
            };
            if (
                utility.Repair
                || utility.Mining
                || utility.Kind is UtilityDroneKind.Neutralizing or UtilityDroneKind.Salvaging or UtilityDroneKind.Webifying
            )
            {
                attributes[amount] = utility.Amount;
            }
            if (utility.Mining)
            {
                attributes[DogmaAttributeId.MiningResidueChance] = utility.ResidueChance * 100;
                attributes[DogmaAttributeId.MiningResidueMultiplier] = utility.ResidueMultiplier;
            }
        }
        profile.Sensors?.Apply(attributes);
        return attributes;
    }
}

internal sealed record DroneLaunchReply(IReadOnlyList<DroneLaunch> Launches) : BlueModel
{
    // eveMisc.LaunchFromShip expects original stack -> list of launched IDs.
    public override object ToBlue() => Launches.ToDictionary(l => l.StackId, l => (object)new BlueList<long>(l.DroneIds));
}

internal sealed record DroneCommandReply : BlueModel
{
    // HandleMultipleCallError consumes a dictionary of failures; an empty dictionary means success.
    public override object ToBlue() => new Dictionary<long, object?>();
}

internal sealed record DroneState(DroneContact Drone, bool Removed = false) : BlueModel
{
    // Park.SetState reads named row fields; live OnDroneStateChange takes seven positional arguments.
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["droneID"] = Drone.Id,
                ["ownerID"] = Drone.PilotId,
                ["controllerID"] = Drone.ShipId,
                ["activityState"] = (int)Drone.Activity,
                ["typeID"] = Drone.Profile.TypeId,
                ["controllerOwnerID"] = Drone.PilotId,
                ["targetID"] = Drone.TargetId == 0 ? null : Drone.TargetId,
            }
        );

    internal object?[] Arguments =>
        [
            Drone.Id,
            Removed ? 0L : Drone.PilotId,
            Removed ? 0L : Drone.ShipId,
            Removed ? -1 : (int)Drone.Activity,
            Drone.Profile.TypeId,
            Removed ? 0L : Drone.PilotId,
            Drone.TargetId == 0 || Removed ? null : Drone.TargetId,
        ];
}

internal sealed record DroneSlimItem(DroneContact Drone) : SlimItem
{
    public override object ToBlue()
    {
        bool fighter = Drone.Profile.FighterGroup != 0;
        var fields = Fields(
            Drone.Id,
            Drone.Profile.TypeId,
            Drone.PilotId,
            fighter ? Drone.Profile.FighterGroup : Drone.Profile.DroneGroup,
            (int)(fighter ? InventoryCategory.Fighter : InventoryCategory.Drone)
        );
        if (fighter)
        {
            fields["squadronSize"] = Drone.SquadronSize;
        }
        fields["controllerID"] = Drone.ShipId == 0 ? null : Drone.ShipId;
        fields["controllerOwnerID"] = Drone.ShipId == 0 ? null : Drone.PilotId;
        fields["corpID"] = Drone.CorporationId;
        return Wrap(fields);
    }
}
