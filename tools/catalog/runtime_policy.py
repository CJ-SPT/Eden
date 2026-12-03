"""Enforce the catalog storage boundary for ordinary source consumers."""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
BOUNDARIES = {
    "src/Eden.Data/Catalog/Entities.cs": "Installed-record storage and typed deserialization models.",
    "src/Eden.World/Catalog/CatalogDbContext.cs": "Catalog context, writable fixtures and generated lookup adapters.",
    "src/Eden.World/Catalog/CatalogDungeonReads.cs": "Typed dungeon catalog summary and room-object palette projections.",
    "src/Eden.World/Catalog/CatalogFittingReads.cs": "Typed core projections and explicit writable fixture reads.",
    "src/Eden.World/Catalog/CatalogGeographyReads.cs": "Typed geography projections and writable fixture reads.",
    "src/Eden.World/Catalog/CatalogConnectionScope.cs": "Operation-owned read-only catalog connection transport.",
    "src/Eden.World/Catalog/CatalogProvider.cs": "Shared bounded source loading, indexes and administration pages.",
    "src/Eden.World/Catalog/CatalogProvider.Geography.cs": "Shared indexed location loading.",
    "src/Eden.World/Catalog/CatalogProvider.Runtime.cs": "Host-startup typed catalog projection.",
    "src/Eden.World/Catalog/CatalogRuntimeSources.cs": "Host-startup source payload materialization.",
    "src/Eden.World/Catalog/CatalogSource.cs": "Generated source mappings and full source verification.",
    "src/Eden.World/Catalog/CatalogSources.cs": "Installed catalog build/provenance verification.",
    "src/Eden.World/Skills/SkillCatalogProjection.cs": "Explicit skill package projection: read-only original, isolated writable catalog image.",
    "src/Eden.World/Modding/TravelRouteProjection.cs": "Explicit travel package projection into an isolated writable catalog image.",
    "src/Eden.World/Modding/SystemSecurityProjection.cs": "Explicit system security projection into an isolated writable catalog image.",
    "src/Eden.World/Fittings/HullSupportAudit.cs": "Explicit offline hull verification/export tool.",
    "src/Eden.World/Fittings/ShipContentAudit.cs": "Explicit offline ship/module coverage inventory using production validators.",
    "src/Eden.Server/Program.cs": "Explicit offline catalog creation and verification commands.",
}
WORLD_TRANSPORT = {
    "src/Eden.World/Storage/WorldWipe.cs": "Stopped-host maintenance of detached final checkpoints with verified pre-wipe backups.",
    "src/Eden.World/Storage/TrafficConnections.cs": "Owned traffic snapshot files and isolated fitting-validation image transport.",
    "src/Eden.World/Storage/WorldConnections.cs": "Owned world connection plumbing.",
    "src/Eden.World/Storage/WorldDbContext.cs": "World context and detached checkpoint connection plumbing.",
    "src/Eden.World/Storage/WorldDbContext.EconomicProjection.cs": "Projection on the existing owning SQL transaction connection.",
    "src/Eden.World/Runtime/LiveWorld.cs": "Owned world memory image and detached checkpoint transport.",
    "src/Eden.World/Runtime/LiveWorld.Checkpoint.Copy.cs": "Bounded checkpoint copies of the owned world memory image.",
    "src/Eden.World/Runtime/Economy/ResidentEconomy.Checkpoint.cs": "Durable checkpoint rebases on the world memory image under the persistence owner.",
    "src/Eden.World/Runtime/WorldSnapshot.cs": "Detached world checkpoint image transport.",
    "src/Eden.World/Runtime/WorldDatabaseCopy.cs": "Native detached copies of already-owned world connections.",
    "src/Eden.Server/Launcher/LauncherStore.cs": "Authentication persistence through the existing world connection owner.",
}
BOUNDARY_PREFIXES = {
    "src/Eden.World/Storage/Migrations/": "Saved-world upgrades and reference integrity verification.",
    "tests/": "Explicit fixtures, verification and isolated writable catalog tests.",
    "tools/": "Catalog import, migration, generation and verification tooling.",
}
TOKENS = re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|\$*"{3,}[\s\S]*?"{3,}|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"')
ENTITIES = set(re.findall(r"public sealed class (\w+)",
                         (ROOT / "src/Eden.Data/Catalog/Entities.cs").read_text(encoding="utf-8-sig")))
