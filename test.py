"""Publishes to a folder instead of GitHub and lets the real launcher install and update from there.   python test.py"""
import functools
import http.server
import io
import json
import os
import shutil
import socket
import struct
import subprocess
import sys
import tarfile
import tempfile
import threading
import time
from pathlib import Path

import build
import host
import publish
import warn

ROOT = Path(tempfile.mkdtemp(prefix="snb-test-"))
CLIENT, WEB, HOME, MC, SERVER = (ROOT / name for name in ("client", "web", "home", "minecraft", "server"))


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *args):
        pass


WEB.mkdir()
web = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Quiet, directory=str(WEB)))
threading.Thread(target=web.serve_forever, daemon=True).start()
URL = f"http://127.0.0.1:{web.server_port}"
place = publish.Folder(WEB, URL)
exe = ROOT / "player/ShingekiNoBlock.exe"
publish.pieces = lambda neoforge, last: {"neoforge": neoforge}  # nothing from the internet in this test
theirs = []
publish.CODE = ROOT / "join-code.txt"


def modrinth(path):  # stands in for the real one
    theirs.append(path.name)
    shutil.copy(path, WEB)
    return f"{URL}/{path.name}"


def put(path, text, root=CLIENT):
    (root / path).parent.mkdir(parents=True, exist_ok=True)
    (root / path).write_text(text)


def send(version, address="", news=""):
    last = place.last()
    work = Path(tempfile.mkdtemp(dir=ROOT))
    manifest, files = publish.plan(CLIENT, last, place, version, "21.1.268", address, work, modrinth)
    files.append(publish.write(manifest, news, work))
    place.put(manifest["build"], version, news, files)
    return publish.changes(last, manifest), [f.name for f in files]


def start(*args, source=URL + "/latest/manifest.json"):
    env = os.environ | {"SNB_HOME": str(HOME), "SNB_SOURCE": source, "SNB_MINECRAFT": str(MC)}
    code = subprocess.run([str(exe), "--headless", *args], env=env, timeout=60).returncode
    return code, (HOME / "headless.log").read_text()


def have():
    game = HOME / "game"
    return {p.relative_to(game).as_posix(): p.read_text() for p in game.rglob("*") if p.is_file() and p.name != "servers.dat"}


# first install
put("mods/beyondwalls-1.jar", "one")
put("mods/sodium+x.jar", "sodium")
put("config/beyondwalls/far.sqlite", "far")
put("README.txt", "not for the game folder")
what, up = send("1", news="Hello")
assert len(what) == 4 and theirs == ["sodium+x.jar"] and not any("sodium" in name for name in up), (what, up)
exe.parent.mkdir()
shutil.copy(WEB / "latest/ShingekiNoBlock.exe", exe)
code, log = start()
assert code == 0 and have() == {"mods/beyondwalls-1.jar": "one", "mods/sodium+x.jar": "sodium", "config/beyondwalls/far.sqlite": "far"}, log

# an update: one mod replaced, one gone, the player's own things stay, and nothing else goes up again
put("mods/mine.jar", "my own", HOME / "game")
put("options.txt", "keys", HOME / "game")
(CLIENT / "mods/beyondwalls-1.jar").unlink()
(CLIENT / "mods/sodium+x.jar").unlink()
put("mods/beyondwalls-2.jar", "two")
was = (WEB / "latest/ShingekiNoBlock.exe").read_bytes()
what, up = send("2")
assert len(up) == 3 and len(theirs) == 1, up  # the mod, the launcher, the manifest
assert (WEB / "latest/ShingekiNoBlock.exe").read_bytes() == was  # or virus scanners would not know it any more
code, log = start()
assert code == 0 and have() == {"mods/beyondwalls-2.jar": "two", "mods/mine.jar": "my own", "options.txt": "keys", "config/beyondwalls/far.sqlite": "far"}, (log, have())
assert "due False" in start()[1]

# a file somebody broke is found by "Check all files"
put("mods/beyondwalls-2.jar", "xxx", HOME / "game")
assert start("--all")[0] == 0 and have()["mods/beyondwalls-2.jar"] == "two"

# no connection: what was there still works
code, log = start(source="http://127.0.0.1:9/manifest.json")
assert code == 0 and "reached False" in log, log

