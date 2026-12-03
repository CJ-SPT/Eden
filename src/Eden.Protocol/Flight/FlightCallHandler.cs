using Eden.Gameplay.Agents;
using Eden.Gameplay.Bookmarks;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class FlightCallHandler(
    ISystemObjects systems,
    IPilotBookmarks bookmarks,
    CooperativeFleetHandler fleets,
    ICombatAnomalies anomalies,
    TimeProvider clock,
    IPilotProbeScanning? scanning = null,
    IPilotPlanetaryIndustry? planetary = null,
    IWorldTuning? tuning = null,
    IDedEscalations? escalations = null,
    IWormholeTravel? wormholes = null,
    IMilitiaComplexes? complexes = null,
    ICapitalNavigation? navigation = null,
    IPilotMissions? missions = null
) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        // Structure docking validates the long structure identity and the native shipID=None control form together.
        if (service == "structureDocking" && method == "Undock")
        {
            return PilotCallResult.Unsupported;
        }
        if (service == "beyonce" && method == "GetCynoJammerState")
        {
            if (args.Length != 0 || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Cyno jammer state does not accept arguments.");
            }
            // Build 3662168 CynoJammerIcon compares the deadline to its current clock.
            return navigation?.JammerOnlineAt(context.Pilot.SystemId) is long at
                ? new PilotCallResult.Success(new CynoJammerDeadline(at))
                : PilotCallResult.None;
        }
        if (service == "beyonce" && method == "GetFleetLocationAndInfo")
        {
            return fleets.Locations(context, args, keywords);
        }
        if (service == "beyonce" && method == "GetFleetState")
        {
            return fleets.ReadState(context, args, keywords);
        }
        if (service == "beyonce" && method == "GetFormations")
        {
            return args.Length == 0 && keywords is not { Count: > 0 }
                ? new PilotCallResult.Success(BallparkFormationReply.Standard)
                : new PilotCallResult.Failure("Read ballpark formations without arguments.");
        }
        if (service == "beyonce" && method == "AdminGetBubbleID")
        {
            const PilotRole view = PilotRole.Content | PilotRole.GameMasterHigh | PilotRole.GameMasterLow | PilotRole.QualityAssurance;
            if ((context.Roles & (long)view) == 0)
            {
                return PilotCallResult.None;
            }
            if (args is not [long shipId] || shipId <= 0 || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Choose a ship in the current ballpark.");
            }
            return context.Flight.SightPartition(shipId) is long id ? id : PilotCallResult.None;
        }
        if (service == "beyonce" && method == "CmdTurboDock")
        {
            if ((context.Roles & (long)PilotRole.GameMasterLow) == 0)
            {
                return new PilotCallResult.Failure("Fast station docking requires a game master.");
            }
            if (args is not [long station] || station <= 0 || keywords is { Count: > 0 })
            {
                return new PilotCallResult.Failure("Choose an NPC station for fast docking.");
            }
            fleets.CancelMovementOrders(context.Pilot.PilotId);
            return context.Flight.Execute(new FlightCommand.Dock(station, context.Pilot.ShipId) { RemoteStationDock = true });
        }
        var request = FlightRequestWire.Read(service, method, args, keywords);
        if (request.Command is not { } command)
        {
            if (request.Checkpoint)
            {
                context.Flight.Checkpoint();
            }
            return PilotCallResult.Unsupported;
        }
        if (command is FlightCommand.AutopilotWarp autopilot)
        {
            var target = systems.Load(context.Pilot.SystemId).FirstOrDefault(body => body.Id == autopilot.TargetId);
            if (target is null)
            {
                return new PilotCallResult.Failure("This autopilot destination is unavailable in this solar system.");
            }
            double range = target.DestinationGateId.HasValue
                ? (tuning?.Settings.Navigation ?? new NavigationPolicy()).AutopilotGateLandingMeters
                : NavigationDefinitions.AutopilotLandingMeters;
            command = new FlightCommand.WarpTo(target.Id, range);
        }
        if (command is FlightCommand.WarpToCombatProbeContact contactWarp)
        {
            if (context.CombatProbePosition(contactWarp.ItemId) is not { } point)
            {
                return new PilotCallResult.Failure("Resolve this combat probe contact to 100% before warping to it.");
            }
            // A combat scan records a point. Keep its warp order distinct from an item warp with the same identifier.
            command = new FlightCommand.WarpToPoint(-contactWarp.ItemId, point, contactWarp.Range);
        }
        if (command is FlightCommand.WarpToMoonMiningPoint moonWarp)
        {
            if (!double.IsFinite(moonWarp.Range) || moonWarp.Range is < 0 or > NavigationState.MaximumWarpRange)
            {
                return new PilotCallResult.Failure("Choose a valid moon mining point warp distance.");
            }
            var beacon = systems
                .Load(context.Pilot.SystemId)
                .FirstOrDefault(body =>
                    body.TypeId == MoonMiningRules.BeaconType
                    && body.GroupId == MoonMiningRules.BeaconGroup
                    && body.MoonMiningPoint?.MoonId == moonWarp.MoonId
                );
            if (beacon is null)
            {
                return new PilotCallResult.Failure("This moon mining point is unavailable in this solar system.");
            }
            command = new FlightCommand.WarpTo(beacon.Id, moonWarp.Range);
        }
        if (command is FlightCommand.AlignToBookmark align)
        {
            try
            {
                var bookmark = bookmarks.Find(context.Pilot.PilotId, align.BookmarkId);
                if (bookmark.Target.LocationId != context.Pilot.SystemId)
                {
                    throw new InvalidDataException("Travel to the bookmarked solar system before aligning to this location.");
                }
                if (bookmark.Target.ItemId is { } item)
                {
                    if (!systems.Load(context.Pilot.SystemId).Any(body => body.Id == item))
                    {
                        throw new InvalidDataException("This bookmark is a map destination rather than an alignment target.");
                    }
                    command = new FlightCommand.AlignTo(item);
                }
                else
                {
                    command = new FlightCommand.AlignToPoint(bookmark.Target.Position);
                }
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        if (command is FlightCommand.GoToBookmark approach)
        {
            try
            {
                var target = bookmarks.Find(context.Pilot.PilotId, approach.BookmarkId).Target;
                if (target.LocationId != context.Pilot.SystemId)
                {
                    throw new InvalidDataException("Travel to the bookmarked solar system before approaching this location.");
                }
                if (target.ItemId == target.LocationId || target.TypeId is BookmarkRules.RegionTypeId or BookmarkRules.ConstellationTypeId)
                {
                    throw new InvalidDataException("This bookmark is a map destination rather than an approach target.");
                }
                command = new FlightCommand.ApproachBookmark(target.ItemId, target.Position);
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        var training =
            command is FlightCommand.WarpTo trainingWarp && MissionRules.IsSiteId(trainingWarp.TargetId)
                ? missions
                    ?.TrainingSites(context.Pilot.PilotId, context.Pilot.SystemId)
                    .SingleOrDefault(site => site.Id == trainingWarp.TargetId)
                : null;
        if (
            command is FlightCommand.WarpToScan
            || training is not null
            || command is FlightCommand.WarpTo { TargetId: >= CombatAnomalyRules.FirstSiteId and < CombatAnomalyRules.FirstObjectId }
            || command is FlightCommand.WarpTo siteWarpRequest
                && (
                    WormholeRules.IsEndpoint(siteWarpRequest.TargetId)
                    || MilitiaComplexRules.IsSite(siteWarpRequest.TargetId)
                    || MilitiaObjectiveRules.IsSite(siteWarpRequest.TargetId)
                    || ResourceWarsRules.IsSite(siteWarpRequest.TargetId)
                    || MiningSiteRules.IsSite(siteWarpRequest.TargetId)
                )
        )
        {
            var site =
                training
                ?? anomalies
                    .List(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                    .Concat(anomalies.Incursions(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()))
                    .Concat(anomalies.Signatures(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()))
                    .Concat(complexes?.Sites(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) ?? [])
                    .Concat(missions?.TrainingSites(context.Pilot.PilotId, context.Pilot.SystemId) ?? [])
                    .SingleOrDefault(s =>
                        command is FlightCommand.WarpToScan scan
                            ? scan.TargetId == s.TargetId
                            : command is FlightCommand.WarpTo item && item.TargetId == s.Id
                    );
            if (site is null)
            {
                return new PilotCallResult.Failure("This site is no longer available in this system.");
            }
            if (
                site.IsSignature
                && scanning?.Resolved(context.Pilot.PilotId, site.Id, context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                    != true
            )
            {
                return new PilotCallResult.Failure("Resolve this cosmic signature to 100% before warping to it.");
            }
            double range = command is FlightCommand.WarpToScan scanWarp ? scanWarp.Range : ((FlightCommand.WarpTo)command).Range;
            command = new FlightCommand.WarpToPoint(site.Id, site.Position, range) { LandingObstacles = site.Objects };
        }
        if (command is FlightCommand.WarpToFleetMember memberWarp)
        {
            try
            {
                command = fleets.MemberWarp(context, memberWarp);
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        if (command is FlightCommand.WarpToEscalation expedition)
        {
            try
            {
                long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
                var site =
                    escalations?.Find(context.Pilot.PilotId, context.Pilot.SystemId, expedition.InstanceId, now)
                    ?? throw new InvalidDataException("This expedition is unavailable in this solar system.");
                if (keywords?.GetValueOrDefault("fleet") is not (null or false or 0L))
                {
                    throw new InvalidDataException("An expedition warp is available to its owner.");
                }
                command = new FlightCommand.WarpToPoint(site.Id, site.Position, expedition.Range) { LandingObstacles = site.Objects };
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        if (command is FlightCommand.WarpToBookmark warp)
        {
            try
            {
                if (keywords?.Keys.Any(key => key is not ("minRange" or "fleet" or "fleetFormationSettings")) == true)
                {
                    throw new InvalidDataException("Unexpected bookmark warp arguments.");
                }
                // Build 3662168's WarpToBookmark always forwards fleet=False for personal warps.
                if (keywords?.TryGetValue("fleet", out var fleet) == true)
                {
                    if (fleet is not (false or 0L or true or 1L))
                    {
                        throw new InvalidDataException("Invalid bookmark warp fleet flag.");
                    }
                }
                var bookmark = bookmarks.Find(context.Pilot.PilotId, warp.BookmarkId);
                if (bookmark.Target.LocationId != context.Pilot.SystemId)
                {
                    throw new InvalidDataException("Travel to the bookmarked solar system before warping to this location.");
                }
                if (bookmark.Target.ItemId is { } item)
                {
                    if (WormholeRules.IsEndpoint(item))
                    {
                        var site = anomalies
                            .Signatures(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                            .SingleOrDefault(s => s.Id == item);
                        if (site is null)
                        {
                            throw new InvalidDataException("The bookmarked wormhole has collapsed.");
                        }
                        command = new FlightCommand.WarpToPoint(item, site.Position, warp.Range);
                    }
                    else
                    {
                        if (!systems.Load(context.Pilot.SystemId).Any(body => body.Id == item))
                        {
                            throw new InvalidDataException("This bookmark is a map destination rather than a warp target.");
                        }
                        command = new FlightCommand.WarpTo(item, warp.Range);
                    }
                }
                else
                {
                    // Negative order IDs keep point bookmarks distinct from item
                    // IDs when the docking navigator repeats an active warp request.
                    command = new FlightCommand.WarpToPoint(-bookmark.Id, bookmark.Target.Position, warp.Range);
                }
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        if (
            command is FlightCommand.WarpTo orbitWarp
            && (PlanetaryRules.IsOffice(orbitWarp.TargetId) || PlanetaryRules.IsLaunch(orbitWarp.TargetId))
        )
        {
            var contact = planetary
                ?.OrbitContacts(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                .SingleOrDefault(c => c.Id == orbitWarp.TargetId);
            if (contact is null || PlanetaryRules.IsLaunch(contact.Id) && contact.OwnerId != context.Pilot.PilotId)
            {
                return new PilotCallResult.Failure("This orbital destination is unavailable to your pilot.");
            }
            command = new FlightCommand.WarpToPoint(contact.Id, contact.Position, orbitWarp.Range);
        }
        if (command is FlightCommand.WarpTo or FlightCommand.WarpToPoint)
        {
            if (keywords?.GetValueOrDefault("fleet") is true or 1L)
            {
                return fleets.Warp(context, command, keywords?.GetValueOrDefault("fleetFormationSettings"));
            }
            if (keywords?.GetValueOrDefault("fleet") is not (null or false or 0L))
            {
                return new PilotCallResult.Failure("Invalid fleet warp flag.");
            }
        }
        if (command is not FlightCommand.RefreshState)
        {
            fleets.CancelMovementOrders(context.Pilot.PilotId);
        }
        var result = command is FlightCommand.Jump jump ? context.Flight.StartJump(jump, systems) : context.Flight.Execute(command);
        if (
            result is PilotCallResult.Success
            && command is FlightCommand.Undock
            && context.Pilot.Home.Id >= StructureRules.FirstStructureId
        )
        {
            // Upwell docking keeps solarsystemid unchanged. The client will not recreate its park
            // through the NPC-station system-entry path, so explicitly replace the docked observer ego.
            context.Flight.Snapshot();
        }
        long? destination = command switch
        {
            FlightCommand.WarpTo warpTo => warpTo.TargetId,
            FlightCommand.WarpToPoint point => point.OrderId,
            _ => null,
        };
        if (result is not PilotCallResult.Failure && destination is long endpoint && WormholeRules.IsEndpoint(endpoint))
        {
            wormholes?.Activate(context.Pilot.SystemId, endpoint);
        }
        if (result is not PilotCallResult.Failure && command is FlightCommand.WarpToPoint siteWarp)
        {
            anomalies.Activate(context.Pilot.SystemId, siteWarp.Position, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
        return result;
    }
}
