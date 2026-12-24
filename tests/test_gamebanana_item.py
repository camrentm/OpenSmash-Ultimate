"""What "Browse mods" installs and removes: a sound or a tool is asked for in its own section of GameBanana, and
removing a mod takes every folder that came with it. A made-up GameBanana: nothing is downloaded."""
import io
import json
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stdout
from unittest import mock

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools"))
import mods  # noqa: E402
import os_mods  # noqa: E402


class Answer(io.BytesIO):
    headers = {}


class Install(unittest.TestCase):
    def install(self, item):
        """(the page asked for, what is noted about the mod)"""
        asked, noted = [], []
        data = {"_sName": "Bell", "_aFiles": [{"_idRow": 7, "_sFile": "bell.zip", "_sDownloadUrl": "https://example.invalid/bell"}]}
        with mock.patch.object(mods, "gamebanana_get", lambda path: (asked.append(path), (data, None))[1]), \
                mock.patch.object(mods.urllib.request, "urlopen", lambda *a, **k: Answer(b"zip")), \
                mock.patch.object(mods, "install", lambda tree, path, name, meta: noted.append(meta) or ["Bell"]):
            self.assertEqual(mods.gamebanana_install(None, item, "7"), ["Bell"])
        return asked[0].split("?")[0], noted[0]

    def test_a_mod(self):
        for item in (123, "123"):   # (the other callers have a number)
            page, meta = self.install(item)
            self.assertEqual(page, "/Mod/123")
            self.assertEqual(meta["gamebanana"], 123)
            self.assertNotIn("gamebanana_item", meta)

    def test_a_sound_has_a_number_of_its_own(self):
        page, meta = self.install("Sound/123")
        self.assertEqual(page, "/Sound/123")
        self.assertEqual(meta["gamebanana_item"], "Sound/123")
        self.assertNotIn("gamebanana", meta)   # (or update checks would ask for mod 123)

    def test_anything_else_is_refused(self):
        for item in ("Member/1", "../1", "Sound/", ""):
            with self.assertRaises(mods.Error):
                mods.gamebanana_install(None, item)


class Remove(unittest.TestCase):
    def test_every_folder_of_the_mod(self):
        with tempfile.TemporaryDirectory() as root:
            folder = os.path.join(root, "mods")
            state = {"Pack - One": {"gamebanana": 5}, "Pack - Two": {"gamebanana": 5}, "Other": {"gamebanana": 6},
                     "Bell": {"gamebanana_item": "Sound/5"}}
            for name in state:
                os.makedirs(os.path.join(folder, name))
            with open(os.path.join(folder, "mods.json"), "w", encoding="utf-8") as f:
                json.dump({"order": list(state), "mods": state}, f)
            with mock.patch.object(os_mods, "ROOT", root), mock.patch.object(mods, "apply"), redirect_stdout(io.StringIO()) as said:
                self.assertEqual(os_mods.main(["os_mods.py", "remove-id", "5"]), 0, said)
                self.assertEqual(sorted(n for n in os.listdir(folder) if n != "mods.json"), ["Bell", "Other"])
                self.assertEqual(os_mods.main(["os_mods.py", "remove-id", "Sound/5"]), 0)
                self.assertEqual(os_mods.main(["os_mods.py", "remove-id", "Sound/5"]), 1)
            self.assertEqual(sorted(n for n in os.listdir(folder) if n != "mods.json"), ["Other"])


if __name__ == "__main__":
    unittest.main()
