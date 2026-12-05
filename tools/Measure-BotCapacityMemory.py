"""Sample a Linux replay cgroup or summarize a saved sustained/admission replay offline.

    python tools/Measure-BotCapacityMemory.py sample /sys/fs/cgroup/<replay> memory.jsonl --seconds 1500
    python tools/Measure-BotCapacityMemory.py report throughput.json summary.json --resources memory.jsonl

Run the sampler in a separate process outside the measured cgroup. Use a new output path for each run.
An existing HostCram resources.log may also be supplied. Old reports need --start-utc (actual UTC at the
start of timed measurement) for wall-clock alignment. Without it, cgroup samples retain their own timeline.
All memory values are bytes. Kernel file_dirty and file_writeback are subsets of file. Pressure totals are
microseconds and event counters are cumulative. Peaks in memory.peak cover the lifetime of the cgroup.
"""

import argparse
import json
import math
import re
import statistics
import time
from datetime import datetime, timezone
from pathlib import Path


def utc(text):
    # .NET writes fractional ticks. Python datetime stores whole microseconds.
    value = datetime.fromisoformat(re.sub(r"(\.\d{6})\d+", r"\1", text).replace("Z", "+00:00"))
    if value.tzinfo is None:
        raise ValueError(f"UTC offset missing in {text!r}")
    return value.astimezone(timezone.utc)


def read_optional(directory, name):
    try:
        return (directory / name).read_text(encoding="ascii").strip()
    except FileNotFoundError:
        return None


def sample_cgroup(directory):
    current = int((directory / "memory.current").read_text(encoding="ascii"))
    values = {"utc": datetime.now(timezone.utc).isoformat(), "cgroup_bytes": current}
    for name, key in (
        ("memory.peak", "cgroup_lifetime_peak_bytes"),
        ("memory.max", "cgroup_limit_bytes"),
        ("memory.swap.current", "cgroup_swap_bytes"),
    ):
        data = read_optional(directory, name)
        if data and data != "max":
            values[key] = int(data)
    stats = dict(line.split() for line in (directory / "memory.stat").read_text(encoding="ascii").splitlines())
    for key in ("anon", "file", "kernel", "file_dirty", "file_writeback"):
        if key in stats:
            values[f"cgroup_{key}_bytes"] = int(stats[key])
    for line in (directory / "memory.events").read_text(encoding="ascii").splitlines():
        key, count = line.split()
        values[f"events_{key}"] = int(count)
    for resource in ("memory", "io"):
        for line in (read_optional(directory, f"{resource}.pressure") or "").splitlines():
            category, *fields = line.split()
            pressure = dict(field.split("=") for field in fields)
            values[f"pressure_{resource}_{category}_us"] = int(pressure["total"])
    return values


def sample(args):
    if not math.isfinite(args.interval) or args.interval <= 0 or not math.isfinite(args.seconds) or args.seconds <= 0:
        raise ValueError("Sampling interval and duration must be positive and finite.")
    first = sample_cgroup(args.cgroup)
    with args.output.open("x", encoding="utf-8") as stream:
        started = time.monotonic()
        record = first
        while True:
            print(json.dumps(record), file=stream, flush=True)
            remaining = args.seconds - (time.monotonic() - started)
            if remaining <= 0:
                return
            time.sleep(min(remaining, args.interval))
            record = sample_cgroup(args.cgroup)


def resources(path):
    with path.open(encoding="utf-8-sig") as stream:
        for number, line in enumerate(stream, 1):
            if not line.strip():
                continue
            if line.lstrip().startswith("{"):
                record = json.loads(line)
            else:
                # The dedicated HostCram runner writes one space-delimited line with comma-delimited counters.
                stamp, _, tail = line.strip().partition(" ")
                fields = dict(re.findall(r"([\w.]+)=(.*?)(?=\s+[\w.]+=|$)", tail))
                current = fields.get("memory.current", "").rstrip(",")
                if not current.isdecimal():
                    raise ValueError(f"{path}:{number}: unrecognized cgroup record.")
                record = {"utc": stamp, "cgroup_bytes": int(current)}
                peak = fields.get("memory.peak", "").rstrip(",")
                if peak.isdecimal():
                    record["cgroup_lifetime_peak_bytes"] = int(peak)
                swap = fields.get("memory.swap.current", "").rstrip(",")
                if swap.isdecimal():
                    record["cgroup_swap_bytes"] = int(swap)
                counters = dict(re.findall(r"(\w+) (\d+)", fields.get("memory.events", "")))
                record.update({f"events_{key}": int(value) for key, value in counters.items()})
                stats = dict(re.findall(r"(\w+) (\d+)", fields.get("memory.stat", "")))
                for key in ("anon", "file", "kernel", "file_dirty", "file_writeback"):
                    if key in stats:
                        record[f"cgroup_{key}_bytes"] = int(stats[key])
            utc(record["utc"])
            if not isinstance(record.get("cgroup_bytes"), int):
                raise ValueError(f"{path}:{number}: missing numeric cgroup_bytes.")
            yield record


def stage(seconds, warmup, end):
    if seconds is None:
        return "unaligned"
    if seconds < 0:
        return "before_measurement"
    if seconds > end:
        return "after_measurement"
    return "warmup" if seconds <= warmup else "steady"


