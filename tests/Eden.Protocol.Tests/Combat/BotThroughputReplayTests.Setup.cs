using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Capsuleers;
using Eden.World.Capsuleers;
using Eden.World.Configuration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed partial class ServerPerformanceReplayTests
{
    private sealed record FixtureCareer(string Career, int Saved, int Admitted, int AdmittedWithJobs);

    private static string? ThroughputFixtureOutput(int? target, int timeout, int observers, bool admissionOnly)
    {
        if (Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_FIXTURE_OUTPUT") is not { } output)
        {
            return null;
        }
        if (target is not > 0 || timeout <= 0 || observers != 1 || admissionOnly)
        {
            throw new InvalidOperationException("Fixture preparation requires a positive roster target and timeout, and one observer.");
        }
        string path = Path.GetFullPath(output);
        if (Path.Exists(path))
        {
            throw new IOException($"The fixture output already exists: {path}");
        }
        return path;
    }

    private static void PublishThroughputFixture(
        string directory,
        string destination,
        string source,
        DateTimeOffset replayClock,
        decimal trafficMultiplier,
        int target
    )
    {
        string worldFile = Path.Combine(directory, "world.sqlite");
        List<FixtureCareer> careers = [];
        int communities;
        using (
            SqliteConnection database = new(
                new SqliteConnectionStringBuilder
                {
                    DataSource = worldFile,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false,
                }.ToString()
            )
        )
        {
            database.Open();
            using var query = database.CreateCommand();
            query.CommandText = """
                SELECT a.Career, count(*), count(*) FILTER (WHERE s.PilotId IS NULL),
                       count(j.PilotId) FILTER (WHERE s.PilotId IS NULL)
                FROM WorldCapsuleerAgent a
                LEFT JOIN WorldCapsuleerSuspension s ON s.PilotId = a.PilotId
                LEFT JOIN WorldCapsuleerJob j ON j.PilotId = a.PilotId
                GROUP BY a.Career
                ORDER BY a.Career
                """;
            using (var rows = query.ExecuteReader())
            {
                while (rows.Read())
                {
                    careers.Add(new(((CapsuleerCareer)rows.GetInt32(0)).ToString(), rows.GetInt32(1), rows.GetInt32(2), rows.GetInt32(3)));
                }
            }
            query.CommandText = "SELECT count(DISTINCT CommunitySystemId) FROM WorldCapsuleerAgent";
            communities = Convert.ToInt32(query.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        int admitted = careers.Sum(career => career.Admitted);
        Assert.True(admitted >= target, $"Reopened fixture has only {admitted} of {target} admitted pilots.");
        Assert.Equal(admitted, careers.Sum(career => career.AdmittedWithJobs));
        string checksum;
        using (var data = File.OpenRead(worldFile))
        {
            checksum = Convert.ToHexString(SHA256.HashData(data));
        }
        File.WriteAllText(
            Path.Combine(directory, "fixture.json"),
            JsonSerializer.Serialize(
                new
                {
                    Source = Path.GetFullPath(source),
                    ReplayClock = replayClock,
                    CreatedAtUtc = DateTimeOffset.UtcNow,
                    Target = target,
                    Admitted = admitted,
                    Communities = communities,
                    TrafficMultiplier = trafficMultiplier,
                    WorldBytes = new FileInfo(worldFile).Length,
                    WorldSha256 = checksum,
                    Careers = careers,
                }
            )
        );
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        Directory.Move(directory, destination);
    }

    private sealed record ThroughputObserver(long PilotId, long AccountId);

    private sealed class ThroughputRoaming
    {
        private static readonly long SampleInterval = TimeSpan.FromSeconds(5).Ticks;
        private readonly HashSet<int> _systems = [];
        private long? _sampledAt;
        private long _pilotTicks;
        private long _totalTicks;
        private int _pilots;

        public int DistinctNullsecSystems => _systems.Count;
        public double NullsecRoamingPilotHours => _pilotTicks / (double)TimeSpan.TicksPerHour;
        public double SampleHours => _totalTicks / (double)TimeSpan.TicksPerHour;

        internal void Sample(LiveWorld live, WorldDatabase database, long elapsed, bool force = false)
        {
            long interval = elapsed - (_sampledAt ?? elapsed);
            if (_sampledAt.HasValue && !force && interval < SampleInterval)
            {
                return;
            }
            _pilotTicks += interval * _pilots;
            _totalTicks += interval;
            _sampledAt = elapsed;
            _pilots = 0;
            using var owner = live.EnterPersistence("replay roaming coverage");
            var checkpoints = live.HaulerCheckpoints.Values.Concat(
                live.ProjectedHaulers.Values.Where(row => !live.HaulerCheckpoints.ContainsKey(row.PilotId))
            );
            foreach (var row in checkpoints)
            {
                var work = row.Work;
                if (
                    !work.Retreating
                    && (
                        work is { RouteDirection: > 0, Journey.NullsecWork: NullsecExpeditionWork.Roaming }
                        || work.Gang is { Phase: RoamingGangPhase.Hunting }
                        || work.Ratting?.Patrol is { Kind: PatrolKind.Roam or PatrolKind.Transit }
                    )
                    && (live.CapsuleerJobs.ContainsKey(row.PilotId) || live.ProjectedCapsuleerJobs.ContainsKey(row.PilotId))
                    && live.Economy.Peek<SavedCapsuleerSuspension>(row.PilotId) is null
                    && live.Economy.Peek<FlightPosition>(work.ShipId) is { SystemId: int system }
                    && database.Catalog.SystemContentSecurity(system) is <= 0
                )
                {
                    _systems.Add(system);
                    _pilots++;
                }
            }
        }
    }

    private static void ConfigureThroughputWorld(WorldDatabase database, TimeProvider clock, string progress)
    {
        string? cap = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_ACTIVE_PILOT_CAP");
        string? checkpoint = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_CHECKPOINT_SECONDS");
        string? density = Environment.GetEnvironmentVariable("EDEN_BOT_REPLAY_TRAFFIC_MULTIPLIER");
        bool? earnedPvpShips = ThroughputSwitch("EDEN_BOT_REPLAY_EARNED_PVP");
        bool? fundRefits = ThroughputSwitch("EDEN_BOT_REPLAY_FUND_REFITS");
        if (cap is null && checkpoint is null && density is null && earnedPvpShips is null && fundRefits is null)
        {
            return;
        }

        WorldConfigurationStore store = new(database, clock);
        var state = store.Read();
        var draft = state.Active.Draft;
        int activePilotCap = cap is null ? draft.Settings.Capsuleers.ActivePilotCap : int.Parse(cap, CultureInfo.InvariantCulture);
        int checkpointSeconds = checkpoint is null
            ? draft.Settings.Simulation.CheckpointSeconds
            : int.Parse(checkpoint, CultureInfo.InvariantCulture);
        var capsuleers = draft.Settings.Capsuleers with
        {
            ActivePilotCap = activePilotCap,
            TrafficMultiplier = density is null
                ? draft.Settings.Capsuleers.TrafficMultiplier
                : decimal.Parse(density, CultureInfo.InvariantCulture),
            EarnedPvpShips = earnedPvpShips ?? draft.Settings.Capsuleers.EarnedPvpShips,
            FundRefits = fundRefits ?? draft.Settings.Capsuleers.FundRefits,
        };
        var settings = draft.Settings with
        {
            Capsuleers = capsuleers,
            Simulation = draft.Settings.Simulation with { CheckpointSeconds = checkpointSeconds },
        };
        store.Save(state.Generation, draft with { Settings = settings }, "Throughput replay");
        WorldConfigurationStore.Activate(database, clock);
        if (cap is not null || density is not null)
        {
            CapsuleerPopulationActivation.Apply(database, clock);
        }
        Assert.Equal(activePilotCap, database.Settings.Capsuleers.ActivePilotCap);
        Assert.Equal(capsuleers.TrafficMultiplier, database.Settings.Capsuleers.TrafficMultiplier);
        Assert.Equal(capsuleers.EarnedPvpShips, database.Settings.Capsuleers.EarnedPvpShips);
        Assert.Equal(capsuleers.FundRefits, database.Settings.Capsuleers.FundRefits);
        Assert.Equal(checkpointSeconds, database.Settings.Simulation.CheckpointSeconds);
        File.AppendAllText(
            progress,
            $"Copied world cap={activePilotCap} checkpointSeconds={checkpointSeconds} "
                + $"earnedPvp={capsuleers.EarnedPvpShips} fundRefits={capsuleers.FundRefits}.\n"
        );
    }

    private static bool? ThroughputSwitch(string name) =>
        Environment.GetEnvironmentVariable(name) switch
        {
            null => null,
            "0" => false,
            "1" => true,
            _ => throw new InvalidOperationException($"Set {name} to 0 or 1."),
        };

    private static ThroughputObserver[] PrepareThroughputObservers(
        WorldDatabase database,
        long templatePilot,
        long templateAccount,
        int count,
        IReadOnlyList<int> populatedSystems
    )
    {
        if (count == 0)
        {
            return [];
        }

        using WorldDbContext world = new(database.Path);
        var template = world
            .Pilots.Include(pilot => pilot.ActiveShip)
                .ThenInclude(ship => ship.Position)
            .Single(pilot => pilot.Id == templatePilot && pilot.AccountId == templateAccount);
        var originalShip = template.ActiveShip;
        var primaryStation = database.Catalog.FindStation(originalShip.StationId);
        int? primarySystem = originalShip.Position?.SystemId ?? primaryStation?.SolarSystemId;
        var stations = database.Catalog.Stations.Values.OrderBy(station => station.Id).ToLookup(station => station.SolarSystemId);
        var sites = populatedSystems
            .Where(system => system != primarySystem)
            .Select(system => stations[system].FirstOrDefault())
            .OfType<Eden.Data.Catalog.CatalogStationDefinition>()
            .ToList();
        if (primaryStation is not null && sites.All(station => station.SolarSystemId != primaryStation.SolarSystemId))
        {
            sites.Add(primaryStation);
        }
        if (sites.Count == 0)
        {
            throw new InvalidOperationException("The replay requires at least one station for the additional observers.");
        }

        var account = world.Set<Account>().Find(templateAccount)!;
        var items = world.Set<OwnedItem>().Where(item => item.OwnerId == templatePilot && item.LocationId == originalShip.Id).ToArray();
        var skills = world.Set<PilotSkill>().Where(skill => skill.PilotId == templatePilot).ToArray();
        long nextItem = 9_100_000_000_000;
        List<ThroughputObserver> observers = [];
        for (int index = 0; index < count; index++)
        {
            var station = sites[index % sites.Count];
            double radius = Math.Max(0, database.Catalog.Items.GetValueOrDefault(station.TypeId)?.Radius ?? 0);
            string name = $"Throughput observer {index + 2}";
            var pilot = (Pilot)world.Entry(template).CurrentValues.ToObject();
            pilot.Id = 1_900_010_000 + index;
            pilot.AccountId = 200_010_000 + index;
            pilot.Name = name;
            var ship = (Ship)world.Entry(originalShip).CurrentValues.ToObject();
            ship.Id = 9_000_010_000_000 + index;
            ship.OwnerId = pilot.Id;
            ship.StationId = station.Id;
            ship.StructureId = null;
            ship.StoredInId = null;
            ship.Position = new FlightPosition
            {
                ShipId = ship.Id,
                SystemId = station.SolarSystemId,
                X = station.X + radius + 25_000 + 1_000d * (index / sites.Count),
                Y = station.Y,
                Z = station.Z,
            };
            pilot.ActiveShipId = ship.Id;
            world.AddRange(
                new Account
                {
                    Id = pilot.AccountId,
                    UserName = name,
                    CloneGrade = account.CloneGrade,
                },
                new InventoryOwner { Id = pilot.Id },
                ship,
                pilot
            );
            foreach (var item in items)
            {
                var copy = (OwnedItem)world.Entry(item).CurrentValues.ToObject();
                copy.Id = nextItem++;
                copy.OwnerId = pilot.Id;
                copy.LocationId = ship.Id;
                world.Add(copy);
            }
            world.AddRange(
                skills.Select(skill => new PilotSkill
                {
                    PilotId = pilot.Id,
                    TypeId = skill.TypeId,
                    Points = skill.Points,
                })
            );
            observers.Add(new(pilot.Id, pilot.AccountId));
        }
        world.SaveChanges();
        return observers.ToArray();
    }

    private sealed class ThroughputObservers : IDisposable
    {
        internal List<ReplayPlayer> Players { get; } = [];

        internal ThroughputObservers(ServiceProvider host, TimeProvider clock, ThroughputObserver[] observers, Action<string> report)
        {
            try
            {
                foreach (var observer in observers)
                {
                    Players.Add(new(host, clock, observer.PilotId, observer.AccountId, report));
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            foreach (var player in Players)
            {
                player.Dispose();
            }
        }
    }
}