RAW_MODELS = {"SourceRecord", "SourceDataset", "SourceDifference", "SourceOverlap"}


def boundary(path):
    path = path.replace("\\", "/")
    return BOUNDARIES.get(path) or next((reason for prefix, reason in BOUNDARY_PREFIXES.items()
                                        if path.startswith(prefix)), None)


def scan_code(path, text):
    if boundary(path) or path.endswith((".g.cs", ".generated.cs")):
        return []
    code = TOKENS.sub(lambda match: "".join("\n" if character == "\n" else " " for character in match[0]), text)
    contexts = set(re.findall(r"\bCatalogDbContext\s+(\w+)", code))
    contexts.update(re.findall(r"\bvar\s+(\w+)\s*=\s*new\s+CatalogDbContext\b", code))
    aliases = {alias for alias, target in re.findall(
        r"using\s+(\w+)\s*=\s*(?:global::)?Eden\.Data\.Catalog\.(\w+)\s*;", code) if target in ENTITIES}
    patterns = {
        "raw-storage-model": r"\b(?:" + "|".join(sorted(RAW_MODELS)) + r")\b",
        "direct-catalog-set": r"\.\s*Set\s*<\s*(?:global::)?(?:Eden\.Data\.Catalog\.)?(?:"
                              + "|".join(sorted(ENTITIES | aliases)) + r")\s*>",
        "retired-raw-reader": r"\.\s*FindSource\s*\(",
    }
    if path not in WORLD_TRANSPORT:
        patterns["unowned-sqlite-connection"] = r"\bSqliteConnection\b"
    if contexts:
        names = "|".join(re.escape(name) for name in sorted(contexts))
        patterns["catalog-database-bypass"] = r"\b(?:" + names + r")\s*\.\s*Database\b"
        patterns["direct-source-view"] = r"\.\s*(?:Query|Get)\s*\(\s*(?:" + names + r")\b"
    problems = []
    lines = text.splitlines()
    for kind, pattern in patterns.items():
        for match in re.finditer(pattern, code):
            line = code.count("\n", 0, match.start()) + 1
            problems.append({"path": path, "line": line, "rule": kind, "text": lines[line - 1].strip()})
    return sorted(problems, key=lambda problem: (problem["path"], problem["line"], problem["rule"]))


def violations(root=ROOT):
    problems = []
    for path in sorted((root / "src").rglob("*.cs")):
        if {"obj", "bin"}.intersection(path.parts):
            continue
        problems.extend(scan_code(path.relative_to(root).as_posix(), path.read_text(encoding="utf-8-sig")))
    return problems


def runtime_source_violations(root):
    catalog = root / "src/Eden.World/Catalog"
    generated = (catalog / "CatalogData.g.cs").read_text(encoding="utf-8-sig")
    definitions = {}
    for source, body in re.findall(r"public static class (Client|Sde|Index)\s*\{(.*?)(?=\n    \})", generated, re.S):
        for name, dataset in re.findall(r'\b(\w+)\s*=\s*new\("([^"]+)"\);', body):
            definitions[source, name] = dataset
    manifest = (catalog / "CatalogRuntimeSources.cs").read_text(encoding="utf-8-sig").split("private readonly", 1)[0]
    names = set(re.findall(r'"((?:client|sde|index)/[^"]+)"', manifest))
    problems = []
    for project in ("Eden.World", "Eden.Server"):
        for file in sorted((root / "src" / project).rglob("*.cs")):
            if {"obj", "bin"}.intersection(file.parts) or file.name.endswith(".g.cs"):
                continue
            for number, line in enumerate(file.read_text(encoding="utf-8-sig").splitlines(), 1):
                for key in re.findall(r"\bCatalogData\.(Client|Sde|Index)\.(\w+)\b", line):
                    if definitions[key] not in names:
                        problems.append({"path": file.relative_to(root).as_posix(), "line": number,
                                         "rule": "unprepared-runtime-source", "text": line.strip()})
    return problems


if __name__ == "__main__":
    problems = violations() + runtime_source_violations(ROOT)
    for problem in problems:
        print(f"{problem['path']}:{problem['line']}: {problem['rule']}: {problem['text']}")
    if problems:
        raise SystemExit(1)
    print("Catalog access policy passed: ordinary consumers use shared typed access.")