# a download that is not what it should be, or a path that leads elsewhere, changes nothing
good = (WEB / "latest/manifest.json").read_text("utf-8")
for change in (lambda f: f.update(sha256="0" * 64, size=1), lambda f: f.update(path="mods/../../../evil.txt"), lambda f: f.update(path="C:/evil.txt"), lambda f: f.update(sha256="../../evil", size=1)):
    bad = json.loads(good)
    change(bad["files"][-1])
    (WEB / "latest/manifest.json").write_text(json.dumps(bad), "utf-8")
    before = have()
    code, log = start()
    assert code == 1 and "Trouble" in log and have() == before, log
(WEB / "latest/manifest.json").write_text(good, "utf-8")
assert not list(ROOT.rglob("evil*"))

# the launcher replaces itself, once
real = build.source
build.source = lambda: "something else"
send("2")
assert "launcher 1 " in start()[1]
for _ in range(100):
    time.sleep(.1)
    try:
        log = (HOME / "headless.log").read_text()
    except OSError:
        continue
    if "launcher 2 " in log and "server" in log:
        break
else:
    raise AssertionError(log)
time.sleep(.5)
assert "launcher 2 " in start()[1] and "renewed" not in start()[1]

# the entry in Minecraft's launcher, the server in the list, and the server's answer
java = MC / "runtime/java-runtime-delta/windows-x64/java-runtime-delta/bin/java.exe"  # stands in for NeoForge's installer, which adds an entry too
java.parent.mkdir(parents=True)
(ROOT / "java.cs").write_text("""using System.IO;
class Java { static void Main(string[] args) {
    string version = Path.Combine(args[3], "versions", "neoforge-21.1.268");
    Directory.CreateDirectory(version);
    File.WriteAllText(Path.Combine(version, "neoforge-21.1.268.json"), "{}");
    foreach (string file in Directory.GetFiles(args[3], "launcher_profiles*.json")) {
        string text = File.ReadAllText(file);
        if (!text.Contains("NeoForge")) File.WriteAllText(file, text.Insert(text.IndexOf("{", text.IndexOf("profiles")) + 1, "\\"NeoForge\\":{\\"name\\":\\"NeoForge\\"},"));
    }
} }""")
subprocess.run([str(build.NET / "csc.exe"), "/nologo", f"/out:{java}", str(ROOT / "java.cs")], check=True)
(WEB / "installer.jar").write_text("installer")
publish.pieces = lambda neoforge, last: {"neoforge": neoforge, "installer": {"url": URL + "/installer.jar", "sha256": publish.digest(WEB / "installer.jar"), "size": 9}}
(MC / "launcher_profiles_microsoft_store.json").write_text('{"profiles": {"b": {"name": "b"}}}')
(MC / "launcher_profiles.json").write_text(json.dumps({"profiles": {"a": {"name": "Größe <1>", "type": "custom"}}, "settings": {"x": [1, True, None, 2.5]}, "version": 3}), "utf-8")


def answer(listener):
    while True:
        line = listener.accept()[0]
        line.recv(1000)
        text = json.dumps({"players": {"online": 3, "max": 20}, "description": "é" * 200}).encode()
        size = lambda n: bytes([n & 127 | 128, n >> 7]) if n > 127 else bytes([n])
        body = b"\0" + size(len(text)) + text
        for part in (size(len(body)) + body[:50], body[50:]):  # in two pieces, as networks do
            line.sendall(part)
            time.sleep(.05)
        line.close()


listener = socket.create_server(("127.0.0.1", 0))
threading.Thread(target=answer, args=(listener,), daemon=True).start()
first = f"127.0.0.1:{listener.getsockname()[1]}"
send("2", first)
public = (WEB / "latest/manifest.json").read_text("utf-8")
assert first not in public and json.loads(public)["server"] == "" and publish.unlock(json.loads(public)["locked"]) == first and publish.lock(first) != publish.lock(first), public
code, log = start("--prepare")
assert code == 0 and "server locked" in log and not (HOME / "game/servers.dat").exists(), log  # plays on without the code
code, log = start("--prepare", "--code", "AAAA-BBBB-CCCC-DDDD")
assert code == 0 and "code False" in log and "server locked" in log and not (HOME / "code.txt").exists(), log
code, log = start("--prepare", "--code", publish.code().lower().replace("-", " "))  # as people type it
assert code == 0 and "code True" in log and "server 3/20" in log, log
assert "server 3/20" in start()[1]  # typed in once, it is remembered the next time
text = lambda s: struct.pack(">H", len(s)) + s.encode()
assert (HOME / "game/servers.dat").read_bytes() == b"\x0a\0\0\x09" + text("servers") + b"\x0a\0\0\0\x01\x08" + text("ip") + text(first) + b"\x08" + text("name") + text("Shingeki no Block") + b"\0\0"
kept = json.loads((MC / "launcher_profiles.json").read_text("utf-8"))
assert set(kept["profiles"]) == {"a", "shingeki-no-block"} and set(json.loads((MC / "launcher_profiles_microsoft_store.json").read_text("utf-8"))["profiles"]) == {"b", "shingeki-no-block"}, kept
assert kept["settings"] == {"x": [1, True, None, 2.5]} and kept["profiles"]["a"]["name"] == "Größe <1>" and kept["profiles"]["shingeki-no-block"]["gameDir"] == str(HOME / "game"), kept

