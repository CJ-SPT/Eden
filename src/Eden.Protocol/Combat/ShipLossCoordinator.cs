using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Ammunition;
using Eden.Protocol.Docking;
using Eden.Protocol.Mining;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Propulsion;
using Eden.Protocol.Repair;
using Eden.Protocol.Skills;

namespace Eden.Protocol.Combat;

[Injectable]
internal sealed class ShipLossCoordinator(
    MiningHandler mining,
    CombatHandler weapons,
    ShieldBoostHandler shields,
    PropulsionHandler propulsion,
    DeferredRefitPrimes refits,
    LocalRepairHandler repairs,
    HardenerHandler hardeners,
    CapacitorBoosterHandler capacitorBoosters,
    MissileHandler? missiles = null,
    SupportModuleHandler? support = null,
    TackleHandler? tackle = null,
    RemoteRepairHandler? remoteRepairs = null,
    ISystemObjects? systems = null,
    SmartbombHandler? smartbombs = null,
    Eden.Protocol.Fleets.CommandBurstHandler? commandBursts = null,
    InterdictionHandler? interdiction = null,
    IPilotInventory? inventory = null,
    PilotBrain? brain = null
)
{
    internal void Replace(PilotCallContext context, DockedPilot replacement)
    {
        context.Flight.BeginShipLoss();
        mining.Cancel(context);
        weapons.Cancel(context);
        smartbombs?.Cancel(context);
        commandBursts?.Cancel(context);
        interdiction?.Cancel(context);
        missiles?.Cancel(context);
        shields.Cancel(context);
        repairs.Cancel(context);
        remoteRepairs?.Cancel(context);
        hardeners.Cancel(context);
        support?.Cancel(context);
        tackle?.Cancel(context);
        capacitorBoosters.Cancel(context);
        propulsion.Cancel(context);
        refits.Clear();
        // Wreck.Prepare needs the still-loaded hull for rotation/explosion timing.
        context.Flight.RefreshWrecks();
        var destination = replacement.Position is null
            ? (systems ?? throw new InvalidOperationException("Respawning a pilot requires the destination system.")).Load(
                replacement.SystemId
            )
            : null;
        bool fittedHull = replacement.ShipGroupId != FleetDefinitions.CapsuleGroup;
        var items = fittedHull ? inventory?.List(replacement.PilotId, replacement.ShipId) : null;
        context.ReplaceDestroyedShip(replacement, destination, items);
        if (fittedHull && brain is not null)
        {
            // GetAllInfo primes the new fit, but the existing client dogma location retains its hull-specific brain.
            context.Notifications.Add(new ServerBrainUpdated(brain.Update(replacement.PilotId, replacement.ShipId)));
        }
    }
}
