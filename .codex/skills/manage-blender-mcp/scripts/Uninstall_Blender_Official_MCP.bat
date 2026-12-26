@echo off
setlocal
title Blender Official MCP Uninstaller

rem This is a BAT/PowerShell hybrid. Double-click this file to run it.
rem Optional first argument or BLENDER_MCP_TARGET env var: Unity project root
rem to clean up. Without it, the script resolves the target from the CWD.
set "BLENDER_MCP_UNINSTALLER=%~f0"
if not "%~1"=="" set "BLENDER_MCP_TARGET=%~1"
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -Command ^
  "$text = [IO.File]::ReadAllText($env:BLENDER_MCP_UNINSTALLER);" ^
  "$mark = '#--POWERSHELL-UNINSTALLER--';" ^
  "$pos = $text.LastIndexOf($mark);" ^
  "if ($pos -lt 0) { throw 'Uninstaller payload is missing.' };" ^
  "Invoke-Expression $text.Substring($pos + $mark.Length)"
set "UNINSTALL_RESULT=%ERRORLEVEL%"
echo.
if not "%UNINSTALL_RESULT%"=="0" (
  echo Uninstallation failed. See the message above.
) else (
  echo Uninstallation finished successfully.
)
echo.
pause
exit /b %UNINSTALL_RESULT%

#--POWERSHELL-UNINSTALLER--
$ErrorActionPreference = 'Stop'

function Write-Step([string]$Message) {
    Write-Host "`n==> $Message" -ForegroundColor Cyan
}

function Test-BlenderBridge {
    # True when the MCP bridge (127.0.0.1:9876) accepts a TCP connection.
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $iar = $client.BeginConnect('127.0.0.1', 9876, $null, $null)
        return ($iar.AsyncWaitHandle.WaitOne(700) -and $client.Connected)
    } catch {
        return $false
    } finally {
        try { $client.Close() } catch { }
    }
}

function Send-BlenderBridge([string]$Code, [int]$TimeoutSec = 30) {
    # Send one 'execute' request to the bridge and return the response string.
    # Returns $null when the connection dropped before a response arrived,
    # which is expected when the executed code stops the server itself.
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $iar = $client.BeginConnect('127.0.0.1', 9876, $null, $null)
        if (-not $iar.AsyncWaitHandle.WaitOne(3000)) { return $null }
        $client.EndConnect($iar)
        $stream = $client.GetStream()
        $stream.ReadTimeout = $TimeoutSec * 1000
        $stream.WriteTimeout = $TimeoutSec * 1000
        $request = @{ type = 'execute'; code = $Code; strict_json = $true }
        $payload = [Text.Encoding]::UTF8.GetBytes(($request | ConvertTo-Json -Compress -Depth 5) + "`0")
        $stream.Write($payload, 0, $payload.Length)
        $buffer = New-Object System.Text.StringBuilder
        $chunk = New-Object byte[] 65536
        while (-not $buffer.ToString().Contains("`0")) {
            $read = $stream.Read($chunk, 0, $chunk.Length)
            if ($read -le 0) { break }
            [void]$buffer.Append([Text.Encoding]::UTF8.GetString($chunk, 0, $read))
        }
        return $buffer.ToString().Trim("`0")
    } catch {
        return $null
    } finally {
        try { $client.Close() } catch { }
    }
}

function Add-BlenderCandidate([System.Collections.Generic.HashSet[string]]$Set, [string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return }
    $Path = $Path.Trim('"')
    if ($Path -match '^(.*?blender\.exe)') { $Path = $Matches[1] }
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        [void]$Set.Add((Resolve-Path -LiteralPath $Path).Path)
    }
}

function Get-BlenderVersion([string]$Exe) {
    $text = (& $Exe --version 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or $text -notmatch 'Blender\s+(\d+)\.(\d+)(?:\.(\d+))?') {
        return $null
    }
    [pscustomobject]@{
        Exe = $Exe
        Major = [int]$Matches[1]
        Minor = [int]$Matches[2]
        Patch = if ($Matches[3]) { [int]$Matches[3] } else { 0 }
        Version = "$($Matches[1]).$($Matches[2]).$(if ($Matches[3]) {$Matches[3]} else {'0'})"
    }
}

function Find-UnityProjectRoot([string]$StartPath) {
    # Walks up from $StartPath (a file or directory) looking for Assets + ProjectSettings.
    if ([string]::IsNullOrWhiteSpace($StartPath)) { return $null }
    $directory = [IO.Path]::GetFullPath($StartPath)
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
        $directory = [IO.Path]::GetDirectoryName($directory)
    }
    while (-not [string]::IsNullOrWhiteSpace($directory)) {
        if ((Test-Path -LiteralPath (Join-Path $directory 'Assets') -PathType Container) -and
            (Test-Path -LiteralPath (Join-Path $directory 'ProjectSettings') -PathType Container)) {
            return $directory
        }
        $parent = [IO.Directory]::GetParent($directory)
        if ($null -eq $parent) { break }
        $directory = $parent.FullName
    }
    return $null
}

