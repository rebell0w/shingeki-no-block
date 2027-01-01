"""Runs the server on this PC so that friends can reach it. "Host server.bat" runs this.

It opens the port on the router (UPnP), tells every launcher the address if that has changed, runs the server,
starts it again after a lost timeline, and closes the port at the end.
"""
import ipaddress
import json
import re
import socket
import subprocess
import sys
import tempfile
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

import publish

NAME = "Shingeki no Block"
KIND = "urn:schemas-upnp-org:device:InternetGatewayDevice:1"


class Router:
    """The router, as it answers on the network. Asked from each of this PC's addresses, because a VPN swallows the question on its own."""

    def __init__(self):
        for own in {info[4][0] for info in socket.getaddrinfo(socket.gethostname(), None, socket.AF_INET)}:
            for place in self.answers(own):
                try:
                    page = urllib.request.urlopen(place, timeout=5).read().decode(errors="replace")
                except OSError:
                    continue
                found = re.search(r"<serviceType>([^<]*:WAN(?:IP|PPP)Connection:\d)</serviceType>.*?<controlURL>(.*?)<", page, re.S)
                if found:
                    self.own, self.kind, self.url = own, found[1], urllib.parse.urljoin(place, found[2])
                    return
        raise publish.Stop("The router did not answer. Turn on UPnP in its settings, then try again.")

    @staticmethod
    def answers(own):
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as line:
            line.settimeout(3)
            try:
                line.bind((own, 0))
                line.sendto(f'M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: "ssdp:discover"\r\nMX: 2\r\nST: {KIND}\r\n\r\n'.encode(), ("239.255.255.250", 1900))
                while True:
                    data, sender = line.recvfrom(4096)
                    place = re.search(rb"(?im)^location:\s*(\S+)", data)
                    # Only a router that sends us to itself: anything on the network may answer.
                    if place and b"InternetGatewayDevice" in data and urllib.parse.urlsplit(place[1].decode()).hostname == sender[0]:
                        yield place[1].decode()
            except OSError:  # nobody else, or an address that cannot ask
                return

    def call(self, action, **values):
        inside = "".join(f"<{key}>{value}</{key}>" for key, value in values.items())
        body = ('<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">'
                f'<s:Body><u:{action} xmlns:u="{self.kind}">{inside}</u:{action}></s:Body></s:Envelope>')
        ask = urllib.request.Request(self.url, body.encode(), {"Content-Type": 'text/xml; charset="utf-8"', "SOAPAction": f'"{self.kind}#{action}"'})
        return dict(re.findall(r"<(New\w+)>(.*?)</", urllib.request.urlopen(ask, timeout=8).read().decode()))

    def outside(self):
        address = self.call("GetExternalIPAddress").get("NewExternalIPAddress", "")
        if not address or not ipaddress.ip_address(address).is_global:
            raise publish.Stop("Your internet provider shares one address between several homes, so friends cannot reach this PC directly.")
        return address

    def open(self, port):
        rule = {"NewRemoteHost": "", "NewExternalPort": port, "NewProtocol": "TCP"}
        try:
            held = self.call("GetSpecificPortMappingEntry", **rule).get("NewInternalClient")
        except urllib.error.HTTPError:  # the way it says there is none
            held = None
        if held not in (None, self.own):
            raise publish.Stop(f"Another device in your home already uses port {port}.")
        self.call("AddPortMapping", **rule, NewInternalPort=port, NewInternalClient=self.own, NewEnabled=1, NewPortMappingDescription=NAME, NewLeaseDuration=0)

    def close(self, port):
        self.call("DeletePortMapping", NewRemoteHost="", NewExternalPort=port, NewProtocol="TCP")


def tell(address):
    """Everybody's launcher learns the address from the published list. Only that line changes, never the game."""
    settings = json.loads((publish.HERE / "publish.json").read_text("utf-8"))
    repo, shown = settings["repo"], address if settings.get("open") and settings.get("server_ssh") else ""
    last = publish.GitHub(repo).last()
    if not last or last.get("server", "") == shown and publish.unlock(last.get("locked", "")) == address:
        return False
    last["server"], last["locked"] = shown, publish.lock(address)
    with tempfile.TemporaryDirectory() as work:
        publish.gh("release", "upload", f"v{last['build']}", publish.write(last, "", Path(work)), "-R", repo, "--clobber")
    return True


def main():
    settings = json.loads((publish.HERE / "publish.json").read_text("utf-8"))
    if settings.get("server_ssh"):  # two servers would split the world in two, and this one would send every launcher here
        raise publish.Stop(f"The server has moved to {settings['server_ssh']} and runs there by itself. Nothing was started here.")
    server = Path(settings["server_folder"])
    if publish.running(server):
        raise publish.Stop("The server is already running.")
    port = int(re.search(r"^server-port=(\d+)", (server / "server.properties").read_text("utf-8"), re.M)[1])
    neoforge = next((server / "libraries/net/neoforged/neoforge").iterdir())
    router = Router()
    address = f"{router.outside()}:{port}"
    router.open(port)
    try:
        print(f"Friends can reach the server at {address}")
        try:
            print("Every launcher has been told." if tell(address) else "Every launcher knows this address already.")
        except (publish.Stop, OSError) as problem:
            print(f"The launchers could not be told ({problem}). Friends can type the address in themselves.")
        print(f"The code players type into the launcher: {publish.code()}")
        print("Commands: stop, whitelist add NAME, whitelist off\n")
        while True:
            subprocess.run(["java", f"@{server / 'user_jvm_args.txt'}", f"@{neoforge.relative_to(server) / 'win_args.txt'}", "nogui"], cwd=server)
            # A lost timeline stops the server by itself, and the next one begins when it is back.
            print("\nThe server has stopped. It starts again in 10 seconds. Press S to keep it off.")
            if subprocess.run(["choice", "/c", "SG", "/n", "/t", "10", "/d", "G"]).returncode != 2:
                break
    finally:
        router.close(port)
        print("The port on the router is closed again.")


if __name__ == "__main__":
    try:
        main()
    except publish.Stop as reason:
        sys.exit(f"\n{reason}")
    except KeyboardInterrupt:
        sys.exit("\nStopped.")
    except OSError as problem:
        sys.exit(f"\nThat did not work: {problem}")
