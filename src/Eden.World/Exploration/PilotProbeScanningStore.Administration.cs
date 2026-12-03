using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Runtime;

namespace Eden.World.Exploration;

internal sealed partial class PilotProbeScanningStore
{
    public IReadOnlyList<ScanProbe> OverrideExpiry(long pilotId, long durationMilliseconds, long now)
    {
        if (durationMilliseconds is < 0 or > ProbeScanRules.MaximumQaDurationMilliseconds)
        {
            throw new InvalidDataException("Choose a probe duration from the QA range.");
        }
        long expiresAt = checked(now + durationMilliseconds * TimeSpan.TicksPerMillisecond);
        using var owner = QualityAssuranceWorld.Enter();
        return Write(
            pilotId,
            (world, catalog) =>
            {
                var pilot = Pilot(world, catalog, pilotId, now);
                int system = SystemId(pilot, catalog);
                var probes = world
                    .Filter<SavedScanProbe>(probe => probe.PilotId == pilotId && probe.SystemId == system && probe.ExpiresAt > now)
                    .OrderBy(probe => probe.Id)
                    .ToArray();
                foreach (var probe in probes)
                {
                    probe.ExpiresAt = expiresAt;
                }
                return probes.Select(probe => Read(probe, now)).ToArray();
            }
        );
    }

    public IReadOnlyList<ProbeScanResult> ResolveForQualityAssurance(long pilotId, ProbeSignatureSelection selection, long now) =>
        LiveWorld.Execute(
            database.Path,
            () => ResolveForQualityAssuranceOwned(pilotId, selection, now),
            nameof(ResolveForQualityAssurance)
        );

    private ProbeScanResult[] ResolveForQualityAssuranceOwned(long pilotId, ProbeSignatureSelection selection, long now)
    {
        using var owner = QualityAssuranceWorld.Enter();
        using var movement = database.EnterMovement();
        var selected = CurrentSignatures(pilotId, now).Where(selection.Includes).OrderBy(site => site.Id).ToArray();
        return Write(
            pilotId,
            (world, catalog) =>
            {
                int system = SystemId(Pilot(world, catalog, pilotId, now), catalog);
                var results = new List<ProbeScanResult>();
                foreach (var site in selected.Where(site => Available(world, catalog, pilotId, site.Id, system, now)))
                {
                    ResolveSignature(world, pilotId, site);
                    results.Add(new(site, 1, site.Position, 0));
                }
                return results.ToArray();
            }
        );
    }

    private LiveWorld QualityAssuranceWorld =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("QA scanner commands require a running world.");
}
