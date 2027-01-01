# Shingeki no Block 進撃のブロック

**[Join the Discord](https://discord.gg/b72E8yXtqG)** for help, news and people to play with.

![The launcher: the Colossal Titan looks over the wall, turns its head and roars](art/page/launcher.webp)

A Minecraft server where humanity lives behind three walls, and can lose.
Everybody plays in the same world. Fly on wires and gas, fight titans, keep the towns fed, and hold the walls. If they fall, the world starts over.

<table>
<tr>
<td width="33%" align="center" valign="top"><img src="art/page/flare.webp" alt="A red flare goes up and a whole square of soldiers takes off on wires"><br><b>Red flare. Everybody up.</b></td>
<td width="33%" align="center" valign="top"><img src="art/page/ride.webp" alt="Riders meet a group of titans on a hill outside the wall"><br><b>Ride out past the wall.</b></td>
<td width="33%" align="center" valign="top"><img src="art/page/boulder.webp" alt="A titan carries a boulder down a street while soldiers cut down the titans around it"><br><b>Carry the boulder to the broken gate.</b></td>
</tr>
<tr>
<td width="33%" align="center" valign="top"><img src="art/page/colossal.webp" alt="Soldiers on wires circle the Colossal Titan and go for its neck"><br><b>Bring down the Colossal Titan.</b></td>
<td width="33%" align="center" valign="top"><img src="art/page/nine.webp" alt="A player becomes a titan with all nine powers"><br><b>Become a titan. Nine powers, 511 mixes.</b></td>
<td width="33%" align="center" valign="top"><img src="art/page/face.webp" alt="A player lands by parachute on the head of a staring titan"><br><b>Jump from an airship. Mind where you land.</b></td>
</tr>
</table>

<sub>All filmed in the game, with a staged crowd.</sub>

## Play

You need Windows and your own Minecraft: Java Edition.

1. **[Download ShingekiNoBlock.exe](https://github.com/rebell0w/shingeki-no-block/releases/latest/download/ShingekiNoBlock.exe)** and put it where you like.
2. Open it and press **Install**. It gets the mods and sets up Minecraft for you. The first time is about 700 MB.
3. Minecraft's own launcher opens with *Shingeki no Block* selected. Press **Play** there.

Windows may say it does not know this program, because it is not signed. Choose *More info*, then *Run anyway*.

After that, just open the launcher. It updates the game and itself.

Your other Minecraft worlds and settings are not touched. The game has its own folder, which you can open from *Settings*. Mods you add there yourself stay.

## Joining the server

The server is in beta and open to everybody: no code, no sign-up. Press *Install*, then *Play* in Minecraft's launcher, and choose *Multiplayer*: the server is in the list. Expect bugs, and tell us about them in the [Discord](https://discord.gg/b72E8yXtqG).

## Mods it installs

[Distant Horizons](https://modrinth.com/mod/distanthorizons), [Sodium](https://modrinth.com/mod/sodium), [Iris](https://modrinth.com/mod/iris), [JEI](https://modrinth.com/mod/jei), [Just Zoom](https://modrinth.com/mod/just-zoom) with [Konkrete](https://modrinth.com/mod/konkrete) and [Complementary Reimagined](https://modrinth.com/shader/complementary-reimagined) come straight from their own pages on Modrinth.

This is a fan project. It is not connected to Mojang, Microsoft, or the makers of Attack on Titan.

## For the person who runs it

- `Publish update.bat` sends the newest build to everybody and to the server. It shows what will change and asks before it does anything.
- `Host server.bat` runs the server on this PC, opens its port on the router (UPnP) and tells every launcher the address, also when it changes. Type `stop` and press S to end it, and the port is closed again.
- With `server_ssh` in `publish.json` the server is a rented Ubuntu machine: `vps-key.ps1` lets this PC in, `vps-setup.sh` sets it up. `Publish update.bat` then warns the players, stops the server, updates it and starts it again, and `Host server.bat` starts nothing here. `fetch-backup.py FOLDER` copies the newest nightly backup to this PC.
- With `"open": true` in `publish.json` the address is published for everybody to read, and nobody needs a code. Only for a rented server, never for one at home. Without it the server's address is only published scrambled. `join-code.txt` holds the code that opens it. It is made by itself, is never uploaded, and both programs show it. Delete it to get a new code: then everybody needs the new one.
- `publish.json` says where the game and the server folder are. `server_address` is only for a server that runs somewhere else.
- `python test.py` checks installing and updating from start to finish without touching GitHub or Minecraft.
- Keep the old releases. Files that did not change are still downloaded from them.