# somebody who has servers of their own before they get the code: ours goes on top, theirs stay
ours, head = (HOME / "game/servers.dat").read_bytes(), b"\x0a\0\0\x09" + text("servers") + b"\x0a\0\0\0"
entry = b"\x08" + text("ip") + text("my.example.org") + b"\x08" + text("name") + text("Mine") + b"\0"
(HOME / "game/servers.dat").write_bytes(head + b"\x01" + entry + b"\0")
(HOME / "server.txt").unlink()
code, log = start("--prepare")
assert code == 0 and (HOME / "game/servers.dat").read_bytes() == head + b"\x02" + ours[len(head) + 1:-1] + entry + b"\0", log
(HOME / "game/servers.dat").write_bytes(ours)

# a NeoForge entry that was there before is the player's own, and stays
kept["profiles"]["NeoForge"] = {"name": "mine"}
(MC / "launcher_profiles.json").write_text(json.dumps(kept), "utf-8")
shutil.rmtree(MC / "versions")
code, log = start("--prepare")
assert code == 0 and (MC / "versions").exists() and json.loads((MC / "launcher_profiles.json").read_text("utf-8"))["profiles"]["NeoForge"] == {"name": "mine"}, log
send("2", "play.example.org")
code, log = start("--prepare")
assert b"play.example.org" in (HOME / "game/servers.dat").read_bytes() and first.encode() not in (HOME / "game/servers.dat").read_bytes() and "server silent" in log, log

# the address stays when an update does not name one, also the first time, when the last list still says it openly
same = json.loads((WEB / "latest/manifest.json").read_text("utf-8"))["locked"]
send("2")
assert json.loads((WEB / "latest/manifest.json").read_text("utf-8"))["locked"] == same
old = json.loads((WEB / "latest/manifest.json").read_text("utf-8"))
del old["locked"]
manifest, _ = publish.plan(CLIENT, old | {"server": "10.1.2.3:25580"}, place, "2", "21.1.268", "", Path(tempfile.mkdtemp(dir=ROOT)), modrinth)
assert manifest["server"] == "" and publish.unlock(manifest["locked"]) == "10.1.2.3:25580"

# the host tells everybody a new address, once, and never openly
settings = json.loads((publish.HERE / "publish.json").read_text("utf-8"))
publish.HERE = ROOT
put("publish.json", json.dumps(settings | {"open": False}), ROOT)
sent = []
publish.GitHub = lambda repo: type("GitHub", (), {"last": lambda self: json.loads(json.dumps(old))})()
publish.gh = lambda *args: sent.append(Path(args[3]).read_text("utf-8"))
old["server"] = "10.1.2.3:25580"
assert host.tell("10.1.2.3:25580") and "10.1.2.3" not in sent[0]
old = json.loads(sent[0])
assert not host.tell("10.1.2.3:25580") and host.tell("10.9.9.9:25580") and publish.unlock(json.loads(sent[1])["locked"]) == "10.9.9.9:25580" and len(sent) == 2

# an open server at home is never told openly, a rented one is
put("publish.json", json.dumps({"repo": "x", "open": True}), ROOT)
assert not host.tell("10.9.9.9:25580") or "10.9.9.9" not in sent[-1]
put("publish.json", json.dumps({"repo": "x", "open": True, "server_ssh": "there"}), ROOT)
assert host.tell("10.9.9.9:25580") and json.loads(sent[-1])["server"] == "10.9.9.9:25580"

# an open server needs no code: somebody new finds it in the list, and it can be closed again
(HOME / "code.txt").replace(HOME / "code.kept")
was = (HOME / "game/servers.dat").read_bytes()
last = json.loads((WEB / "latest/manifest.json").read_text("utf-8"))


def opened(everybody):
    work = Path(tempfile.mkdtemp(dir=ROOT))
    manifest, files = publish.plan(CLIENT, place.last(), place, "2", "21.1.268", first, work, modrinth, everybody=everybody)
    said = publish.changes(place.last(), manifest)
    place.put(manifest["build"], "2", "", files + [publish.write(manifest, "", work)])
    return said


