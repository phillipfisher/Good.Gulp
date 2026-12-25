#!/usr/bin/env python3
import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import tempfile
import unittest
from unittest.mock import patch

s = importlib.util.spec_from_file_location("assets", Path(__file__).with_name("app-store-assets.py"))
m = importlib.util.module_from_spec(s)
s.loader.exec_module(m)
SIZES = {"iphone": (1320, 2868), "ipad": (2064, 2752)}


def png(size):
    return b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR" + struct.pack(">II", *size) + b"\x08\x02\x00\x00\x00"


class Tests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.provenance = {"version": "1.0", "reviewedRun": "run", "sourceSha": "abc", "sha256": {}}
        (self.root / "listing.json").write_text(json.dumps({"version": "1.0"}))
        for device, size in SIZES.items():
            path = self.root / "assets" / device / "1.png"
            path.parent.mkdir(parents=True)
            path.write_bytes(png(size))
            self.provenance["sha256"][f"{device}/1.png"] = hashlib.sha256(png(size)).hexdigest()
        self.save()
        p = patch.object(m, "ROOT", self.root)
        p.start()
        self.addCleanup(p.stop)

    def save(self):
        (self.root / "assets/provenance.json").write_text(json.dumps(self.provenance))

    def reference(self, size, groups):
        dim = {"minWidth": size[0], "maxWidth": size[0], "minHeight": size[1], "maxHeight": size[1]}
        return {"imageSpecs": [{"specId": "spec", "dimensions": dim, "fileExtensions": [".png"], "maxFileSize": 10000000}],
                "features": [{"featureId": "APP_STORE_VERSIONS", "placementPolicies": [{"placementType": m.SCREEN, "groupLimits": [{"groupIds": groups, "maxCount": 10}]}]}],
                "placementTypes": [{"placementTypeId": m.SCREEN, "acceptsAssetCategories": [m.SCREEN_CAT],
                                    "specMappings": [{"placementGroupId": g, "specs": ["spec"]} for g in groups]}]}

    def test_only_reviewed_pictures(self):
        self.assertEqual([a["device"] for a in m.load_assets()], ["iphone", "ipad"])
        (self.root / "assets/ipad/2.png").write_bytes(png(SIZES["ipad"]))
        with self.assertRaisesRegex(ValueError, "reviewed"):
            m.load_assets()

    def test_other_version_or_size_rejected(self):
        self.provenance["version"] = "0.9"
        self.save()
        with self.assertRaises(ValueError):
            m.load_assets()
        self.provenance["version"] = "1.0"
        self.save()
        (self.root / "assets/iphone/1.png").write_bytes(png((100, 100)))
        with self.assertRaises(ValueError):
            m.load_assets()

    def test_routing(self):
        iphone, ipad = m.load_assets()
        groups = ["IPHONE_DYNAMIC_ISLAND_LARGE_PROFILE", "IPHONE_DYNAMIC_ISLAND_MEDIUM_PROFILE", "IPAD_LARGE_PROFILE", "IPAD_SMALL_PROFILE"]
        for asset, group in ((iphone, groups[0]), (ipad, groups[2])):
            ref = self.reference(SIZES[asset["device"]], groups)
            self.assertEqual(m.targets(ref, asset), [(m.SCREEN, group, {"spec"}, 10)])
            ref["placementTypes"][0]["specMappings"] = []
            with self.assertRaises(ValueError):
                m.targets(ref, asset)

    def sync(self, current, apply):
        api = unittest.mock.Mock()
        api.list.return_value = [{"id": "old", "attributes": {"referenceName": "someone else's"}}]
        library = {"type": "appAssetLibraries", "id": "l"}
        sizes = self.reference(SIZES["iphone"], ["IPHONE_LARGE", "IPAD_LARGE"])
        sizes["imageSpecs"][0]["dimensions"] = {"minWidth": 1, "maxWidth": 9999, "minHeight": 1, "maxHeight": 9999}
        with patch.object(m, "preflight", return_value=({"type": "x", "id": "v"}, library, sizes)), patch.object(m, "placements", return_value=current):
            m.sync(api, {}, m.load_assets(), apply)
        return api

    def test_preview_changes_nothing(self):
        self.sync([], False).request.assert_not_called()

    def test_other_pictures_are_never_replaced(self):
        with self.assertRaisesRegex(ValueError, "will not overwrite"):
            self.sync([{"id": "p", "relationships": {"image": m.relationship("appAssetLibraryImages", "old")}}], True)

    def test_upload_requires_exact_ranges(self):
        with self.assertRaises(ValueError):
            m.upload_parts(b"123", [{"offset": 0, "length": 2}])


if __name__ == "__main__":
    unittest.main()
