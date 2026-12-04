using CommunityToolkit.HighPerformance;
using CommunityToolkit.HighPerformance.Buffers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Mining;
using Eden.Protocol.Combat;

namespace Eden.Protocol.Flight;

internal static partial class Ballpark
{
    internal static BallparkSnapshot Snapshot(
        ShipContact own,
        int stamp,
        IReadOnlyList<StaticSpaceObject> objects,
        params ShipContact[] peers
    ) => Snapshot(own, stamp, objects, peers, []);

    internal static BallparkSnapshot Snapshot(
        ShipContact own,
        int stamp,
        IReadOnlyList<StaticSpaceObject> objects,
        ShipContact[] peers,
        IReadOnlyList<NpcContact> npcs,
        IReadOnlyList<WreckContact>? wrecks = null,
        IReadOnlyList<MissileContact>? missiles = null,
        IReadOnlyList<DroneContact>? drones = null,
        IReadOnlyList<MoonSurveyProbeBall>? moonProbes = null
    ) => SnapshotCore(own.Pilot.ShipId, own.Pilot.SystemId, own, stamp, objects, peers, npcs, wrecks, missiles, drones, moonProbes);

    internal static BallparkSnapshot StructureSnapshot(
        long structureId,
        int systemId,
        int stamp,
        IReadOnlyList<StaticSpaceObject> objects,
        ShipContact[] peers,
        IReadOnlyList<NpcContact> npcs,
        IReadOnlyList<WreckContact> wrecks,
        IReadOnlyList<MissileContact> missiles,
        IReadOnlyList<DroneContact> drones
    ) => SnapshotCore(structureId, systemId, null, stamp, objects, peers, npcs, wrecks, missiles, drones, null);

    private static BallparkSnapshot SnapshotCore(
        long ego,
        int systemId,
        ShipContact? own,
        int stamp,
        IReadOnlyList<StaticSpaceObject> objects,
        ShipContact[] peers,
        IReadOnlyList<NpcContact> npcs,
        IReadOnlyList<WreckContact>? wrecks,
        IReadOnlyList<MissileContact>? missiles,
        IReadOnlyList<DroneContact>? drones,
        IReadOnlyList<MoonSurveyProbeBall>? moonProbes
    )
    {
        using ArrayPoolBufferWriter<byte> buffer = new();
        using BinaryWriter writer = new(buffer.AsStream());
        writer.Write((byte)0); // DESTINY_FULLSTATE
        writer.Write(stamp);
        List<SlimItem> items = [];
        foreach (var body in objects)
        {
            items.Add(WriteObject(writer, body));
        }
        if (own is not null)
        {
            items.Add(WriteShip(writer, own, stamp));
        }
        foreach (var peer in peers)
        {
            items.Add(WriteShip(writer, peer.ForObserver(), stamp));
        }
        foreach (var npc in npcs)
        {
            items.Add(WriteNpc(writer, npc, stamp));
        }
        foreach (var wreck in wrecks ?? [])
        {
            items.Add(WriteWreck(writer, wreck));
        }
        foreach (var missile in missiles ?? [])
        {
            items.Add(WriteMissile(writer, missile));
        }
        foreach (var drone in drones ?? [])
        {
            items.Add(WriteDrone(writer, drone, stamp));
        }
        foreach (var probe in moonProbes ?? [])
        {
            items.Add(WriteMoonSurveyProbe(writer, probe));
        }
        var ships = own is null ? peers.AsEnumerable() : peers.Prepend(own);
        var damage = ships
            .Where(s => s.Health is not null)
            .Select(s => s.Health!)
            .Concat(npcs.Select(n => n.Health))
            .Concat((drones ?? []).Select(d => d.Health))
            .Concat(objects.Select(body => body.CynoDeployable?.Health).OfType<ShipHealth>())
            .Concat((wrecks ?? []).Select(wreck => wreck.Orbital?.Health).OfType<ShipHealth>())
            .ToDictionary(s => s.ShipId, s => s.DamageState());
        foreach (var body in objects)
        {
            if (StructureDamage(body) is { } structureDamage)
            {
                damage[body.Id] = structureDamage;
            }
        }
        return new(
            buffer.WrittenSpan.ToArray(),
            ego,
            items,
            new SolarSystemSlim(systemId),
            damage,
            drones?.Where(d => d.ShipId != 0).Select(d => new Eden.Protocol.Drones.DroneState(d)).ToArray()
        );
    }

