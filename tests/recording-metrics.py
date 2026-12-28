"""Summarize measured process counters and decoded frame count from RecordingSoak."""
import csv
import json
import math
import os
from pathlib import Path
import re
import sys

root = Path(sys.argv[1])
with (root / "samples.csv").open(encoding="utf-8-sig") as stream:
    samples = [{k: float(v) for k, v in row.items()} for row in csv.DictReader(stream)]
summary = (root / "summary.txt").read_text(encoding="utf-8-sig")
values = {k: float(v) for k, v in re.findall(r"(\w+)=([\d.]+)", summary)}
frames = int(re.findall(r"(?m)^frame=(\d+)", (root / "decode.log").read_text())[-1])
assert frames == round(values["duration"] * 30), (frames, values)


def stats(numbers):
    ordered = sorted(numbers)
    return {str(p): round(ordered[math.ceil(len(ordered)*p/100)-1], 3) for p in (50, 95, 100)}


cpus = os.cpu_count() or 1
data = {
    "source": "FFmpeg testsrc2 1920x1080 30fps; no desktop, audio or camera",
    "sample_count": len(samples),
    "decoded_frames": frames,
    "clock_difference_ms": round(values["duration"] * 1000 - values["wallMs"], 1),
    "logical_processors": cpus,
    "cpu_percent": stats((b["cpuMs"]-a["cpuMs"])*100/cpus/(b["ms"]-a["ms"])
                         for a, b in zip(samples, samples[1:])),
    "private_mib": stats(row["privateBytes"]/1048576 for row in samples),
    "gdi": stats(row["gdi"] for row in samples),
    "handles": stats(row["handles"] for row in samples),
    "peak_part_bytes_sampled": max(s["bytes"] for s in samples),
    "export_bytes": (root / "sample.mp4").stat().st_size,
    **values,
}
report = json.dumps(data, indent=2)
(root / "metrics.json").write_text(report, encoding="utf-8")
print(report)
