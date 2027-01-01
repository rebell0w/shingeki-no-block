"""Copies the rented server's newest nightly backup to this PC, in case that machine is ever lost. Keeps the newest 14.

A scheduled task runs this once a day. python fetch-backup.py FOLDER
"""
import subprocess
import sys
import time
from pathlib import Path

import publish

to = Path(sys.argv[1])
to.mkdir(parents=True, exist_ok=True)
try:
    there = publish.Rented("shingeki-vps")
    name, total = there.do("cd /var/backups/shingeki && f=$(ls -t world-*.tar.gz | head -1) && echo $f && sha256sum < $f").split()[:2]
    part = to / "incoming.part"
    with open(part, "wb") as file:
        subprocess.run(["ssh", "-o", "BatchMode=yes", there.name, f"cat /var/backups/shingeki/{name}"], stdout=file, check=True, timeout=1800, creationflags=subprocess.CREATE_NO_WINDOW)
    if publish.digest(part) != total:
        raise publish.Stop("The copy did not arrive whole.")
    part.replace(to / name)
    for old in sorted(to.glob("world-*.tar.gz"))[:-14]:
        old.unlink()
    said = f"{name} copied"
except (publish.Stop, OSError, ValueError, subprocess.SubprocessError) as problem:
    said = f"FAILED: {problem}"
with open(to / "log.txt", "a", encoding="utf-8") as log:
    log.write(f"{time.strftime('%F %T')} {said}\n")
sys.exit("FAILED" in said)