def normalize_replay(replay):
    rows = []
    admission = replay.get("Admission") or replay.get("admission") or {}
    for sample in admission.get("Samples", []):
        rows.append({
            "source": "replay", "stage": "admission", "stage_seconds": sample["Seconds"],
            "scheduled": sample["Scheduled"], "saved": sample["Saved"], "working_set_bytes": sample["WorkingSetBytes"],
            "process_lifetime_peak_bytes": sample["PeakWorkingSetBytes"],
        })
    fields = {
        "WorkingSetBytes": "working_set_bytes", "BytesAfterFullCollection": "last_full_gc_live_bytes",
        "LastFullCollectionIndex": "last_full_gc_index", "GcCommittedBytes": "gc_commit_bytes",
        "GcHardLimitBytes": "gc_limit_bytes", "ScheduledAgents": "scheduled", "PeakWorkingSetBytes": "process_lifetime_peak_bytes",
    }
    warmup = replay.get("WarmupSeconds", 30)
    for sample in replay.get("Samples", []):
        seconds = sample["Seconds"]
        row = {"source": "replay", "stage": "warmup" if seconds <= warmup else "steady", "measurement_seconds": seconds}
        row.update({key: sample[name] for name, key in fields.items() if sample.get(name) is not None})
        if row.get("last_full_gc_index") == 0:
            row.pop("last_full_gc_live_bytes", None)
        population = sample.get("Runtime", {}).get("Population", {})
        if population.get("Agents") is not None:
            row["saved"] = population["Agents"]
        rows.append(row)
    if not rows:
        raise ValueError("Missing sustained and admission samples in the replay report.")
    return rows


def summarize(rows):
    result = {"samples": len(rows)}
    for field in sorted({key for row in rows for key in row}):
        values = [row[field] for row in rows if field in row]
        if field.endswith("_bytes") or field in ("saved", "scheduled"):
            result[field] = {"median": statistics.median(values), "peak": max(values)}
        elif field.startswith(("events_", "pressure_")):
            # A reset or a single observation cannot support a counter delta.
            reset = any(right < left for left, right in zip(values, values[1:]))
            delta = values[-1] - values[0] if len(values) > 1 and not reset else None
            result[field] = {"start": values[0], "end": values[-1], "delta": delta}
    return result


def report(args):
    replay = json.loads(args.replay.read_text(encoding="utf-8-sig"))
    replay_rows = normalize_replay(replay)
    timed = replay.get("Samples", [])
    start = args.start_utc or replay.get("MeasurementWallStartedAtUtc")
    start = utc(start) if start else None
    end = max((sample["Seconds"] for sample in timed), default=0)
    if start and replay.get("MeasurementWallEndedAtUtc"):
        end = (utc(replay["MeasurementWallEndedAtUtc"]) - start).total_seconds()
        if end < 0:
            raise ValueError("Measurement end precedes its start.")
    resource_rows = list(resources(args.resources)) if args.resources else []
    for row in resource_rows:
        seconds = (utc(row["utc"]) - start).total_seconds() if start and timed else None
        row.update(source="cgroup", stage=stage(seconds, replay.get("WarmupSeconds", 30), end), measurement_seconds=seconds)
    if any(utc(b["utc"]) < utc(a["utc"]) for a, b in zip(resource_rows, resource_rows[1:])):
        raise ValueError("Resource timestamps appear out of order.")
    groups = {}
    for row in replay_rows + resource_rows:
        groups.setdefault((row["source"], row["stage"]), []).append(row)
    events = []
    if timed and replay.get("MeasurementStartedAt"):
        clock_start = utc(replay["MeasurementStartedAt"])
        for checkpoint in replay.get("TimedCheckpoints", []):
            elapsed = (utc(checkpoint["CompletedAt"]) - clock_start).total_seconds()
            events.append({"generation": checkpoint["Generation"], "completion_measurement_seconds": elapsed})
    output = {
        "replay": str(args.replay), "resources": str(args.resources) if args.resources else None,
        "measurement_wall_started_at_utc": start.isoformat() if start else None,
        "warmup_seconds": replay.get("WarmupSeconds"), "minimum_scheduled": replay.get("MinimumScheduled"),
        "completed_actions": replay.get("CompletedDuringReplay"), "checkpoints": events,
        "summary": {f"{source}/{phase}": summarize(rows) for (source, phase), rows in groups.items()},
        "cgroup_entire_capture": summarize(resource_rows) if resource_rows else None, "samples": replay_rows + resource_rows,
    }
    with args.output.open("x", encoding="utf-8") as stream:
        json.dump(output, stream, indent=2, allow_nan=False)
        stream.write("\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    collect = commands.add_parser("sample", help="Sample one Linux cgroup v2 directory to JSONL.")
    collect.add_argument("cgroup", type=Path)
    collect.add_argument("output", type=Path)
    collect.add_argument("--interval", type=float, default=1, help="Sampling interval in seconds (default 1).")
    collect.add_argument("--seconds", type=float, required=True, help="Maximum duration in seconds.")
    analyze = commands.add_parser("report", help="Normalize one saved replay, optionally with cgroup readings.")
    analyze.add_argument("replay", type=Path)
    analyze.add_argument("output", type=Path)
    analyze.add_argument("--resources", type=Path, help="JSONL from sample or a historical HostCram resources.log.")
    analyze.add_argument("--start-utc", help="Measured real wall-clock timestamp overriding the report's UTC measurement origin.")
    args = parser.parse_args()
    try:
        (sample if args.command == "sample" else report)(args)
    except (ValueError, OSError, KeyError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
