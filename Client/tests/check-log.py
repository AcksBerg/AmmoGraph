#!/usr/bin/env python3
"""Check an EFT Unity or BepInEx log after a Phase 1 menu diagnostic."""

import argparse
from collections import defaultdict
from pathlib import Path
import re


EXPECTED_CONTACTS = {
    "unarmored chest and early death": 2,
    "destroyed arm and immediate redistribution": 2,
    "uncovered eyes with layered helmet": 1,
    "overlapping crown protection, high penetration": 1,
    "overlapping crown protection, stopped projectile": 1,
    "shield covers eyes, repair-reduced durability": 2,
    "integrated soft armor covers chest": 1,
    "armored mask covers eyes": 1,
    "replaceable plate stops projectile": 1,
}
EXPECTED_UNSUPPORTED = {
    "multi-projectile cartridge is rejected explicitly",
    "penetrated plate requires native continuation",
}


def require(condition, message):
    if not condition:
        raise SystemExit(f"FAIL {message}")


def compare_loaded_data(stock, modified):
    def first_shot(log, scenario):
        found = [line for line in log.splitlines() if f"{scenario} run 1 shot 1 ammo " in line]
        require(found, f"missing contact in {scenario}")
        return found[-1]

    def data_values(log):
        chest = first_shot(log, "unarmored chest and early death")
        shield = first_shot(log, "shield covers eyes, repair-reduced durability")
        plate = first_shot(log, "replaceable plate stops projectile")
        damage = re.search(r"loaded damage (\d+) .* contact HP ([\d.]+)", chest)
        armor_class = re.search(r"5aa7e373e5b5b000137b76f0 class (\d+)", shield)
        durability = re.search(r"656f603f94b480b8a500c0d6 class 4 ([\d.]+)->([\d.]+)", plate)
        require(damage and armor_class and durability, "missing loaded fixture values")
        loss = float(durability[1]) - float(durability[2])
        return int(damage[1]), float(damage[2]), int(armor_class[1]), loss

    original = data_values(stock)
    changed = data_values(modified)
    require(original[:3] == (59, 59, 5), "unexpected stock ammunition damage or shield class")
    require(changed[:3] == (63, 63, 4), "changed ammunition damage or shield class did not reach EFT")
    require(original[3] > 0 and abs(changed[3] - 2 * original[3]) < 0.03,
            "steel plate durability loss did not follow doubled loaded material destructibility")
    print("PASS loaded ammunition damage, shield class and material destructibility")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--cancelled", action="store_true")
    mode.add_argument("--stock-log", type=Path, help="compare this changed-data run to a stock log")
    args = parser.parse_args()
    log = args.log.read_text(encoding="utf-8-sig", errors="replace")
    start = log.rfind("Begin out-of-raid checks with 10 runs per scenario.")
    require(start >= 0, "could not find a Phase 1 menu run")
    run = log[start:]
    for marker in (
        "Equipment snapshot probe preserved attachments",
        "Real inventory/profile health observation unchanged. Live health was observed.",
        "Unity cleanup confirmed after deferred destruction.",
    ):
        require(marker in run, f"missing runtime assertion {marker}")

    if args.cancelled:
        require("Diagnostic cancelled." in run, "expected cancellation")
        require("Phase 1 assertions finished" not in run, "diagnostic ran to completion")
        print("PASS cancelled menu run, source state and deferred cleanup")
        return

    require("Phase 1 assertions finished with 0 failures across 11 scenarios." in run, "diagnostic assertions failed")
    contacts = defaultdict(list)
    unsupported = defaultdict(list)
    for line in run.splitlines():
        # Both Unity and BepInEx logs prefix each diagnostic line with the plugin name.
        message = line.split("AmmoGraph.Client Phase 1]", 1)[-1].lstrip()
        match = re.match(r"(.+) run (\d+) shot (\d+) ammo ", message)
        rejection = re.match(r"(.+) verified unsupported path on run (\d+)$", message)
        if match:
            name, number, shot = match.groups()
            contacts[name].append((int(number), int(shot)))
        if rejection:
            name, number = rejection.groups()
            unsupported[name].append(int(number))

    require(contacts.keys() == EXPECTED_CONTACTS.keys(), "unexpected contact scenario set")
    require(unsupported.keys() == EXPECTED_UNSUPPORTED, "unexpected unsupported scenario set")
    for name, count in EXPECTED_CONTACTS.items():
        expected = [(number, shot) for number in range(1, 11) for shot in range(1, count + 1)]
        require(contacts[name] == expected, f"incomplete or reordered observations in {name}")
    for name in EXPECTED_UNSUPPORTED:
        require(unsupported[name] == list(range(1, 11)), f"incomplete rejection checks in {name}")
    print("PASS 90 native runs, 20 explicit rejections, source state and deferred cleanup")
    if args.stock_log:
        compare_loaded_data(args.stock_log.read_text(encoding="utf-8-sig", errors="replace"), run)


if __name__ == "__main__":
    main()