    private static SlimItem WriteObject(BinaryWriter writer, StaticSpaceObject body)
    {
        if (body.StarbaseForceField is { } field)
        {
            // A native FIELD ball uses the free ownership header and has no mode-specific tail.
            WriteBallHeader(writer, body.Id, (byte)NavigationMode.Field, body.Radius, body.Position, (byte)DestinyBallFlags.Free);
            writer.Write(0d);
            writer.Write((byte)0);
            writer.Write(field.Harmonic);
            writer.Write(field.AccessCorporationId ?? -1);
            writer.Write(field.AccessAllianceId ?? -1);
            writer.Write(0f);
            WritePosition(writer, SpacePosition.Zero);
            writer.Write(1f);
            writer.Write(0f);
            writer.Write((sbyte)-1);
            return new StaticSlimItem(body);
        }
        if (body.CynoDeployable?.InterdictionAnchoring is { } anchoring)
        {
            WriteStationaryBall(writer, body.Id, body.Radius, body.Position, anchoring.Fixed, anchoring.Mass, -1);
            return new StaticSlimItem(body);
        }
        if (body.StarbaseTower is { } tower)
        {
            WriteStationaryBall(writer, body.Id, body.Radius, body.Position, body.Solid, tower.Mass, body.OwnerId);
            return new StaticSlimItem(body);
        }

        // Compound primitives are separate massive collision children. Their parent remains a
        // non-massive range/docking ball, otherwise its enclosing sphere would still block openings.
        var collision = body.Solid ? body.Collision : null;
        var flags =
            (
                body.GroupId == AsteroidDefinitions.BeltGroup || !body.Solid || collision is not null
                    ? DestinyBallFlags.None
                    : DestinyBallFlags.Massive
            ) | (body.CategoryId == AsteroidDefinitions.Category || !body.IsGlobal ? DestinyBallFlags.None : DestinyBallFlags.Global);
        if (collision?.Spheres.Count > 0)
        {
            flags |= DestinyBallFlags.HasMiniBalls;
        }
        if (collision?.Capsules.Count > 0)
        {
            flags |= DestinyBallFlags.HasMiniCapsules;
        }
        WriteBallHeader(writer, body.Id, (byte)NavigationMode.Rigid, body.Radius, body.Position, (byte)flags);
        writer.Write((sbyte)-1);
        if (collision?.Spheres.Count > 0)
        {
            writer.Write(checked((ushort)collision.Spheres.Count));
            foreach (var sphere in collision.Spheres)
            {
                WritePosition(writer, collision.OrientPoint(sphere.Start));
                writer.Write(sphere.Radius);
            }
        }
        if (collision?.Capsules.Count > 0)
        {
            writer.Write(checked((ushort)collision.Capsules.Count));
            foreach (var capsule in collision.Capsules)
            {
                WritePosition(writer, collision.OrientPoint(capsule.Start));
                WritePosition(writer, collision.OrientPoint(capsule.End));
                writer.Write(capsule.Radius);
            }
        }
        return new StaticSlimItem(body);
    }

    internal static BallparkAddition AddObjects(IEnumerable<StaticSpaceObject> objects, int stamp)
    {
        using ArrayPoolBufferWriter<byte> buffer = new();
        using BinaryWriter writer = new(buffer.AsStream());
        writer.Write((byte)0); // DESTINY_FULLSTATE, consumed by AddBalls in partial mode.
        writer.Write(stamp);
        List<SlimItem> slims = [];
        Dictionary<long, ShipDamageState> damage = [];
        foreach (var body in objects)
        {
            slims.Add(WriteObject(writer, body));
            if (body.CynoDeployable?.Health is { } health)
            {
                damage.Add(body.Id, health.DamageState());
            }
            if (StructureDamage(body) is { } structureDamage)
            {
                damage.Add(body.Id, structureDamage);
            }
        }
        return new(buffer.WrittenSpan.ToArray(), slims, damage);
    }

    internal static ShipDamageState? StructureDamage(StaticSpaceObject body) =>
        (body.Structure?.DamageFractions ?? body.SkyhookSilo?.DamageFractions) is { } health
            ? new(health.Shield, 0, health.Armor, health.Structure)
            : null;

