"""Runs on the rented machine: python3 warn.py "why, one plain sentence"

Warns the players 5 minutes and 1 minute before a restart, says why, and answers everybody who asks why. Ends when it is time to stop.
"""
import re
import sys
import time

LOG = "/srv/shingeki/logs/latest.log"
CHAT = re.compile(r"MinecraftServer/?\]: (?:\[Not Secure\] )?<.*?> ([^<>]+)$")


def asks(line):
    said = CHAT.search(line.replace("\0", "").strip())
    words = re.findall(r"[a-z']+", said[1].lower()) if said else []
    # A long sentence with a why in it is about something else, unless it names the restart.
    return bool({"why", "y"} & set(words)) and (len(words) <= 4 or any(re.match("restart|server|update|shut", word) for word in words))


def warn(say, why, log, minutes=5, minute=60, nap=1):
    with open(log, encoding="utf8", errors="replace") as file:
        file.seek(0, 2)
        say(f"The server restarts in {minutes} minutes. Why: {why} Get somewhere safe.")
        start, told = time.time(), False
        while (left := minutes * minute - (time.time() - start)) > 0:
            if not told and left <= minute:
                told = True
                say(f"The server restarts in 1 minute and is back about two minutes later. Why: {why}")
            if any([asks(line) for line in file.readlines()]):
                say(f"Why the restart: {why}")
            time.sleep(nap)


def say(text):
    with open("/run/shingeki.in", "w") as typed:
        typed.write("say " + " ".join(text.split()) + "\n")


if __name__ == "__main__":
    warn(say, sys.argv[1].strip().rstrip(".") + ".", LOG)