assert any("nobody needs the join code" in line for line in opened(True))
for name in ("game/servers.dat", "server.txt"):
    (HOME / name).unlink()
code, log = start("--prepare")
assert code == 0 and "server 3/20" in log and first.encode() in (HOME / "game/servers.dat").read_bytes(), log
assert any("needs the join code again" in line for line in opened(False))
assert "server locked" in start("--prepare")[1]
(HOME / "code.kept").replace(HOME / "code.txt")
assert "server 3/20" in start("--prepare")[1]

# a new code locks out everybody who only has the old one, and leaves their server list alone
was = (HOME / "game/servers.dat").read_bytes()
before = publish.code()
publish.CODE.unlink()
assert publish.code() != before
send("2", first)
code, log = start("--prepare")
assert code == 0 and "server locked" in log and (HOME / "game/servers.dat").read_bytes() == was, log
assert "code True" in start("--code", publish.code())[1]

# on the PC that hosts, the public address may lead nowhere: the local one does, also later when the server is off
near = f"localhost:{listener.getsockname()[1]}"
send("2", f"127.0.0.2:{listener.getsockname()[1]}")
code, log = start("--prepare")
assert "server 3/20" in log and near.encode() in (HOME / "game/servers.dat").read_bytes(), log
build.source = real

# the server folder
for path, words in {"mods/beyondwalls-1.jar": "one", "mods/admin.jar": "mine", "world/level.dat": "world", "server.properties": "port"}.items():
    put(path, words, SERVER)
put("mods/beyondwalls-2.jar", "two", ROOT / "pack")
put("config/beyondwalls/far.sqlite", "far", ROOT / "pack")
assert not publish.running(SERVER)
backup = publish.serve(ROOT / "pack", SERVER, 5)
assert sorted(p.name for p in (SERVER / "mods").iterdir()) == ["admin.jar", "beyondwalls-2.jar"] and (SERVER / "server.properties").read_text() == "port"
assert (backup / "world/level.dat").read_text() == "world" and (backup / "mods/beyondwalls-1.jar").read_text() == "one"
with open(SERVER / "mods/admin.jar"):
    assert publish.running(SERVER)

# the same on a rented machine: only what changed travels, and the lines that run over there do what serve() does here
there = ROOT / "there"
for path, words in {"srv/mods/beyondwalls-2.jar": "two", "srv/mods/admin.jar": "mine", "srv/world/level.dat": "world", "pack/mods/beyondwalls-2.jar": "two", "pack/mods/old.jar": "old"}.items():
    put(path, words, there)
put("srv/published.json", '["beyondwalls-2.jar"]', there)
put("mods/beyondwalls-3.jar", "three", ROOT / "pack")
asked = []


class Near(publish.Rented):
    FOLDER, PACK = str(there / "srv"), str(there / "pack")

    def do(self, command, feed=b"", wait=0):
        asked.append((command, feed))
        if "sha256sum" in command:
            return "".join(f"{publish.digest(p)}  {p.relative_to(there / 'pack').as_posix()}\n" for p in (there / "pack").rglob("*") if p.is_file())
        if command.startswith("tar"):
            tarfile.open(fileobj=io.BytesIO(feed)).extractall(there / "pack", filter="data")
            asked[-1] = sorted(tarfile.open(fileobj=io.BytesIO(feed)).getnames())
        if "rm --" in command:
            for name in feed.decode().split("\0")[:-1]:
                (there / "pack" / name).unlink()
        if command == "python3 -":
            return subprocess.run([sys.executable, "-"], input=feed, capture_output=True, check=True).stdout.decode()
        return ""


backup = Path(Near("x").serve(ROOT / "pack", 6))
assert asked[1] == ["config/beyondwalls/far.sqlite", "mods/beyondwalls-3.jar"], asked[1]
assert sorted(p.name for p in (there / "srv/mods").iterdir()) == ["admin.jar", "beyondwalls-2.jar", "beyondwalls-3.jar"] and (backup / "world/level.dat").read_text() == "world"

# players who ask why are answered, others are not
assert warn.asks("[x] [net.minecraft.server.MinecraftServer/]: <Lv 50 Somebody <Requiem>> why\n") and not warn.asks("[x] [net.minecraft.server.MinecraftServer/]: <Somebody> that is why i always go for the nape first\n")

web.shutdown()
shutil.rmtree(ROOT, ignore_errors=True)
print("all good")