    internal static BallparkAddition AddShip(ShipContact ship, int stamp)
    {
        using ArrayPoolBufferWriter<byte> buffer = new();
        using BinaryWriter writer = new(buffer.AsStream());
        writer.Write((byte)0); // AddBalls reads the full-state format in partial mode.
        writer.Write(stamp);
        var slim = WriteShip(writer, ship, stamp);
        var damage = new Dictionary<long, ShipDamageState>();
        if (ship.Health is not null)
        {
            damage[ship.Pilot.ShipId] = ship.Health.DamageState();
        }
        return new(buffer.WrittenSpan.ToArray(), [slim], damage);
    }

    internal static BallparkAddition AddNpcs(IEnumerable<NpcContact> npcs, int stamp)
    {
        using ArrayPoolBufferWriter<byte> buffer = new();
        using BinaryWriter writer = new(buffer.AsStream());
        writer.Write((byte)0);
        writer.Write(stamp);
        var contacts = npcs.ToArray();
        var slims = contacts.Select(n => WriteNpc(writer, n, stamp)).ToList();
        return new(buffer.WrittenSpan.ToArray(), slims, contacts.ToDictionary(n => n.Id, n => n.Health.DamageState()));
    }

    internal static BallparkAddition AddWrecks(IEnumerable<WreckContact> wrecks, int stamp)
    {
        using ArrayPoolBufferWriter<byte> buffer = new();
        using BinaryWriter writer = new(buffer.AsStream());
        writer.Write((byte)0);
        writer.Write(stamp);
        var contacts = wrecks.ToArray();
        var slims = contacts.Select(w => WriteWreck(writer, w)).ToList();
        var damage = contacts
            .Select(wreck => wreck.Orbital?.Health)
            .OfType<ShipHealth>()
            .ToDictionary(health => health.ShipId, health => health.DamageState());
        return new(buffer.WrittenSpan.ToArray(), slims, damage);
    }

    internal static BallparkAddition AddMissiles(IEnumerable<MissileContact> missiles, int stamp)
    {
        using ArrayPoolBufferWriter<byte> buffer = new();
        using BinaryWriter writer = new(buffer.AsStream());
        writer.Write((byte)0);
        writer.Write(stamp);
        var slims = missiles.Select(missile => WriteMissile(writer, missile)).ToList();
        return new(buffer.WrittenSpan.ToArray(), slims, new Dictionary<long, ShipDamageState>());
    }

    internal static BallparkAddition AddMoonSurveyProbe(MoonSurveyProbeBall probe, int stamp)
    {
        using ArrayPoolBufferWriter<byte> buffer = new();
        using BinaryWriter writer = new(buffer.AsStream());
        writer.Write((byte)0);
        writer.Write(stamp);
        var slim = WriteMoonSurveyProbe(writer, probe);
        return new(buffer.WrittenSpan.ToArray(), [slim], new Dictionary<long, ShipDamageState>());
    }

    private static SlimItem WriteMoonSurveyProbe(BinaryWriter writer, MoonSurveyProbeBall probe)
    {
        var motion = probe.Survey.Motion;
        WriteBallHeader(writer, probe.Survey.Id, (byte)NavigationMode.Goto, motion.Radius, probe.Position, (byte)DestinyBallFlags.Free);
        writer.Write(motion.Mass);
        writer.Write((byte)0);
        writer.Write(-1L); // Survey probes carry no shield harmonic.
        writer.Write(probe.CorporationId);
        writer.Write(-1);
        writer.Write(motion.MaximumSpeed);
        WritePosition(writer, motion.Velocity);
        writer.Write(motion.Agility);
        writer.Write(1f);
        writer.Write((sbyte)-1);
        WritePosition(writer, motion.Destination);
        return new MoonSurveyProbeSlimItem(probe);
    }

