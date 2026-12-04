"""Inspect the read-only reference interface on a running disposable SPT server."""
import argparse
import json
from pathlib import Path
import re
import ssl
import urllib.error
import urllib.parse
import urllib.request


PATH = "/ammograph/client/v1/reference"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("backend", help="SPT backend URL")
    parser.add_argument("--profile", required=True, help="path to a disposable registered SPT profile JSON")
    parser.add_argument("--ca-file", help="trusted SPT CA certificate bundle")
    args = parser.parse_args()
    profile = Path(args.profile)
    if not profile.is_file() or not re.fullmatch(r"[a-fA-F0-9]{24}", profile.stem):
        parser.error("--profile must identify an existing SPT session profile")
    backend = args.backend.rstrip("/")
    if not urllib.parse.urlsplit(backend).hostname:
        parser.error("provide a valid SPT backend URL")
    context = ssl.create_default_context(cafile=args.ca_file)

    def call(path, *, authenticated=True, method="GET", tag=None, session=None):
        headers = {}
        if authenticated:
            headers["Cookie"] = "PHPSESSID=" + (session or profile.stem)
        if tag:
            headers["If-None-Match"] = tag
        request = urllib.request.Request(backend + path, headers=headers, method=method)
        try:
            response = urllib.request.urlopen(request, context=context, timeout=10)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            return response.status, response.headers, response.read()

    def audited_fields():
        character = json.loads(profile.read_text(encoding="utf-8"))["characters"]["pmc"]
        return {key: character[key] for key in ("Inventory", "Health", "Skills")}

    before = audited_fields()
    status, headers, body = call(PATH + "?locale=ge")
    assert status == 200 and headers.get_content_type() == "application/json"
    dataset = json.loads(body)
    assert dataset["interfaceMajor"] == 1 and dataset["interfaceMinor"] >= 0
    assert dataset["language"] == "de" and any(language["id"] == "de" for language in dataset["languages"])
    tag = headers["ETag"]
    assert tag == '"' + dataset["revision"] + '"'
    assert re.fullmatch(r"[a-f0-9]{64}", dataset["revision"])
    assert dataset["ammunition"] and dataset["metrics"]
    assert set(dataset) == {
        "interfaceMajor", "interfaceMinor", "serverVersion", "revision", "language", "minimumSptVersion", "languages",
        "metrics", "ammunition", "armor", "carriers", "defaults", "text",
    }
    cached, _, cached_body = call(PATH + "?locale=de", tag=tag)
    assert cached == 304 and not cached_body
    assert call(PATH, authenticated=False)[0] == 401
    assert call(PATH, session="0" * 24)[0] == 401
    assert call(PATH, method="POST")[0] == 405
    assert call("/ammograph/client/v99/reference")[0] == 426
    assert call(PATH + "?locale=" + "a" * 25)[0] == 400
    fallback_status, fallback_headers, fallback = call(PATH + "?locale=not-supported")
    assert fallback_status == 200 and fallback_headers["ETag"] != tag and json.loads(fallback)["language"] == "en"
    assert call("/AmmoGraph", authenticated=False)[0] == 200
    assert before == audited_fields()
    print(f"Reference and website smoke passed with {len(dataset['ammunition'])} variants, "
          f"{len(dataset['languages'])} locales and unchanged audited profile fields.")


if __name__ == "__main__":
    main()
