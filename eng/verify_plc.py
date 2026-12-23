"""Build and exercise the same offline PLC tests as a developer and a NuGet consumer."""
import argparse
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[1]
CORE = "MasterServer.Lib.Plc"
TESTS = CORE + ".Tests"
SCOPE = ET.parse(ROOT / "eng/scope.props")
REPOSITORY = SCOPE.findtext(".//RepositoryUrl")
PRIVATE_TESTS = SCOPE.findtext(".//IncludePrivateTests") == "true"
DRIVERS = ("Modbus", "ModbusRtu", "Mc", "S7Net") + (("Opc",) if PRIVATE_TESTS else ())
PROTOCOLS = ("MC", "ModbusTcp", "ModbusRtu", "OPCUA", "S7") if PRIVATE_TESTS else ()
PLC_PACKAGES = [CORE, *(f"{CORE}.{driver}" for driver in DRIVERS)]
PRIVATE_OPC = CORE + ".Opc"
RELEASE_PLC = [CORE, CORE + ".Modbus", CORE + ".ModbusRtu", CORE + ".Mc", CORE + ".S7Net"]
LOGGING = "MasterServer.Lib.Logging"
INFRASTRUCTURE = [LOGGING, "MasterServer.Lib.Ioc", LOGGING + ".NLog", "MasterServer.Lib.Utils"]
PACKAGES = PLC_PACKAGES + INFRASTRUCTURE
NUGET = "https://api.nuget.org/v3/index.json"
PARENTS = {child: CORE for child in PLC_PACKAGES[1:]}
PARENTS[CORE + ".ModbusRtu"] = CORE + ".Modbus"
PARENTS.update({child: LOGGING for child in (CORE, "MasterServer.Lib.Ioc", LOGGING + ".NLog")})


def project_version(name):
    return ET.parse(ROOT / name / f"{name}.csproj").findtext(".//VersionPrefix")


PLC_VERSION = project_version(CORE)
INFRA_VERSION = project_version(LOGGING)


def package_version(name):
    return PLC_VERSION if name in PLC_PACKAGES else INFRA_VERSION


def assembly_path(name):
    framework = "netstandard2.1" if name == "MasterServer.Lib.Utils" else "netstandard2.0"
    return f"lib/{framework}/{name}.dll"


def dotnet(*args):
    subprocess.run(["dotnet", *args], cwd=ROOT, check=True)


def write_config(path, dependencies, feed):
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="dependencies", value=dependencies)
    ET.SubElement(sources, "add", key="candidate", value=str(feed))
    mapping = ET.SubElement(config, "packageSourceMapping")
    default = ET.SubElement(mapping, "packageSource", key="dependencies")
    ET.SubElement(default, "package", pattern="*")
    candidates = ET.SubElement(mapping, "packageSource", key="candidate")
    for name in PACKAGES:
        ET.SubElement(candidates, "package", pattern=name)
    ET.ElementTree(config).write(path, encoding="utf-8", xml_declaration=True)


def check_graph(artifacts, project, kind, feed):
    assets = artifacts / "obj" / project / "project.assets.json"
    libraries = json.loads(assets.read_text(encoding="utf-8-sig"))["libraries"]
    internal = {key: lib["type"] for key, lib in libraries.items() if key.startswith("MasterServer.Lib.")}
    print(project, internal, flush=True)
    if any(value != kind for value in internal.values()):
        raise SystemExit(f"{project}: mixed source and package dependencies")
    for name in PACKAGES:
        version = package_version(name)
        key = f"{name}/{version}"
        if key not in internal:
            raise SystemExit(f"{project}: missing {key}")
        output = artifacts / "bin" / project / "release" / f"{name}.dll"
        if kind == "project":
            if output.read_bytes() != (artifacts / "bin" / name / "release" / output.name).read_bytes():
                raise SystemExit(f"{project}: unexpected source assembly for {key}")
        else:
            package = feed / f"{name}.{version}.nupkg"
            # Compare the actual nupkg. NuGet's assets hash can exclude repository signatures.
            restored = artifacts.parent / "cache" / libraries[key]["path"] / package.name.lower()
            if restored.read_bytes() != package.read_bytes():
                raise SystemExit(f"{project}: restored a different copy of {key}")
            with ZipFile(package) as archive:
                if output.read_bytes() != archive.read(assembly_path(name)):
                    raise SystemExit(f"{project}: unexpected assembly for {key}")


