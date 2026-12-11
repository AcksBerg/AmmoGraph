#!/usr/bin/env python3
"""Verify Phase 1.2 evidence captured from a disposable EFT menu."""
import argparse
import re
from collections import Counter
from pathlib import Path


SUPPORTED = {
    "front plate and mixed order", "rear plate", "side plate on armored rig",
    "eyes shield down", "repair buff and native magazine", "eyes shield up",
    "armored mask", "unarmored arm redistribution", "pellets 0 percent",
    "pellets 50 percent", "pellets 100 percent", "30-round plated magazine",
    "native fragment probe on arm", "native fragment probe on plate",
}
UNSUPPORTED = {"unsupported zone", "incompatible magazine", "missing required attachment", "foreign patch conflict"}


def require(condition, message):
    if not condition:
        raise SystemExit("FAIL " + message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--mode", choices=("stock", "repeat", "modded", "transition", "cancel", "failed"), default="stock")
    args = parser.parse_args()
    log = args.log.read_text(encoding="utf-8", errors="replace")
    jobs = 2 if args.mode == "repeat" else 1
    require(log.count("Unity cleanup confirmed") == jobs, "owned scenes and targets destroyed")
    require(log.count("Real inventory/profile health observation unchanged. Live health was observed.") == jobs,
            "live player state preserved")
    if args.mode in {"cancel", "failed"}:
        require("Phase 1.2 disposal leases 1/1 scenes 1" in log, "active native flight cleaned up")
        marker = "Diagnostic cancelled." if args.mode == "cancel" else "Phase 1.2 injected exception"
        require(marker in log, f"{args.mode} outcome observed")
    elif args.mode == "transition":
        require("inventory transition: ContextLost, check True, runs 1, cartridges 0" in log and "leases 1/1" in log,
                "real inventory navigation cancelled a live projectile")
    else:
        matches = re.findall(r"Phase 1\.2 (.+?): (Completed|Unsupported), check True, runs (\d+), "
                             r"cartridges (\d+), kills (\d+), fragments (\d+), leases (\d+)/(\d+)", log)
        require(Counter(name for name, *_ in matches) == Counter({name: jobs for name in SUPPORTED | UNSUPPORTED}),
                "each production scenario completed its expected check")
        for name, outcome, runs, cartridges, _, _, leases, released in matches:
            require(leases == released, f"{name} balanced projectile release")
            if name in SUPPORTED:
                require(outcome == "Completed" and runs == "10", f"{name} ten supported runs")
                if name == "30-round plated magazine" and args.mode != "modded":
                    require(cartridges == "300", "ten complete 30-round magazines")
            else:
                require(outcome == "Unsupported", f"{name} explicit unsupported result")
        shield_class, damage = (4, 63) if args.mode == "modded" else (5, 59)
        require(re.search(rf"eyes shield down: .*first loaded damage {damage}.*mod_equipment/{shield_class}:25\.00->24\.00", log),
                "effective loaded ammunition and armor values")
        require(log.count("owned event leaks 0") == jobs, "owned durability notifications contained")
    print("Phase 1.2 log checks passed (" + args.mode + ")")


if __name__ == "__main__":
    main()
