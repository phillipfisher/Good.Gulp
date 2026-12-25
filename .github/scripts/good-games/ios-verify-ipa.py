"""Check the compiled bundle before uploading; fail on missing IPA or wrong identity."""
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import zipfile

out = Path("build/ios/GoodGulp.ipa")
if not out.is_file():
    raise SystemExit(f"Godot did not produce {out}.")
with zipfile.ZipFile(out) as archive:
    names = [n for n in archive.namelist()
             if n.startswith("Payload/") and n.endswith(".app/Info.plist") and n.count("/") == 2]
    if len(names) != 1:
        raise SystemExit("Could not identify a single root app inside the IPA.")
    info = plistlib.loads(archive.read(names[0]))
    for key, expected in (("CFBundleIdentifier", os.environ["APP_BUNDLE_ID"]),
                          ("CFBundleShortVersionString", os.environ["APP_VERSION"]),
                          ("CFBundleVersion", os.environ["APP_BUILD_NUMBER"])):
        if info.get(key) != expected:
            raise SystemExit(f"IPA {key} is {info.get(key)!r}, expected {expected!r}.")
    app_path = names[0].removesuffix("/Info.plist")
    if app_path + "/embedded.mobileprovision" not in archive.namelist() or "iPhoneOS" not in info.get("CFBundleSupportedPlatforms", []):
        raise SystemExit("IPA is not an installed-profile iOS device build.")

expanded = Path(os.environ["RUNNER_TEMP"]) / "goodgulp-ipa-check"
subprocess.run(["ditto", "-x", "-k", str(out), str(expanded)], check=True)
app = expanded / app_path
subprocess.run(["codesign", "--verify", "--deep", "--strict", str(app)], check=True)
profile = subprocess.check_output(["security", "cms", "-D", "-i", str(app / "embedded.mobileprovision")])
data = plistlib.loads(profile)
if data["UUID"] != os.environ["PROFILE_UUID"]:
    raise SystemExit("IPA embedded an unexpected provisioning profile.")
if not any((app / "Frameworks").glob("GoodGulp*.framework/GoodGulp*")):
    raise SystemExit("The IPA lacks the compiled C# code.")
if not (app / "PrivacyInfo.xcprivacy").is_file():
    raise SystemExit("The IPA lacks the privacy manifest.")
entitlements = plistlib.loads(subprocess.check_output(["codesign", "-d", "--entitlements", "-", "--xml", str(app)]))
if os.environ["APP_GROUP_ID"] not in entitlements.get("com.apple.security.application-groups", []):
    raise SystemExit("The signed app lacks the App Group, so it could not see the family.")
shutil.rmtree(expanded)
print(f"Verified signed {info['CFBundleIdentifier']} {info['CFBundleShortVersionString']} ({info['CFBundleVersion']}).")