def check_materials(archive, name, metadata, commit):
    license_file = "PRIVATE-OPC.txt" if name == PRIVATE_OPC else "LICENSE"
    license_node = metadata.find("{*}license")
    repo = metadata.find("{*}repository")
    if (license_node is None or license_node.get("type") != "file" or license_node.text != license_file
            or metadata.findtext("{*}authors") != "dengjianhua"
            or metadata.findtext("{*}readme") != "README.md"
            or metadata.findtext("{*}projectUrl", "").rstrip("/") != REPOSITORY
            or repo is None or repo.get("type") != "git" or repo.get("url") != REPOSITORY
            or repo.get("commit") != commit):
        raise SystemExit(f"Invalid license, attribution or repository metadata: {name}")
    docs = {"LICENSE": ROOT / "LICENSE", "THIRD-PARTY-NOTICES.md": ROOT / "THIRD-PARTY-NOTICES.md",
            "README.md": ROOT / name / "README.md"}
    if name == PRIVATE_OPC:
        docs[license_file] = ROOT / name / license_file
    expected = {*docs, "_rels/.rels", "[Content_Types].xml", f"{name}.nuspec", assembly_path(name)}
    files = archive.namelist()
    extra = set(files) - expected
    if (len(files) != len(expected) + 1 or len(extra) != 1 or not expected.issubset(files)
            or not re.fullmatch(r"package/services/metadata/core-properties/(?:[0-9a-f]{32}|nuget)\.psmdcp", extra.pop())):
        raise SystemExit(f"Unexpected or missing package files: {name} {set(files) ^ expected}")
    for filename, path in docs.items():
        if archive.read(filename) != path.read_bytes():
            raise SystemExit(f"Changed package document: {name}/{filename}")
    if name != PRIVATE_OPC:
        notices = archive.read("THIRD-PARTY-NOTICES.md").decode("utf-8")
        for dep in metadata.findall(".//{*}dependency"):
            package = dep.get("id")
            if package.startswith("MasterServer.Lib."):
                if package not in RELEASE_PLC + INFRASTRUCTURE:
                    raise SystemExit(f"Private dependency: {name}/{package}")
            elif f"/packages/{package}/{dep.get('version')})" not in notices:
                raise SystemExit(f"Missing dependency notice: {name}/{package}")


def check_packages(source, feed, commit):
    feed.mkdir()
    for name in PACKAGES:
        version = package_version(name)
        package = source / "package" / "release" / f"{name}.{version}.nupkg"
        with ZipFile(package) as archive:
            metadata = ET.fromstring(archive.read(f"{name}.nuspec")).find("{*}metadata")
            if metadata.findtext("{*}id") != name or metadata.findtext("{*}version") != version:
                raise SystemExit(f"Package identity mismatch: {name}")
            check_materials(archive, name, metadata, commit)
            if name in PARENTS:
                parent = PARENTS[name]
                dependency = metadata.find(f".//{{*}}dependency[@id='{parent}']")
                if dependency is None or dependency.get("version") != package_version(parent):
                    raise SystemExit(f"{name}: expected dependency on {parent} {package_version(parent)}")
            tested = source / "bin" / TESTS / "release" / f"{name}.dll"
            if archive.read(assembly_path(name)) != tested.read_bytes():
                raise SystemExit(f"Untested assembly: {name}")
        shutil.copyfile(package, feed / package.name)