    private static SlimItem WriteMissile(BinaryWriter writer, MissileContact missile)
    {
        var flight = missile.Flight;
        var drive = flight.Drive;
        MissileFlightRules.Validate(flight);
        float followRange = -(drive.Radius + missile.TargetRadius);
        if (!float.IsFinite(missile.TargetRadius) || missile.TargetRadius < 0 || !float.IsFinite(followRange))
        {
            throw new InvalidDataException("Invalid missile follow range.");
        }
        if (flight.Status != MissileFlightStatus.Flying)
        {
            throw new InvalidDataException("A completed missile cannot enter the ballpark.");
        }
        WriteBallHeader(
            writer,
            missile.Id,
            (byte)(flight.Orphaned ? NavigationMode.Goto : NavigationMode.Missile),
            drive.Radius,
            flight.Position,
            (byte)DestinyBallFlags.Free
        );
        writer.Write(drive.Mass);
        writer.Write((byte)0);
        writer.Write(-1L);
        writer.Write(missile.CorporationId);
        writer.Write(-1);
        writer.Write(drive.MaxVelocity);
        WritePosition(writer, flight.Velocity);
        writer.Write(drive.Agility);
        writer.Write(1f);
        writer.Write((sbyte)-1);
        if (!flight.Orphaned)
        {
            // Carbon Thunkers.cpp mode 5: follow ID/range, launching ball ID,
            // effect stamp, and the current absolute guidance point.
            writer.Write(missile.TargetId);
            writer.Write(followRange);
            writer.Write(missile.SourceShipId);
            writer.Write(missile.LaunchStamp);
        }
        WritePosition(writer, flight.Goto);
        return new MissileSlimItem(missile);
    }

    private static SlimItem WriteWreck(BinaryWriter writer, WreckContact wreck)
    {
        WriteStationaryBall(
            writer,
            wreck.Id,
            wreck.Radius,
            wreck.Position,
            CargoContainerAnchorRules.IsFixed(wreck.AnchorState),
            wreck.Mass,
            wreck.CorporationId
        );
        return WreckSlim(wreck);
    }

    private static void WriteStationaryBall(
        BinaryWriter writer,
        long id,
        float radius,
        SpacePosition position,
        bool fixedInSpace,
        double mass,
        int corporationId
    )
    {
        WriteBallHeader(
            writer,
            id,
            (byte)(fixedInSpace ? NavigationMode.Rigid : NavigationMode.Stop),
            radius,
            position,
            (byte)(fixedInSpace ? DestinyBallFlags.Interactive : DestinyBallFlags.Free | DestinyBallFlags.Interactive)
        );
        if (!fixedInSpace)
        {
            writer.Write(mass);
            writer.Write((byte)0);
            writer.Write(-1L);
            writer.Write(corporationId);
            writer.Write(-1);
            writer.Write(0f);
            WritePosition(writer, SpacePosition.Zero);
            writer.Write(WreckDefinitions.StationaryAgility);
            writer.Write(0f);
        }
        writer.Write((sbyte)-1);
    }

    internal static WreckSlimItem WreckSlim(WreckContact wreck) => new(wreck);

    private static SlimItem WriteNpc(BinaryWriter writer, NpcContact npc, int stamp)
    {
        if (npc.Role is NpcRole.MissionStructure or NpcRole.MilitiaHub or NpcRole.MilitiaObjective)
        {
            // Carbon Thunkers.cpp omits the free-ball fields for rigid mode. Structures
            // retain their entity slim and damage state while remaining fixed local balls.
            var flags = DestinyBallFlags.Massive;
            if (npc.Role is NpcRole.MilitiaHub or NpcRole.MilitiaObjective)
            {
                flags |= DestinyBallFlags.Global;
            }
            WriteBallHeader(writer, npc.Id, (byte)NavigationMode.Rigid, npc.Radius, npc.Position, (byte)flags);
            writer.Write((sbyte)-1);
            return new NpcSlimItem(npc);
        }
        // Entity ships share the free-ball movement layout with player ships.
        // EntityShip fits its graphics turret from the type catalog.
        var course = npc.Navigation;
        var mode =
            npc.Warp is not null ? NavigationMode.Warp
            : course is null || course.State == NpcNavigationState.Idle ? NavigationMode.Stop
            : course.State == NpcNavigationState.Orbiting ? NavigationMode.Orbit
            : course.TargetId != 0 ? NavigationMode.Follow
            : NavigationMode.Goto;
        WriteBallHeader(
            writer,
            npc.Id,
            (byte)mode,
            npc.Radius,
            npc.Position,
            (byte)(
                DestinyBallFlags.Free | DestinyBallFlags.Interactive | (npc.Warp is null ? DestinyBallFlags.Massive : DestinyBallFlags.None)
            )
        );
        writer.Write(npc.Mass);
        writer.Write((byte)0);
        writer.Write(-1L);
        writer.Write(npc.CorporationId);
        writer.Write(-1);
        writer.Write(npc.MaxSpeed);
        WritePosition(writer, course?.Velocity ?? SpacePosition.Zero);
        writer.Write(npc.Agility);
        writer.Write((float)(course?.SpeedFraction ?? 0));
        writer.Write((sbyte)-1);
        if (npc.Warp is { } warp)
        {
            WritePosition(writer, warp.Destination);
            // Without shared motion, the contact's warp age is relative to tick zero.
            // A negative native effect stamp means alignment, not an active warp.
            writer.Write(npc.Stamp == 0 ? stamp + warp.StartStamp : warp.StartStamp);
            writer.Write(warp.Distance);
            writer.Write(0d);
            writer.Write((long)warp.WireFactor);
        }
        else if (course?.TargetId is > 0)
        {
            writer.Write(course.TargetId);
            writer.Write((float)course.FollowRange);
        }
        else if (course?.Destination is { } destination)
        {
            WritePosition(writer, destination);
        }
        return new NpcSlimItem(npc);
    }

