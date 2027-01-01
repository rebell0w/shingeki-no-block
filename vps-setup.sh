#!/bin/bash
# Makes a fresh Ubuntu machine (4 cores, 16 GB) ready for the server. Run as root. Running it again does no harm.
# The server's files (mods, config, libraries, world, server.properties ...) belong in /srv/shingeki, copied before this runs.
#
#   systemctl stop|start|restart shingeki      journalctl -fu shingeki      echo "list" > /run/shingeki.in
set -euo pipefail

HOME_DIR=/srv/shingeki
PORT=25565  # Minecraft's own, so that players can leave it out

[ "$(id -u)" = 0 ] || { echo "Run this as root."; exit 1; }
args=$(cd "$HOME_DIR" && ls libraries/net/neoforged/neoforge/*/unix_args.txt)
[ "$(wc -l <<< "$args")" = 1 ] || { echo "Expected exactly one NeoForge in $HOME_DIR/libraries."; exit 1; }

export DEBIAN_FRONTEND=noninteractive
apt-get update -q
apt-get install -yq openjdk-21-jre-headless ufw fail2ban unattended-upgrades

ufw allow OpenSSH
ufw allow "$PORT/tcp"
ufw --force enable  # everything else stays closed, RCON too

id minecraft &> /dev/null || useradd --system --home-dir "$HOME_DIR" --shell /usr/sbin/nologin minecraft

cd "$HOME_DIR"
systemctl stop shingeki.service 2> /dev/null || true
echo "-Xmx10G" > user_jvm_args.txt
sed -i "s/^server-port=.*/server-port=$PORT/" server.properties
# Leaves one core for the game itself.
sed -i -E 's/^(\s*numberOfThreads = ).*/\13/' config/DistantHorizons.toml
chown -R minecraft:minecraft "$HOME_DIR"

cat > /etc/systemd/system/shingeki.socket << 'END'
[Unit]
Description=Shingeki no Block, typed commands

[Socket]
ListenFIFO=/run/shingeki.in
SocketMode=0600
RemoveOnStop=true
END

# Restart=always: a lost timeline stops the server cleanly, and the next one begins when it is back.
cat > /etc/systemd/system/shingeki.service << END
[Unit]
Description=Shingeki no Block
After=network-online.target
Wants=network-online.target
Requires=shingeki.socket

[Service]
User=minecraft
WorkingDirectory=$HOME_DIR
ExecStart=/usr/lib/jvm/java-21-openjdk-amd64/bin/java @user_jvm_args.txt @$args nogui
Sockets=shingeki.socket
StandardInput=socket
StandardOutput=journal
StandardError=journal
Restart=always
RestartSec=10
TimeoutStopSec=180
SuccessExitStatus=143

[Install]
WantedBy=multi-user.target
END

cat > /usr/local/sbin/shingeki-backup << 'END'
#!/bin/bash
# The world as it is, without the far view (it can be made again). Keeps a week.
set -euo pipefail
umask 077
say() { if systemctl -q is-active shingeki; then echo "$1" > /run/shingeki.in; fi; }
mkdir -p /var/backups/shingeki
trap 'say save-on' EXIT
say save-off
say "save-all flush"
sleep 20
to=/var/backups/shingeki/world-$(date +%F).tar.gz
tar -czf "$to.part" -C /srv/shingeki --exclude='DistantHorizons.sqlite*' world whitelist.json ops.json banned-players.json banned-ips.json server.properties
mv "$to.part" "$to"
find /var/backups/shingeki -name 'world-*.tar.gz' -mtime +7 -delete
END
chmod 755 /usr/local/sbin/shingeki-backup
echo '30 10 * * * root /usr/local/sbin/shingeki-backup' > /etc/cron.d/shingeki

mkdir -p /etc/needrestart/conf.d
cat > /etc/needrestart/conf.d/shingeki.conf << 'END'
# Updates must not throw players out. A restart of the game is always announced, see publish.py.
$nrconf{override_rc}{qr(^shingeki)} = 0;
END

systemctl daemon-reload
systemctl enable shingeki.service
systemctl start shingeki.service
echo "Started. Watch it with: journalctl -fu shingeki"
