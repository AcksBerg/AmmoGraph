#!/usr/bin/env python3
"""Check a complete Phase 1.1 Unity or BepInEx log from a disposable session."""

import argparse
import re
from collections import Counter
from pathlib import Path


SCENARIOS = {
    "stopped plate",
    "plate to soft armor",
    "buckshot cartridge",
    "buckshot into soft armor",
    "native fragmentation",
    "prefab plate to soft armor",
    "prefab exposed eyes",
    "prefab shielded eyes",
    "30-round magazine",
}


def require(condition, message):
    if not condition:
        raise SystemExit("FAIL " + message)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--mode", choices=("stock", "repeat", "modded", "cancel", "failed"), default="stock")
    args = parser.parse_args()
    log = args.log.read_text(encoding="utf-8", errors="replace")
    completed = 2 if args.mode == "repeat" else 1
    require(log.count("Unity cleanup confirmed") == completed, "deferred Unity destruction confirmed")
    require(log.count("Real inventory/profile health observation unchanged. Live health was observed.") == completed,
            "inventory, health and skills stayed unchanged")
    leases = re.findall(r"Phase 1\.1 projectile leases (\d+) released (\d+) peak outstanding (\d+) "
                        r"local rays (\d+) suppressed durability events (\d+) leaked (\d+)", log)
    require(len(leases) == completed and all(int(taken) > 0 and taken == returned and
            int(peak) > 0 and leaked == "0" for taken, returned, peak, _, _, leaked in leases),
            "projectile, trajectory and event cleanup")

    if args.mode == "cancel":
        require("Diagnostic cancelled." in log and "Cancellation detection to deferred cleanup " in log,
                "cancelled with timing and cleanup evidence")
    elif args.mode == "failed":
        require("Phase 1.1 injected exception with a live owned projectile" in log and "Diagnostic failed." in log,
                "exception with a live projectile was handled")
    else:
        require(log.count(f"Phase 1.1 finished supported {10 * len(SCENARIOS)} unsupported 0 failed 0") == completed,
                "all independent runs completed")
        require(all(int(rays) > 0 and int(suppressed) > 0 for _, _, _, rays, suppressed, _ in leases),
                "local queries and intercepted durability notifications were observed")
        counts = Counter(re.findall(r"Phase 1\.1 Supported (.+?) run (\d+)", log))
        require(set(counts) == {(name, str(run)) for name in SCENARIOS for run in range(1, 11)},
                "ten runs for each fixture")
        require(len(re.findall(r"30-round magazine run \d+ cartridges 30 roots 30 released 30", log)) == completed * 10,
                "ten complete magazines with 30 cartridge results")
        require("roots 8 children" in log and re.search(r"native fragmentation.* fragments [2-9]", log),
                "eight native buckshot roots and native bullet fragments")
        require(len(re.findall(r"buckshot into soft armor run \d+ cartridge 2 roots 8", log)) == completed * 10,
                "two native eight-pellet cartridges on each persistent armor and health fixture")
        if args.mode == "modded":
            require(re.search(r"prefab plate to soft armor.*roots 1 children 1 .*"
                              r"656f603f94b480b8a500c0d6 class 4:50\.00->0\.00", log),
                    "depleted plate drops out before the next contact")
        else:
            require(re.search(r"prefab plate to soft armor.*forward False avoid True", log),
                    "native reverse plate contacts are visible")
        require("playersuperior 39 colliders" in log and "bound body 0" in log,
                "player and equipment asset inspection")
        expected_damage, expected_class = (63, 4) if args.mode == "modded" else (59, 5)
        require(re.search(rf"prefab shielded eyes.*loaded damage {expected_damage} .*"
                          rf"5aa7e373e5b5b000137b76f0 class {expected_class}:", log),
                "native projectile and shield used the expected loaded values")
    print("Phase 1.1 log checks passed (" + args.mode + ")")


if __name__ == "__main__":
    main()
