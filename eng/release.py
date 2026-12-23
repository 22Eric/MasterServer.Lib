"""Validate the dispatch and prepare one group. This script never uploads packages."""
import re
import subprocess
import sys
import urllib.request
import json

from verify_plc import ROOT, INFRA_VERSION, PLC_VERSION, LOGGING, INFRASTRUCTURE, RELEASE_PLC


def plan(mode, group, version):
    if group not in ("infrastructure", "plc"):
        raise ValueError("Invalid package group")
    infra = group == "infrastructure"
    expected = INFRA_VERSION if infra else PLC_VERSION
    if mode == "publish":
        if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version) or version != expected:
            raise ValueError(f"Expected release version {expected}")
    elif mode not in ("verify", "verify-auth") or version:
        raise ValueError("Verification requires an empty version and a valid mode")
    return ("--infrastructure-release" if infra else "--release",
            INFRASTRUCTURE if infra else RELEASE_PLC, expected)


def main(mode, group, version):
    flag, packages, expected = plan(mode, group, version)
    if group == "plc":
        url = f"https://api.nuget.org/v3-flatcontainer/{LOGGING.lower()}/index.json"
        with urllib.request.urlopen(url, timeout=30) as response:
            if INFRA_VERSION not in json.load(response)["versions"]:
                raise SystemExit(f"{LOGGING} {INFRA_VERSION} must be available on NuGet.org")
    subprocess.run([sys.executable, "eng/verify_plc.py", flag, "release"], cwd=ROOT, check=True)
    files = {p.name for p in (ROOT / "release").iterdir()}
    if files != {f"{pkg}.{expected}.nupkg" for pkg in packages}:
        raise SystemExit("Unexpected release artifact set")
    print(f"{mode}: {group} {expected}, verified {len(files)} packages")


if __name__ == "__main__":
    main(*sys.argv[1:])
