@echo off
setlocal
title Blender Official MCP Installer

rem This is a BAT/PowerShell hybrid. Double-click this file to run it.
rem Optional first argument or BLENDER_MCP_TARGET env var: Unity project root
rem to deploy into. Without it, the script resolves the target from the CWD.
set "BLENDER_MCP_INSTALLER=%~f0"
if not "%~1"=="" set "BLENDER_MCP_TARGET=%~1"
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -Command ^
  "$text = [IO.File]::ReadAllText($env:BLENDER_MCP_INSTALLER);" ^
  "$mark = '#--POWERSHELL-INSTALLER--';" ^
  "$pos = $text.LastIndexOf($mark);" ^
  "if ($pos -lt 0) { throw 'Installer payload is missing.' };" ^
  "Invoke-Expression $text.Substring($pos + $mark.Length)"
set "INSTALL_RESULT=%ERRORLEVEL%"
echo.
if not "%INSTALL_RESULT%"=="0" (
  echo Installation failed. See the message above.
) else (
  echo Installation finished successfully.
)
echo.
pause
exit /b %INSTALL_RESULT%

#--POWERSHELL-INSTALLER--
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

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

function Get-UvExecutable {
    $command = Get-Command uv.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    foreach ($candidate in @(
        (Join-Path $env:USERPROFILE '.local\bin\uv.exe'),
        (Join-Path $env:LOCALAPPDATA 'uv\bin\uv.exe')
    )) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    return $null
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

    # Search the current user's profile for non-default installations too.
    Get-ChildItem -LiteralPath $env:USERPROFILE -Directory -Force -Recurse -Filter '.codely-cli' -ErrorAction SilentlyContinue |
        ForEach-Object { [void]$folders.Add($_.FullName) }
    return @($folders)
}