def verify(work, kind, local_source, commit):
    source = kind == "project"
    artifacts = work / kind
    feed = work / "feed"
    example = "Test" if source else "Test使用Nuget依赖"
    dependencies = str(local_source) if local_source else NUGET
    options = ["-c", "Release", f"-p:ArtifactsPath={artifacts}", "-m:1", "--disable-build-servers"]
    if source:
        options.extend([f"-p:RepositoryCommit={commit}", f"-p:RepositoryUrl={REPOSITORY}",
                        f"-p:VerifyPrivateOpc={PRIVATE_TESTS}"])
    else:
        # Never resolve a same-version release from the user's global package folder.
        config = work / "NuGet.Config"
        write_config(config, dependencies, feed)
        options.extend([f"-p:PlcPackageVersion={PLC_VERSION}", f"-p:InfrastructureVersion={INFRA_VERSION}",
                        f"-p:RestoreConfigFile={config}",
                        f"-p:RestorePackagesPath={work / 'cache'}"])
    if local_source:
        options.append("-p:NuGetAudit=false")

    for project in ((TESTS, example) if PRIVATE_TESTS else (TESTS,)):
        restore = ["--source", dependencies] if source else []
        dotnet("build", project, *options, *restore)
        check_graph(artifacts, project, kind, feed)

    dotnet("test", TESTS, *options, "--no-build", "--no-restore",
           "--results-directory", artifacts, "--logger", "trx;LogFileName=tests.trx")
    results = ET.parse(artifacts / "tests.trx").findall(".//{*}UnitTestResult")
    if not results or any(result.get("outcome") != "Passed" for result in results):
        raise SystemExit(f"{kind}: missing, skipped or failed tests")

    for protocol in PROTOCOLS:
        dotnet(artifacts / "bin" / example / "release" / f"{example}.dll", protocol)
    return sorted(result.attrib["testName"] for result in results)


def check_published_logging(work, dependency_source):
    # Restore the published logging dependency in isolation before submitting the PLC group.
    project = work / "CheckLogging.csproj"
    project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageDownload Include="{LOGGING}" Version="[{INFRA_VERSION}]" /></ItemGroup>
</Project>""", encoding="utf-8")
    print(f"Checking availability of {LOGGING} {INFRA_VERSION} before PLC publication", flush=True)
    dotnet("restore", project, "--source", dependency_source or NUGET, "--packages", work / "published",
           "--no-http-cache", "--disable-build-servers", "-p:NuGetAudit=false", "-m:1")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dependency-source", type=Path, help="Local folder with all non-PLC dependencies")
    parser.add_argument("--release", type=Path, help="New directory for the five eligible PLC packages")
    parser.add_argument("--infrastructure-release", type=Path, help="New directory for verified infrastructure packages")
    args = parser.parse_args()
    local_source = args.dependency_source.resolve(strict=True) if args.dependency_source else None
    version = PLC_VERSION
    if os.getenv("REQUESTED_VERSION", "") not in ("", version):
        raise SystemExit(f"Requested version must match {version}")
    if "PACKAGE_IDS" in os.environ and os.environ["PACKAGE_IDS"].split() != RELEASE_PLC:
        raise SystemExit("Workflow package order differs from the verified set")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    if os.getenv("GITHUB_REPOSITORY") and REPOSITORY != "https://github.com/" + os.environ["GITHUB_REPOSITORY"]:
        raise SystemExit("Workflow repository differs from the package source")
    if os.getenv("GITHUB_SHA", commit) != commit:
        raise SystemExit("Checkout differs from GITHUB_SHA")

    # Keep paths short on Windows and separate from normal obj/Release builds.
    scratch = ROOT / TESTS / "obj"
    scratch.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=scratch, prefix="verify-") as temp:
        work = Path(temp)
        if os.getenv("REQUESTED_VERSION"):
            check_published_logging(work, local_source)
        tests = verify(work, "project", local_source, commit)
        check_packages(work / "project", work / "feed", commit)
        restore = ["--source", local_source, "-p:NuGetAudit=false"] if local_source else []
        dotnet("build", "eng/CheckSources", "-c", "Release", f"-p:ArtifactsPath={work / 'audit'}", *restore)
        dotnet(work / "audit/bin/CheckSources/release/CheckSources.dll",
               *(work / "project/bin" / TESTS / "release" / f"{name}.dll"
                 for name in RELEASE_PLC + INFRASTRUCTURE))
        if tests != verify(work, "package", local_source, commit):
            raise SystemExit("Test cases differ between source and NuGet")
        for destination, names in ((args.release, RELEASE_PLC), (args.infrastructure_release, INFRASTRUCTURE)):
            if destination:
                destination.mkdir(parents=True)
                for name in names:
                    package = work / "feed" / f"{name}.{package_version(name)}.nupkg"
                    shutil.copyfile(package, destination / package.name)
        print(f"PLC {version}, infrastructure {INFRA_VERSION}: {len(tests)} tests and {len(PROTOCOLS)} configurations passed in both modes.")


if __name__ == "__main__":
    main()