function Get-CodelyCliFolders {
    $folders = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $defaultFolder = Join-Path $env:USERPROFILE '.codely-cli'
    if (Test-Path -LiteralPath $defaultFolder -PathType Container) {
        [void]$folders.Add((Resolve-Path -LiteralPath $defaultFolder).Path)
    }

    Get-ChildItem -LiteralPath $env:USERPROFILE -Directory -Force -Recurse -Filter '.codely-cli' -ErrorAction SilentlyContinue |
        ForEach-Object { [void]$folders.Add($_.FullName) }
    return @($folders)
}

function Remove-CodelyBlenderMcpServer([string]$Folder) {
    $settingsPath = Join-Path $Folder 'settings.json'
    if (-not (Test-Path -LiteralPath $settingsPath)) {
        Write-Host "  No settings.json in: $Folder"
        return
    }

    try {
        $settings = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
    } catch {
        throw "Codely CLI settings.json is not valid JSON: $settingsPath"
    }
    if ($null -eq $settings -or $null -eq $settings.PSObject.Properties['mcpServers'] -or
        $null -eq $settings.mcpServers -or $null -eq $settings.mcpServers.PSObject.Properties['blender']) {
        Write-Host "  No Blender MCP entry in: $settingsPath"
        return
    }

    $backupPath = "$settingsPath.backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
    Copy-Item -LiteralPath $settingsPath -Destination $backupPath -ErrorAction Stop
    $settings.mcpServers.PSObject.Properties.Remove('blender')
    if ($settings.mcpServers.PSObject.Properties.Count -eq 0) {
        $settings.PSObject.Properties.Remove('mcpServers')
    }

    $json = $settings | ConvertTo-Json -Depth 20
    [IO.File]::WriteAllText($settingsPath, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
    Write-Host "  Removed Blender MCP entry; backup created: $backupPath" -ForegroundColor Green
}

try {
    Write-Host 'Blender Official MCP automatic uninstaller' -ForegroundColor Green
    Write-Host 'Supported Blender versions: 5.1 and 5.2'

    # Blender may stay open: if the MCP bridge is up, the running instance is
    # shut down remotely through the bridge itself before the extension files
    # are removed. Blender is never closed or force-killed by this uninstaller.
    $blenderRunning = [bool](Get-Process blender -ErrorAction SilentlyContinue)
    if ($blenderRunning) {
        Write-Host 'Blender is currently running; the running instance will be deactivated in place (no restart needed).' -ForegroundColor Yellow
    }
    $bridgeStillUp = $false

    # Cleanup target resolution:
    #   BLENDER_MCP_TARGET (argument or env var)  >  CWD  >  script location.
    # A missing target is tolerated (project-local cleanup is skipped).
    $explicitTarget = $env:BLENDER_MCP_TARGET
    $unityProjectRoot = $null
    if (-not [string]::IsNullOrWhiteSpace($explicitTarget)) {
        if (-not (Test-Path -LiteralPath $explicitTarget -PathType Container)) {
            throw "The given target directory does not exist: $explicitTarget"
        }
        $unityProjectRoot = Find-UnityProjectRoot $explicitTarget
        if (-not $unityProjectRoot) {
            throw "The given target is not a Unity project root (needs Assets and ProjectSettings): $explicitTarget"
        }
    } else {
        $unityProjectRoot = Find-UnityProjectRoot (Get-Location).Path
        if (-not $unityProjectRoot) {
            $unityProjectRoot = Find-UnityProjectRoot $env:BLENDER_MCP_UNINSTALLER
        }
    }

    if ($unityProjectRoot) {
        Write-Host "Unity project: $unityProjectRoot"
    } else {
        Write-Host 'No Unity project root was found; project-local MCP Server cleanup will be skipped.' -ForegroundColor Yellow
    }

    Write-Step 'Searching for Blender installations'
    $candidates = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)

    $knownRoots = @(
        (Join-Path $env:ProgramFiles 'Blender Foundation'),
        (Join-Path ${env:ProgramFiles(x86)} 'Blender Foundation'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Blender Foundation'),
        (Join-Path $env:LOCALAPPDATA 'Blender Foundation')
    ) | Where-Object { $_ }

    foreach ($root in $knownRoots) {
        if (Test-Path -LiteralPath $root) {
            Get-ChildItem -LiteralPath $root -Filter blender.exe -File -Recurse -ErrorAction SilentlyContinue |
                ForEach-Object { Add-BlenderCandidate $candidates $_.FullName }
        }
    }

    $uninstallRoots = @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*'
    )
    foreach ($entry in Get-ItemProperty $uninstallRoots -ErrorAction SilentlyContinue) {
        if ($entry.DisplayName -like 'Blender*') {
            Add-BlenderCandidate $candidates ([string]$entry.DisplayIcon)
            if ($entry.InstallLocation) {
                Add-BlenderCandidate $candidates (Join-Path ([string]$entry.InstallLocation) 'blender.exe')
            }
        }
    }

    $pathCommand = Get-Command blender.exe -ErrorAction SilentlyContinue
    if ($pathCommand) { Add-BlenderCandidate $candidates $pathCommand.Source }

    $steamRoots = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($steamKey in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam')) {
        $steam = Get-ItemProperty $steamKey -ErrorAction SilentlyContinue
        foreach ($property in @('SteamPath', 'InstallPath')) {
            if ($steam.$property) { [void]$steamRoots.Add(([string]$steam.$property).Replace('/', '\')) }
        }
    }
    foreach ($steamRoot in @($steamRoots)) {
        Add-BlenderCandidate $candidates (Join-Path $steamRoot 'steamapps\common\Blender\blender.exe')
        $libraryFile = Join-Path $steamRoot 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $libraryFile) {
            $libraryText = Get-Content -Raw -LiteralPath $libraryFile
            foreach ($match in [regex]::Matches($libraryText, '"path"\s+"([^"]+)"')) {
                $libraryRoot = $match.Groups[1].Value.Replace('\\', '\')
                Add-BlenderCandidate $candidates (Join-Path $libraryRoot 'steamapps\common\Blender\blender.exe')
            }
        }
    }

    $found = @($candidates | ForEach-Object { Get-BlenderVersion $_ } | Where-Object { $_ })
    $supported = @($found | Where-Object { $_.Major -eq 5 -and $_.Minor -in 1, 2 } | Sort-Object Major, Minor, Patch -Descending)

    if ($supported.Count -eq 0) {
        if ($found.Count) {
            Write-Host 'Found Blender, but no supported 5.1/5.2 installation:' -ForegroundColor Yellow
            $found | ForEach-Object { Write-Host "  Blender $($_.Version): $($_.Exe)" }
        } else {
            Write-Host 'No Blender installation was found.' -ForegroundColor Yellow
        }
        Write-Host 'Skipping Blender Extension removal, but continuing with MCP Server and client-configuration cleanup.' -ForegroundColor Yellow
    }

    if ($supported.Count) {
        $supported | ForEach-Object { Write-Host "  Found Blender $($_.Version): $($_.Exe)" }
    }

    $failures = [System.Collections.Generic.List[string]]::new()

    if ($blenderRunning -and (Test-BlenderBridge)) {
        Write-Step 'Stopping the MCP bridge inside the running Blender'
        $disableCode = @'
import bpy
key = "bl_ext.user_default.mcp"
result = {"was_enabled": key in bpy.context.preferences.addons, "disabled": False}
if result["was_enabled"]:
    bpy.ops.preferences.addon_disable(module=key)
    result["disabled"] = True
'@
        # Disabling the add-on runs its unregister(), which stops the bridge
        # server; the socket therefore closes mid-request and the response is
        # normally lost. The port is verified afterwards instead.
        $response = Send-BlenderBridge -Code $disableCode -TimeoutSec 30
        if ($response) { Write-Host "  Bridge response: $response" }
        else { Write-Host '  The bridge closed the connection while deactivating (expected).' }
        Start-Sleep -Seconds 1
        if (Test-BlenderBridge) {
            $bridgeStillUp = $true
            Write-Host '  The bridge is still listening; the running Blender keeps it until it is closed.' -ForegroundColor Yellow
        } else {
            Write-Host '  MCP bridge stopped - no Blender restart needed.' -ForegroundColor Green
        }
    } elseif ($blenderRunning) {
        Write-Step 'MCP bridge is not running; removing files directly'
        Write-Host '  The running Blender may still list the extension until it is closed; the stale entry is ignored on the next start.' -ForegroundColor Yellow
    }

    foreach ($blender in $supported) {
        Write-Step "Checking Blender $($blender.Version)"
        $before = (& $blender.Exe --command extension list 2>&1 | Out-String)
        if ($LASTEXITCODE -ne 0) {
            $failures.Add("Blender $($blender.Version): could not list installed extensions.")
            Write-Host '  Could not list installed extensions.' -ForegroundColor Red
            continue
        }

        # Blender's extension list prints package IDs at the start of a line.
        if ($before -notmatch '(?m)^\s*mcp(?:\s|:|$)') {
            Write-Host '  Official MCP extension is not installed; nothing to remove.' -ForegroundColor Yellow
            continue
        }

        Write-Step "Uninstalling MCP from Blender $($blender.Version)"
        & $blender.Exe --command extension remove mcp
        if ($LASTEXITCODE -ne 0) {
            $failures.Add("Blender $($blender.Version): extension remove returned exit code $LASTEXITCODE.")
            Write-Host '  Blender reported an uninstall error.' -ForegroundColor Red
            continue
        }

        $after = (& $blender.Exe --command extension list 2>&1 | Out-String)
        if ($LASTEXITCODE -ne 0 -or $after -match '(?m)^\s*mcp(?:\s|:|$)') {
            $failures.Add("Blender $($blender.Version): MCP still appears in the extension list after removal.")
            Write-Host '  Verification failed: MCP is still listed.' -ForegroundColor Red
            continue
        }

        Write-Host "  Blender $($blender.Version): official MCP extension removed and verified." -ForegroundColor Green
    }

    Write-Step 'Removing Codely CLI Blender MCP configuration'
    $codelyFolders = @(Get-CodelyCliFolders)
    if ($codelyFolders.Count -eq 0) {
        Write-Host '  No .codely-cli folder was found under the current user.' -ForegroundColor Yellow
    } else {
        foreach ($codelyFolder in $codelyFolders) {
            try {
                Remove-CodelyBlenderMcpServer -Folder $codelyFolder
            } catch {
                $failures.Add($_.Exception.Message)
                Write-Host "  Could not update Codely CLI settings: $($_.Exception.Message)" -ForegroundColor Red
            }
        }
    }

    Write-Step 'Removing the deployed official MCP Server'
    $serverRoots = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    if ($unityProjectRoot) {
        [void]$serverRoots.Add((Join-Path $unityProjectRoot '.blender-mcp'))
    }
    # Also clean the location used by earlier versions of this installer.
    [void]$serverRoots.Add((Join-Path $env:LOCALAPPDATA 'BlenderOfficialMCP'))
    foreach ($serverRoot in @($serverRoots)) {
        if (Test-Path -LiteralPath $serverRoot -PathType Container) {
            $resolvedServerRoot = (Resolve-Path -LiteralPath $serverRoot).Path.TrimEnd('\')
            $expectedServerRoot = [IO.Path]::GetFullPath($serverRoot).TrimEnd('\')
            if (-not [string]::Equals($resolvedServerRoot, $expectedServerRoot, [StringComparison]::OrdinalIgnoreCase)) {
                $failures.Add("Refusing to remove an unexpected MCP Server path: $resolvedServerRoot")
                continue
            }
            # A running Codely session's MCP server holds files inside the
            # deployment; stopping it is expected during an uninstall (that
            # session's Blender tools stop working).
            $serverProcs = @(Get-Process -ErrorAction SilentlyContinue |
                Where-Object { $_.Path -and $_.Path.StartsWith($resolvedServerRoot, [StringComparison]::OrdinalIgnoreCase) })
            if ($serverProcs.Count) {
                Write-Host "  Stopping processes holding the deployment: $(($serverProcs | ForEach-Object { $_.ProcessName }) -join ', ')"
                $serverProcs | Stop-Process -Force -ErrorAction SilentlyContinue
                Start-Sleep -Milliseconds 500
            }
            Remove-Item -LiteralPath $resolvedServerRoot -Recurse -Force
            if (Test-Path -LiteralPath $serverRoot) {
                $failures.Add("Could not remove deployed MCP Server directory: $serverRoot")
                Write-Host "  Server directory still exists: $serverRoot" -ForegroundColor Red
            } else {
                Write-Host "  Removed: $serverRoot" -ForegroundColor Green
            }
        } else {
            Write-Host "  No deployed MCP Server directory found: $serverRoot" -ForegroundColor Yellow
        }
    }

    if ($failures.Count) {
        Write-Host "`nOne or more items could not be processed:" -ForegroundColor Red
        $failures | ForEach-Object { Write-Host "  - $_" }
        exit 1
    }

    Write-Host "`nDone. The official Blender MCP extension, deployed MCP Server, and Codely CLI Blender configuration were removed." -ForegroundColor Green
    if ($blenderRunning) {
        if ($bridgeStillUp) {
            Write-Host 'Note: a Blender instance still holds the bridge; it stops when that Blender is closed.' -ForegroundColor Yellow
        } else {
            Write-Host 'Note: a Blender instance was open during the uninstall - it needs no action; the extension entry it may still show disappears when it is closed.' -ForegroundColor Yellow
        }
    }
    Write-Host 'This does not remove MCP configuration from Codex, Claude, VS Code, or other LLM clients.'
    Write-Host 'Blender Online Access is left unchanged because other extensions may use it.'
    exit 0
} catch {
    Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
