"""Write delivery.json from App Store Connect's answer: ios-delivery.py receipt.json delivery.json"""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys

text = Path(sys.argv[1]).read_text(encoding="utf-8")
receipt = json.loads(text[text.index("{"):])  # altool may print a line before its JSON
if receipt.get("product-errors") or not receipt.get("success-message"):
    raise SystemExit("App Store Connect did not confirm the upload.")
uuid = re.search(r"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", json.dumps(receipt.get("details", {})))
report = {
    "sourceSha": subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip(),
    "bundleId": os.environ["APP_BUNDLE_ID"],
    "version": os.environ["APP_VERSION"],
    "build": os.environ["APP_BUILD_NUMBER"],
    "ipaSha256": hashlib.sha256(Path("artifacts/ios/GoodGulp.ipa").read_bytes()).hexdigest(),
    "status": "uploaded",  # Apple still processes it; not reviewed, not released
    "receipt": receipt["success-message"],
    "deliveryId": uuid and uuid[0],
}
Path(sys.argv[2]).write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print(json.dumps(report, indent=2))
