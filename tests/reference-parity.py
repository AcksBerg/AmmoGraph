"""Capture or compare localized AmmoGraph reference datasets on a disposable SPT instance."""

import argparse
import json
from pathlib import Path
import ssl
from time import perf_counter
from urllib.error import HTTPError
from urllib.parse import quote, urlsplit
from urllib.request import Request, urlopen


ROUTE = "/ammograph/client/v1/reference"


def capture(backend, profile, ca, output):
    if urlsplit(backend).hostname not in {"127.0.0.1", "localhost", "::1"}:
        raise ValueError("The reference witness requires a disposable loopback server")
    if not profile.is_file():
        raise ValueError("A registered disposable profile is required")
    context = ssl.create_default_context(cafile=str(ca))
    output.mkdir(parents=True, exist_ok=False)
    timings = {}

    def request(locale, tag=None):
        url = f"{backend.rstrip('/')}{ROUTE}?locale={quote(locale, safe='')}"
        headers = {"Cookie": "PHPSESSID=" + profile.stem}
        if tag:
            headers["If-None-Match"] = tag
        start = perf_counter()
        try:
            response = urlopen(Request(url, headers=headers), context=context, timeout=12)
        except HTTPError as error:
            if error.code != 304:
                raise
            response = error
        with response:
            body = response.read()
            return response.status, response.headers.get("ETag"), body, (perf_counter() - start) * 1000

    status, _, first, _ = request("en")
    assert status == 200
    languages = [language["id"] for language in json.loads(first)["languages"]]
    for locale in languages:
        status, etag, body, elapsed = request(locale)
        data = json.loads(body)
        assert status == 200 and data["language"] == locale and data["ammunition"]
        assert etag == '"' + data["revision"] + '"'
        repeated_status, repeated_etag, repeated, repeated_elapsed = request(locale)
        assert repeated_status == 200 and repeated_etag == etag and repeated == body
        cached_status, _, cached, cached_elapsed = request(locale, etag)
        assert cached_status == 304 and not cached
        timings[locale] = {"first_ms": elapsed, "repeated_ms": repeated_elapsed, "conditional_ms": cached_elapsed,
                           "bytes": len(body)}
        (output / f"{locale}.json").write_bytes(body)
    (output / "timings.json").write_text(json.dumps(timings, indent=2) + "\n")
    print(f"Captured {len(languages)} locales with stable payloads, ETags and conditional responses")


def compare(before, after):
    names = {path.name for path in before.glob("*.json") if path.name != "timings.json"}
    assert names and names == {path.name for path in after.glob("*.json") if path.name != "timings.json"}
    for name in sorted(names):
        original, candidate = [json.loads((root / name).read_bytes()) for root in (before, after)]
        versions = [dataset.pop("serverVersion") for dataset in (original, candidate)]
        for dataset in (original, candidate):
            dataset.pop("revision")
        changed = sorted(key for key in original.keys() | candidate.keys() if original.get(key) != candidate.get(key))
        if changed:
            raise SystemExit(f"{name} contains unapproved payload changes in {', '.join(changed)}")
        variants = original["ammunition"]
        stk = sum(len(ammo["referenceShotsToKill"]) for ammo in variants)
        print(f"{name}: {len(variants)} variants, {stk} reference STK states, {versions[0]} → {versions[1]}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    reader = commands.add_parser("capture")
    reader.add_argument("backend")
    reader.add_argument("profile", type=Path)
    reader.add_argument("ca", type=Path)
    reader.add_argument("output", type=Path)
    diff = commands.add_parser("compare")
    diff.add_argument("before", type=Path)
    diff.add_argument("after", type=Path)
    args = parser.parse_args()
    if args.command == "capture":
        capture(args.backend, args.profile, args.ca, args.output)
    else:
        compare(args.before, args.after)


if __name__ == "__main__":
    main()
