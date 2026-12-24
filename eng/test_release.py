import unittest

from release import plan, ROOT, INFRA_VERSION, PLC_VERSION


class ReleaseTests(unittest.TestCase):
    def test_request_modes(self):
        for group, version, count in [("plc", PLC_VERSION, 5), ("infrastructure", INFRA_VERSION, 4)]:
            _, names, selected = plan("publish", group, version)
            self.assertEqual(selected, version)
            self.assertEqual(len(names), count)
            self.assertNotIn("MasterServer.Lib.Plc.Opc", names)
            for mode in ("verify", "verify-auth"):
                self.assertEqual(plan(mode, group, "")[1], names)
                with self.assertRaises(ValueError):
                    plan(mode, group, version)
            for invalid in ("", " ", "0.0.0", version + "/.."):
                with self.assertRaises(ValueError):
                    plan("publish", group, invalid)
        with self.assertRaises(ValueError):
            plan("publish", "opc", PLC_VERSION)
        with self.assertRaises(ValueError):
            plan("other", "plc", "")

    def test_dispatch_version_does_not_set_msbuild_version(self):
        workflow = (ROOT / ".github/workflows/publish-nuget.yml").read_text("utf-8")
        # MSBuild treats environment variable names as case-insensitive properties.
        self.assertNotRegex(workflow, r"(?im)^\s*version\s*:")
        self.assertIn('DISPATCH_VERSION: ${{ inputs.publish_version }}', workflow)
        self.assertIn('eng/release.py "$MODE" "$GROUP" "$DISPATCH_VERSION"', workflow)

    def test_credential_boundaries(self):
        workflow = (ROOT / ".github/workflows/publish-nuget.yml").read_text("utf-8")
        verify, rest = workflow.split("\n  verify-auth:\n")
        auth, publish = rest.split("\n  publish:\n")
        self.assertNotIn("id-token:", verify)
        self.assertNotIn("NuGet/login", verify)
        self.assertIn("inputs.operation == 'verify-auth' && inputs.publish_version == ''", auth)
        self.assertNotIn("download-artifact", auth)
        self.assertNotIn("nuget push", auth)
        self.assertIn("inputs.operation == 'publish' && inputs.publish_version != ''", publish)
        self.assertEqual(workflow.count("dotnet nuget push"), 1)
        for job in (auth, publish):
            self.assertIn("environment: nuget", job)
            self.assertIn("needs: verify", job)
            self.assertNotIn("checkout@", job)
        for group in ("plc", "infrastructure"):
            packages = plan("verify", group, "")[1]
            ids = " ".join(name.removeprefix("MasterServer.Lib.") for name in packages)
            self.assertIn(f"{group}) ids=({ids})", publish)