function Set-CodelyBlenderMcpServer([string]$Folder, [string]$ServerExe) {
    $settingsPath = Join-Path $Folder 'settings.json'
    if (Test-Path -LiteralPath $settingsPath) {
        try {
            $settings = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-Json
        } catch {
            throw "Codely CLI settings.json is not valid JSON: $settingsPath"
        }
        if ($null -eq $settings) { $settings = [pscustomobject]@{} }

        $backupPath = "$settingsPath.backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
        Copy-Item -LiteralPath $settingsPath -Destination $backupPath -ErrorAction Stop
        Write-Host "  Backed up existing settings: $backupPath"
    } else {
        $settings = [pscustomobject]@{}
    }

    if ($null -eq $settings.PSObject.Properties['mcpServers']) {
        $settings | Add-Member -NotePropertyName mcpServers -NotePropertyValue ([pscustomobject]@{})
    }
    if ($null -eq $settings.mcpServers) {
        $settings.mcpServers = [pscustomobject]@{}
    }

    # Do not launch the server for Codely via 'uv run': uv re-resolves the upstream
    # project dependencies on every start, whose MCP SDK constraint is only
    # lower-bounded and therefore installs the incompatible 2.x SDK, crashing the
    # server on import. Point Codely at the pinned executable verified above.
    $blenderServer = [pscustomobject][ordered]@{
        command = $ServerExe
        args = @()
    }
    if ($null -eq $settings.mcpServers.PSObject.Properties['blender']) {
        $settings.mcpServers | Add-Member -NotePropertyName blender -NotePropertyValue $blenderServer
    } else {
        $settings.mcpServers.blender = $blenderServer
    }

    $json = $settings | ConvertTo-Json -Depth 20
    [IO.File]::WriteAllText($settingsPath, $json + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
    Write-Host "  Updated Codely CLI MCP configuration: $settingsPath" -ForegroundColor Green
}

try {
    Write-Host 'Blender Official MCP automatic installer' -ForegroundColor Green
    Write-Host 'Supported Blender versions: 5.1 and 5.2'

    # Blender may stay open: it is never closed or restarted by this installer.
    # Versions whose GUI is currently running are "hot activated" instead - the
    # freshly installed extension is enabled inside the running instance with a
    # small Python snippet, so the bridge comes up without a restart.
    $blenderProcesses = @(Get-Process blender -ErrorAction SilentlyContinue)
    $runningBlenderPaths = @($blenderProcesses | ForEach-Object { "$($_.Path)" } | Where-Object { $_ })
    $unknownRunning = $blenderProcesses.Count -gt $runningBlenderPaths.Count
    if ($blenderProcesses.Count -gt 0) {
        Write-Host 'Blender is currently running; open instances will be activated in place (no restart needed).' -ForegroundColor Yellow
        if ($unknownRunning) {
            Write-Host '  Some running Blender processes could not be identified; hot mode is used for every supported version.' -ForegroundColor Yellow
        }
    }
    $hotVersions = @()

    # Deployment target resolution:
    #   BLENDER_MCP_TARGET (argument or env var)  >  CWD  >  script location.
    # The script itself lives in the skill folder, so the target is normally
    # passed explicitly or resolved from the Codely shell's working directory.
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
            $unityProjectRoot = Find-UnityProjectRoot $env:BLENDER_MCP_INSTALLER
        }
        if (-not $unityProjectRoot) {
            throw 'Could not find a Unity project root. Pass the Unity project path as the first argument (or BLENDER_MCP_TARGET env var), or run the script from inside a Unity project.'
        }
    }
    Write-Host "Unity project: $unityProjectRoot"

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

    # Common Steam library locations, including extra libraries declared by Steam.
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
        throw 'Install Blender 5.1 or 5.2, then run this installer again.'
    }

    $supported | ForEach-Object { Write-Host "  Found Blender $($_.Version): $($_.Exe)" }

    Write-Step 'Reading the current official MCP download link'
    $pageUrl = 'https://www.blender.org/lab/mcp-server/'
    $page = Invoke-WebRequest -UseBasicParsing -Uri $pageUrl
    $links = @($page.Links | ForEach-Object href) +
        @([regex]::Matches($page.Content, 'href=["'']([^"'']*mcp-[^"'']+\.zip[^"'']*)["'']') |
            ForEach-Object { $_.Groups[1].Value })
    $downloadUrl = $links |
        ForEach-Object { [Net.WebUtility]::HtmlDecode($_) } |
        Where-Object { $_ -match '^https://projects\.blender\.org/lab/blender_mcp/releases/download/.+/mcp-[^/?]+\.zip(?:\?.*)?$' } |
        Select-Object -First 1

    if (-not $downloadUrl) {
        throw "The official page did not expose a recognized MCP add-on download. The page may have changed: $pageUrl"
    }
    Write-Host "  $downloadUrl"

    $workDir = Join-Path $env:TEMP ("blender-official-mcp-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $workDir | Out-Null
    $zipPath = Join-Path $workDir 'mcp.zip'

    try {
        Write-Step 'Downloading and validating the official extension package'
        Invoke-WebRequest -UseBasicParsing -Uri $downloadUrl -OutFile $zipPath

        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $archive = [IO.Compression.ZipFile]::OpenRead($zipPath)
        try {
            $manifestEntry = $archive.Entries | Where-Object { $_.FullName -eq 'blender_manifest.toml' } | Select-Object -First 1
            if (-not $manifestEntry) { throw 'Downloaded ZIP has no root blender_manifest.toml.' }
            $reader = [IO.StreamReader]::new($manifestEntry.Open())
            try { $manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
        } finally {
            $archive.Dispose()
        }

        if ($manifest -notmatch '(?m)^id\s*=\s*"mcp"\s*$' -or
            $manifest -notmatch '(?m)^website\s*=\s*"https://www\.blender\.org/lab/mcp-server/"\s*$' -or
            $manifest -notmatch '(?m)^maintainer\s*=\s*"Blender Lab"\s*$') {
            throw 'Downloaded package identity does not match the official Blender Lab MCP extension.'
        }

        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zipPath).Hash
        Write-Host "  SHA-256: $hash"

        # Deployment root for the MCP Server and the hot-activation snippet.
        $serverRoot = Join-Path $unityProjectRoot '.blender-mcp'
        $activatePath = Join-Path $serverRoot 'activate-blender-mcp.py'

        foreach ($blender in $supported) {
            Write-Step "Installing into Blender $($blender.Version)"

            # Make reruns safe. A previous run may have installed the extension and
            # then failed while configuring preferences.
            $extensionList = (& $blender.Exe --command extension list 2>&1 | Out-String)
            if ($LASTEXITCODE -ne 0) {
                throw "Could not list Blender extensions (exit code $LASTEXITCODE)."
            }

            if ($extensionList -match '(?m)^\s*mcp(?:\s|:|$)') {
                Write-Host '  Official MCP extension is already installed; keeping the installed package.' -ForegroundColor Yellow
            } else {
                # user_default is Blender's locally managed per-user extension repository.
                & $blender.Exe --command extension install-file -r user_default -e $zipPath
                if ($LASTEXITCODE -ne 0) {
                    throw "Blender extension installation failed with exit code $LASTEXITCODE."
                }
            }

            if ($runningBlenderPaths -icontains $blender.Exe -or $unknownRunning) {
                # The running GUI owns its user preferences; writing them from a
                # second instance would race with the GUI's own save on exit.
                # The running instance is activated in place with the snippet
                # written below (hot mode), so no restart is needed.
                $hotVersions += $blender.Version
                Write-Host "  Blender $($blender.Version): files installed; the running instance will be activated in place (hot mode)." -ForegroundColor Yellow
            } else {
                # The official add-on already implements delayed auto-start. It requires
                # Online Access, so persist both settings and save the user preferences.
                $configure = @'
import bpy

addon_key = "bl_ext.user_default.mcp"
prefs = bpy.context.preferences

if hasattr(prefs.system, "use_online_access"):
    prefs.system.use_online_access = True

addon = prefs.addons.get(addon_key)
if addon is None:
    bpy.ops.preferences.addon_enable(module=addon_key)
    addon = prefs.addons.get(addon_key)
if addon is None:
    raise RuntimeError("Official MCP extension could not be enabled: " + addon_key)

addon.preferences.use_autostart = True
addon.preferences.autostart_delay = 1.0
bpy.ops.wm.save_userpref()
print("MCP_CONFIG_OK")
'@
                # Do not pass Python source through --python-expr. Windows PowerShell's
                # native argument quoting can strip quotes contained inside a multiline
                # expression. A UTF-8 temporary script is reliable for paths and quotes.
                $configurePath = Join-Path $workDir ("configure-mcp-$($blender.Major)-$($blender.Minor)-$($blender.Patch).py")
                [IO.File]::WriteAllText($configurePath, $configure, [Text.UTF8Encoding]::new($false))
                & $blender.Exe --background --online-mode --python-exit-code 10 --python $configurePath
                if ($LASTEXITCODE -ne 0) {
                    throw "MCP auto-start configuration failed with exit code $LASTEXITCODE."
                }

                Write-Host "  Blender $($blender.Version): installed, enabled, Online Access enabled, Auto Start enabled." -ForegroundColor Green
            }
        }

        if ($hotVersions.Count -gt 0) {
            # Blender is open: offer a one-paste activation instead of a restart.
            # The snippet is idempotent and works for every supported version;
            # enabling the add-on runs its register(), which schedules the
            # delayed auto-start (the bridge opens about one second later).
            Write-Step 'Preparing hot activation for the running Blender'
            New-Item -ItemType Directory -Path $serverRoot -Force | Out-Null
            $activateSnippet = @'
# Activate the Blender Lab MCP bridge inside this running Blender instance.
# Paste into the Python Console (Scripting workspace) or run from the Text
# Editor. Safe to run more than once.
import bpy

key = "bl_ext.user_default.mcp"
prefs = bpy.context.preferences

if not bpy.app.online_access:
    if getattr(bpy.app, "online_access_override", False):
        raise RuntimeError(
            "Blender was launched with --offline-mode; the MCP bridge needs "
            "online access. Relaunch Blender without --offline-mode.")
    prefs.system.use_online_access = True

# Disabling first makes register() run again on an already-enabled add-on.
if key in prefs.addons:
    bpy.ops.preferences.addon_disable(module=key)

bpy.ops.preferences.addon_enable(module=key)
addon = prefs.addons.get(key)
if addon is None:
    raise RuntimeError(
        "The MCP extension is not installed in this Blender "
        "(bl_ext.user_default.mcp). Run the installer first.")

addon.preferences.use_autostart = True
addon.preferences.autostart_delay = 1.0
bpy.ops.wm.save_userpref()
print("MCP bridge activated - the server starts in about one second on 127.0.0.1:9876.")
'@
            [IO.File]::WriteAllText($activatePath, $activateSnippet, [Text.UTF8Encoding]::new($false))
            try {
                Set-Clipboard -Value $activateSnippet
                Write-Host '  The activation snippet has been copied to the clipboard.' -ForegroundColor Green
            } catch {
                Write-Host '  (Could not access the clipboard; use the snippet file below.)' -ForegroundColor Yellow
            }
            Write-Host "  Snippet file: $activatePath" -ForegroundColor Green
            Write-Host '  In the running Blender: open the Python Console (Scripting workspace),' -ForegroundColor Green
            Write-Host '  paste the snippet and press Enter. The bridge starts about one second later.' -ForegroundColor Green
        }

        Write-Step 'Deploying the official Blender MCP Server for Llama.cpp'
        # Keep generated server files project-local but outside Assets, so Unity does
        # not import them and the project remains portable. ($serverRoot is defined
        # above, next to the hot-activation snippet path.)
        $serverSource = Join-Path $serverRoot 'source'
        $serverVenv = Join-Path $serverRoot '.venv'
        $serverExe = Join-Path $serverVenv 'Scripts\blender-mcp.exe'
        $serverRepository = 'https://projects.blender.org/lab/blender_mcp.git'

        $uvExe = Get-UvExecutable
        if (-not $uvExe) {
            $winget = Get-Command winget.exe -ErrorAction SilentlyContinue
            if (-not $winget) {
                throw 'uv is required to deploy the official MCP Server, but neither uv nor winget was found. Install uv from https://docs.astral.sh/uv/getting-started/installation/ and run this installer again.'
            }

            Write-Host '  uv is missing; installing it with Windows Package Manager...' -ForegroundColor Yellow
            & $winget.Source install --id astral-sh.uv --exact --source winget --accept-package-agreements --accept-source-agreements
            if ($LASTEXITCODE -ne 0) {
                throw "Windows Package Manager could not install uv (exit code $LASTEXITCODE)."
            }
            $uvExe = Get-UvExecutable
            if (-not $uvExe) {
                throw 'uv was installed but is not yet available. Open a new terminal once, then run this installer again.'
            }
        }

        $gitExe = Get-Command git.exe -ErrorAction SilentlyContinue
        if (-not $gitExe) {
            $winget = Get-Command winget.exe -ErrorAction SilentlyContinue
            if (-not $winget) {
                throw 'Git is required to download the official MCP Server, but neither Git nor winget was found. Install Git and run this installer again.'
            }
            Write-Host '  Git is missing; installing it with Windows Package Manager...' -ForegroundColor Yellow
            & $winget.Source install --id Git.Git --exact --source winget --accept-package-agreements --accept-source-agreements
            if ($LASTEXITCODE -ne 0) { throw "Windows Package Manager could not install Git (exit code $LASTEXITCODE)." }
            $gitExe = Get-Command git.exe -ErrorAction SilentlyContinue
            if (-not $gitExe) { throw 'Git was installed but is not yet available. Open a new terminal once, then run this installer again.' }
        }

        if (-not (Test-Path -LiteralPath $serverSource)) {
            Write-Host '  Cloning the official Blender MCP Server source...'
            New-Item -ItemType Directory -Path $serverRoot -Force | Out-Null
            & $gitExe.Source clone --depth 1 $serverRepository $serverSource
            if ($LASTEXITCODE -ne 0) { throw "Could not clone the official MCP Server repository (exit code $LASTEXITCODE)." }
        } else {
            Write-Host "  Reusing deployed server source: $serverSource"
        }

        $projectPath = Join-Path $serverSource 'mcp\pyproject.toml'
        if (-not (Test-Path -LiteralPath $projectPath)) { throw 'The deployed MCP Server source does not contain mcp\pyproject.toml.' }
        $origin = (& $gitExe.Source -C $serverSource remote get-url origin 2>$null | Out-String).Trim()
        if ($origin -notmatch '^https://projects\.blender\.org/lab/blender_mcp(?:\.git)?$') {
            throw 'The deployed MCP Server source is not linked to the official Blender Lab repository.'
        }
        $projectFile = Get-Content -Raw -LiteralPath $projectPath
        if ($projectFile -notmatch '(?m)^name\s*=\s*"blender-mcp"\s*$') {
            throw 'Deployed source identity does not match the official Blender MCP Server.'
        }

        Write-Host '  Creating/updating the isolated server environment...'
        if (-not (Test-Path -LiteralPath (Join-Path $serverVenv 'Scripts\python.exe'))) {
            & $uvExe venv $serverVenv
            if ($LASTEXITCODE -ne 0) { throw "uv could not create the server environment (exit code $LASTEXITCODE)." }
        }
        # A running Codely session's MCP server holds blender-mcp.exe inside the
        # venv; uv cannot upgrade files that are executing. Stop those processes
        # first - expected during an idempotent rerun; that session's Blender
        # tools come back after a Codely CLI restart (the direct bridge keeps
        # working in the meantime). POSIX platforms have no such file lock.
        $serverProcs = @(Get-Process -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -and $_.Path.StartsWith($serverRoot, [StringComparison]::OrdinalIgnoreCase) })
        if ($serverProcs.Count) {
            Write-Host "  Stopping processes holding the deployment: $(($serverProcs | ForEach-Object { $_.ProcessName }) -join ', ')"
            $serverProcs | Stop-Process -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 500
        }
        # The current official server source uses the MCP Python SDK 1.x FastMCP
        # API. Its upstream dependency is only lower-bounded, which currently
        # resolves to incompatible MCP SDK 2.x unless we explicitly constrain it.
        & $uvExe pip install --python (Join-Path $serverVenv 'Scripts\python.exe') --upgrade (Join-Path $serverSource 'mcp') 'mcp[cli]>=1.2.0,<2'
        if ($LASTEXITCODE -ne 0) { throw "uv could not install the official MCP Server (exit code $LASTEXITCODE)." }
        if (-not (Test-Path -LiteralPath $serverExe)) {
            throw 'The MCP Server executable was not created after installation.'
        }
        & $serverExe --help | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'The installed MCP Server failed its --help verification.' }

        $startHttpPath = Join-Path $serverRoot 'Start-Blender-MCP-HTTP.cmd'
        # Host and port are passed as CLI arguments; no environment variables needed.
        $startHttp = @"
