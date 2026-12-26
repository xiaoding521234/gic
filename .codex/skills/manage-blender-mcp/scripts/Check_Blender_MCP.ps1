# Check_Blender_MCP.ps1 — verify Blender MCP install/deploy/bridge status.
# Exit 0 = installed & deployed, exit 1 = not. Always prints one-line JSON:
# { installed, settingsEntry, deployed, deployKnown, bridgeUp, blenderRunning, target }
param(
    [string]$Target = $env:BLENDER_MCP_TARGET
)

$ErrorActionPreference = "SilentlyContinue"

# Resolve target: walk up from CWD looking for a Unity project root (Assets + ProjectSettings)
if ([string]::IsNullOrWhiteSpace($Target)) {
    $dir = (Get-Location).Path
    while ($true) {
        if ((Test-Path (Join-Path $dir "Assets")) -and (Test-Path (Join-Path $dir "ProjectSettings"))) { $Target = $dir; break }
        $parent = Split-Path $dir -Parent
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $dir) { break }
        $dir = $parent
    }
}

# 1. Codely CLI settings entry ("blender" server)
$settingsEntry = $false
foreach ($sp in @(
    (Join-Path $env:USERPROFILE ".codely-cli\settings.json"),
    (Join-Path $env:USERPROFILE ".codely\Default\.codely-cli\settings.json"))) {
    if (Test-Path $sp) {
        $raw = Get-Content $sp -Raw
        if ($raw -match '"blender"\s*:\s*\{') { $settingsEntry = $true; break }
    }
}

# 2. Deployment (venv server exe inside the target project)
$deployed = $false
$deployKnown = $false
if (-not [string]::IsNullOrWhiteSpace($Target) -and (Test-Path $Target)) {
    $deployKnown = $true
    if (Test-Path (Join-Path $Target ".blender-mcp\.venv\Scripts\blender-mcp.exe")) { $deployed = $true }
}

# 3. Bridge port 9876 (Blender extension listening)
$bridgeUp = $false
$client = New-Object System.Net.Sockets.TcpClient
try {
    $iar = $client.BeginConnect("127.0.0.1", 9876, $null, $null)
    if ($iar.AsyncWaitHandle.WaitOne(700) -and $client.Connected) { $bridgeUp = $true }
} catch { }
try { $client.Close() } catch { }

# 4. Blender running
$blenderRunning = $false
if (Get-Process -Name "blender" -ErrorAction SilentlyContinue) { $blenderRunning = $true }

$installed = ($settingsEntry -and $deployed)

$result = [ordered]@{
    installed      = $installed
    settingsEntry  = $settingsEntry
    deployed       = $deployed
    deployKnown    = $deployKnown
    bridgeUp       = $bridgeUp
    blenderRunning = $blenderRunning
    target         = $Target
}
Write-Output ($result | ConvertTo-Json -Compress)
if ($installed) { exit 0 } else { exit 1 }
