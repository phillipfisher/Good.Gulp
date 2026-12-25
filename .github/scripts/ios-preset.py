"""Set options of the iOS export preset for this run only: ios-preset.py option=value ..."""
from pathlib import Path
import re
import sys

path = Path("export_presets.cfg")
text = path.read_text(encoding="utf-8")
start = text.index("[", text.index('name="iOS"'))  # the options section, which is the last one
head, options = text[:start], text[start:]
if options.count("[preset.") != 1:
    raise SystemExit("The iOS preset must be the last one.")
for argument in sys.argv[1:]:
    name, value = argument.split("=", 1)
    line = f"{name}={value if value in ('true', 'false') or value.isdigit() else chr(34) + value + chr(34)}"
    options, found = re.subn(rf"^{re.escape(name)}=.*$", lambda _: line, options, flags=re.M)
    if not found:
        options = options.rstrip("\n") + f"\n{line}\n"
path.write_text(head + options, encoding="utf-8")
