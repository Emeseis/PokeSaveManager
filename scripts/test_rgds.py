import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import rgds


class DeviceTests(unittest.TestCase):
    def setUp(self):
        output = patch("builtins.print")
        output.start()
        self.addCleanup(output.stop)
        self.calls = []
        self.outputs = {
            ("getprop", "ro.gammaos.device"): "anbernicrgds",
            ("getprop", "ro.gammaos.variant"): "core",
            ("getprop", "ro.gammaos.build.version"): "1.5.2",
            ("dumpsys", "display"): "mDisplayId=0\nmDisplayId=2",
            ("dumpsys", "window", "displays"): "Display: mDisplayId=2\nDisplay: mDisplayId=0\n"
                f"mCurrentFocus=Window{{1 u0 {rgds.PACKAGE}/.MainActivity}}",
        }

    def adb(self, *args):
        self.calls.append(args)
        return self.outputs.get(args[1:], "")

    def test_status_is_read_only_and_focus_is_per_display(self):
        self.assertFalse(rgds.inspect(self.adb)["upper_focus"])
        self.assertTrue(all(c[0] == "shell" and c[1] in ("getprop", "pm", "dumpsys") for c in self.calls))
        self.outputs[("dumpsys", "window", "displays")] = (
            f"Display: mDisplayId=2\n mCurrentFocus=Window{{1 u0 {rgds.PACKAGE}/.MainActivity}}")
        self.assertTrue(rgds.inspect(self.adb)["upper_focus"])

    def test_wrong_firmware_or_display_aborts(self):
        for key in list(self.outputs)[:4]:
            with self.subTest(key=key), patch.dict(self.outputs, {key: "unexpected"}):
                with self.assertRaises(RuntimeError):
                    rgds.deploy(self.adb, "install", None)
        self.assertFalse(any(c[0] == "install" for c in self.calls))

    def test_no_grant_to_missing_app(self):
        with self.assertRaises(RuntimeError):
            rgds.deploy(self.adb, "grant", None)

    def test_cancel_or_state_change_blocks_install(self):
        def change(_):
            self.outputs[("getprop", "sys.gammaos.nano.menu_active")] = "1"
            return "INSTALL"

        with tempfile.TemporaryDirectory() as folder, patch.object(Path, "home", return_value=Path(folder)), \
                patch.object(rgds, "verify", return_value="cert"):
            for answer in (lambda _: "", change):
                with patch("builtins.input", side_effect=answer), self.assertRaises(RuntimeError):
                    rgds.deploy(self.adb, "install", "demo.apk")
        self.assertFalse(any(c[0] == "install" for c in self.calls))

    def test_install_and_grant_are_independent(self):
        def device(*args):
            self.calls.append(args)
            if args[0] == "install":
                self.outputs[("pm", "list", "packages", rgds.PACKAGE)] = "package:" + rgds.PACKAGE
                self.outputs[("appops", "get", rgds.PACKAGE, rgds.OP)] = "No operations."
                return "Success"
            if args[1:3] == ("appops", "set"):
                self.outputs[("appops", "get", rgds.PACKAGE, rgds.OP)] = rgds.OP + ": allow"
                return ""
            return self.outputs.get(args[1:], "")

        with tempfile.TemporaryDirectory() as folder, patch.object(Path, "home", return_value=Path(folder)), \
                patch.object(rgds, "verify", return_value="cert"), \
                patch("builtins.input", side_effect=["INSTALL", "GRANT"]):
            rgds.deploy(device, "install", "demo.apk")
            self.assertEqual(rgds.inspect(device)["storage"], "default")
            rgds.deploy(device, "grant", None)
            self.assertEqual(rgds.inspect(device)["storage"], "allow")
            self.assertEqual(len(list(Path(folder).glob("*/after.json"))), 2)
        self.assertEqual([c for c in self.calls if c[0] == "install"], [("install", "demo.apk")])
        self.assertFalse(any("setprop" in c for c in self.calls))

    def test_update_refuses_other_signer(self):
        self.outputs[("pm", "list", "packages", rgds.PACKAGE)] = "package:" + rgds.PACKAGE
        self.outputs[("pm", "path", rgds.PACKAGE)] = "package:/data/app/base.apk"
        with tempfile.TemporaryDirectory() as folder, patch.object(Path, "home", return_value=Path(folder)), \
                patch.object(rgds, "verify", side_effect=["new", "old"]), self.assertRaisesRegex(RuntimeError, "key mismatch"):
            rgds.deploy(self.adb, "install", "demo.apk")
        self.assertFalse(any(c[0] == "install" for c in self.calls))
