#!/usr/bin/env python3
"""Sample one Linux EFT host PID and an optional device-wide GPU counter."""

import argparse
import csv
from datetime import datetime, timezone
import os
from pathlib import Path
import sys
import time


def process_sample(pid):
    # The comm field can contain spaces and parentheses.
    stat = (Path("/proc") / str(pid) / "stat").read_text()
    fields = stat.rsplit(")", 1)[1].split()
    state = fields[0]
    ticks = int(fields[11]) + int(fields[12])
    start = int(fields[19])
    resident_pages = int(fields[21])
    return state, ticks, start, resident_pages


def gpu_sample(path):
    if path is not None:
        try:
            value = int(path.read_text().strip())
            if 0 <= value <= 100:
                return value
        except (OSError, ValueError):
            pass
    return "unavailable"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pid", type=int, help="Linux PID for EscapeFromTarkov.exe")
    parser.add_argument("--interval", type=float, default=5.0)
    parser.add_argument("--gpu-counter", type=Path, help="Readable gpu_busy_percent for the GPU in use")
    args = parser.parse_args()
    if args.pid <= 0 or not 1 <= args.interval <= 60:
        parser.error("Use a positive PID and an interval between 1 and 60 seconds")

    writer = csv.writer(sys.stdout)
    writer.writerow(("utc", "monotonic_s", "pid", "state", "cpu_pct_one_core", "rss_b", "gpu_device_pct"))
    previous = None
    clock_ticks = os.sysconf("SC_CLK_TCK")
    page_size = os.sysconf("SC_PAGE_SIZE")
    while True:
        now = time.monotonic()
        utc = datetime.now(timezone.utc).isoformat(timespec="milliseconds")
        try:
            state, ticks, start, pages = process_sample(args.pid)
        except (FileNotFoundError, ProcessLookupError):
            state = "exited" if previous else "pid_unavailable"
        except PermissionError:
            state = "permission_denied"
        else:
            if previous is not None and start != previous[2]:
                state = "pid_reused"
            elif state == "Z":
                state = "zombie"
            else:
                cpu = "unavailable" if previous is None else f"{100 * (ticks - previous[1]) / clock_ticks / (now - previous[0]):.2f}"
                writer.writerow((utc, f"{now:.3f}", args.pid, state, cpu, pages * page_size, gpu_sample(args.gpu_counter)))
                sys.stdout.flush()
                previous = now, ticks, start
                time.sleep(args.interval)
                continue
        writer.writerow((utc, f"{now:.3f}", args.pid, state, "unavailable", "unavailable", "unavailable"))
        sys.stdout.flush()
        return


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