@echo off
"$serverExe" --transport http --host 127.0.0.1 --port 9191
"@
        [IO.File]::WriteAllText($startHttpPath, $startHttp, [Text.UTF8Encoding]::new($false))

        $llamaGuidePath = Join-Path $serverRoot 'LLAMA_CPP_SETUP.txt'
        $llamaGuide = @"
Official Blender MCP Server deployment complete.

1. Start Blender. The installed MCP add-on starts its local bridge automatically.
2. Start your llama-server, then run Start-Blender-MCP-HTTP.cmd from this folder.
3. In llama.cpp Web UI: Settings > MCP > Add New Server.
4. Enter: http://127.0.0.1:9191/
5. Enable the MCP server for each new chat.

The MCP HTTP server and Blender bridge are intentionally bound to localhost only.
Source: https://projects.blender.org/lab/blender_mcp/wiki/Llama.cpp
"@
        [IO.File]::WriteAllText($llamaGuidePath, $llamaGuide, [Text.UTF8Encoding]::new($false))

        Write-Host "  MCP Server deployed: $serverExe" -ForegroundColor Green
        Write-Host "  Llama.cpp launcher created: $startHttpPath" -ForegroundColor Green

        Write-Step 'Configuring Codely CLI, if installed'
        $codelyFolders = @(Get-CodelyCliFolders)
        if ($codelyFolders.Count -eq 0) {
            Write-Host '  No .codely-cli folder was found under the current user; skipped Codely CLI configuration.' -ForegroundColor Yellow
        } else {
            foreach ($codelyFolder in $codelyFolders) {
                Set-CodelyBlenderMcpServer -Folder $codelyFolder -ServerExe $serverExe
            }
        }
    } finally {
        if (Test-Path -LiteralPath $workDir) {
            Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    Write-Host "`nDone." -ForegroundColor Green
    if ($hotVersions.Count -gt 0) {
        Write-Host 'Waiting up to 60 seconds for the MCP bridge (127.0.0.1:9876)...' -ForegroundColor Green
        Write-Host '  (Paste the snippet in the running Blender to bring it up.)'
        $bridgeUp = $false
        for ($i = 0; $i -lt 20; $i++) {
            if (Test-BlenderBridge) { $bridgeUp = $true; break }
            Start-Sleep -Seconds 3
        }
        if ($bridgeUp) {
            Write-Host 'Hot activation verified: the MCP bridge is up. No Blender restart needed.' -ForegroundColor Green
        } else {
            Write-Host 'The bridge is not up yet. Paste the snippet in the running Blender (see above),' -ForegroundColor Yellow
            Write-Host 'then verify with the Check_Blender_MCP script from the skill.' -ForegroundColor Yellow
        }
    } else {
        Write-Host 'Start Blender; the MCP bridge server starts about one second after Blender opens.'
    }
    Write-Host "For Llama.cpp, run: $unityProjectRoot\.blender-mcp\Start-Blender-MCP-HTTP.cmd"
    exit 0
} catch {
    Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