    private static SlimItem WriteShip(BinaryWriter writer, ShipContact ship, int stamp)
    {
        var pilot = ship.Pilot;
        var velocity = ship.Velocity;
        var warpTarget = ship.Warp?.Destination ?? ship.AlignTo;
        var mode =
            warpTarget is not null ? NavigationMode.Warp
            : ship.FollowRange.HasValue ? ship.FollowMode
            : ship.Heading is null ? NavigationMode.Stop
            : NavigationMode.Goto;
        // Proper warp temporarily clears the massive flag. Aligning ships still collide.
        var flags =
            DestinyBallFlags.Free
            | (ship.Vacant ? DestinyBallFlags.None : DestinyBallFlags.Interactive)
            | (ship.Warp is null && !ship.Cloaked ? DestinyBallFlags.Massive : DestinyBallFlags.None);
        WriteBallHeader(writer, pilot.ShipId, (byte)mode, pilot.Flight.ShipRadius, pilot.Position!, (byte)flags);
        writer.Write(pilot.Flight.Mass);
        writer.Write(
            (byte)(
                ship.GateCloakUntil != 0 ? DestinyCommand.CloakBall.GateCloakMode
                : ship.Cloaked ? 1
                : 0
            )
        );
        writer.Write(ship.ShieldHarmonic);
        writer.Write(pilot.CorpId);
        writer.Write(pilot.AllianceId ?? -1);
        writer.Write(pilot.Flight.MaxSpeed);
        writer.Write(velocity.X);
        writer.Write(velocity.Y);
        writer.Write(velocity.Z);
        writer.Write(pilot.Flight.Agility);
        writer.Write((float)ship.SpeedFraction);
        writer.Write((sbyte)-1);

        if (warpTarget is not null)
        {
            WritePosition(writer, warpTarget);
            writer.Write(ship.Warp?.StartStamp ?? -(1 + stamp - ship.AlignStamp));
            writer.Write(ship.Warp?.Distance ?? 0d);
            writer.Write(0d); // minRange was already applied when choosing the destination.
            writer.Write((long)(ship.Warp?.WireFactor ?? ship.WarpFactor));
        }
        else if (ship.FollowRange is double range)
        {
            writer.Write((long)ship.FollowTargetId);
            writer.Write((float)range);
        }
        else if (ship.Heading is { } heading)
        {
            WritePosition(writer, ship.DestinationPoint ?? (pilot.Position! + heading * 1e17));
        }

        return new ShipSlimItem(ship);
    }

    private static void WritePosition(BinaryWriter writer, SpacePosition position)
    {
        writer.Write(position.X);
        writer.Write(position.Y);
        writer.Write(position.Z);
    }

    private static void WriteBallHeader(BinaryWriter writer, long id, byte mode, float radius, SpacePosition pos, byte flags)
    {
        writer.Write(id);
        writer.Write(mode);
        writer.Write(radius);
        writer.Write(pos.X);
        writer.Write(pos.Y);
        writer.Write(pos.Z);
        writer.Write(flags);
    }
}
