# Lets this PC into the rented server without a password from now on: afterwards "ssh shingeki-vps" is enough.
param([string]$address, [string]$user)
$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:USERPROFILE '.ssh'
$key = Join-Path $folder 'shingeki_vps'
$config = Join-Path $folder 'config'
New-Item -ItemType Directory -Force $folder | Out-Null

if (-not $address) { $address = (Read-Host 'The server address from the Oplink email (like 12.34.56.78)').Trim() }
$parsed = $null
if ($address -notmatch '^\d{1,3}(\.\d{1,3}){3}$' -or -not [Net.IPAddress]::TryParse($address, [ref]$parsed)) { throw "That is not an address: $address" }
if (-not $user) { $user = (Read-Host 'The user name from the email (just press Enter for root)').Trim() }
if (-not $user) { $user = 'root' }
if ($user -notmatch '^[a-z_][a-z0-9_-]*$') { throw "That is not a user name: $user" }

if (-not (Test-Path $key)) {
    Write-Host "`nMaking the key. Press Enter twice, type nothing." -ForegroundColor Cyan
    ssh-keygen -t ed25519 -f $key -C shingeki
    if ($LASTEXITCODE) { throw 'The key could not be made.' }
}
$public = (Get-Content "$key.pub" -Raw).Trim()

# The server hangs up after two minutes without a password, so the connection starts only once the password is at hand.
do {
    Read-Host "`nCopy the server's password first. Then press Enter here" | Out-Null
    Write-Host 'Now right-click to paste it (nothing shows) and press Enter.' -ForegroundColor Cyan
    ssh -o StrictHostKeyChecking=accept-new "$user@$address" "umask 077; mkdir -p ~/.ssh; echo '$public' >> ~/.ssh/authorized_keys"
    if ($LASTEXITCODE) { Write-Host 'That did not work. Try again, or press Ctrl+C to stop.' -ForegroundColor Yellow }
} while ($LASTEXITCODE)

$lines = if (Test-Path $config) { @(Get-Content $config) } else { @() }
if ($lines -contains 'Host shingeki-vps') { throw "There is already a 'Host shingeki-vps' in $config. Take it out first." }
Add-Content $config -Encoding ascii -Value @('', 'Host shingeki-vps', "    HostName $address", "    User $user", '    IdentityFile ~/.ssh/shingeki_vps', '    IdentitiesOnly yes')

ssh -o BatchMode=yes shingeki-vps 'true'
if ($LASTEXITCODE) { throw 'The key is on the server but does not open it.' }
Write-Host "`nDone. ssh shingeki-vps works now." -ForegroundColor Green
