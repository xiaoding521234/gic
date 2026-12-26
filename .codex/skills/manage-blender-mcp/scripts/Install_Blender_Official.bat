@echo off
setlocal
title Blender Official Installer (bootstrap)

rem This is a BAT/PowerShell hybrid. Double-click this file to run it.
rem Detects a supported Blender (5.1/5.2). If none is installed, asks whether
rem to download and install the latest official Blender 5.2.x, lets the user
rem pick an install location (two recommended paths + a custom folder), then
rem installs the official MSI silently (one UAC prompt) and verifies the result.
rem
rem Options:
rem   --check-only      Only print status JSON and exit. No dialogs, no install.
rem   --yes             Skip the confirmation dialog (non-interactive install).
rem   --path "<dir>"    Install into this directory (skip the path dialog).
rem                     The directory is used verbatim by the MSI (INSTALL_ROOT),
rem                     so pass the exact target directory. Simple drive forms are
rem                     normalized to "<drive>:\Program Files\Blender Foundation"
rem                     ("D", "D:", "D盘", "D盘的Program Files", "D drive", "系统盘").
set "BLENDER_BOOTSTRAP=%~f0"
set "BLENDER_BOOTSTRAP_ARGS=%*"
powershell.exe -NoLogo -NoProfile -STA -ExecutionPolicy Bypass -Command ^
  "$text = [IO.File]::ReadAllText($env:BLENDER_BOOTSTRAP);" ^
  "$mark = '#--POWERSHELL-BLENDER-INSTALLER--';" ^
  "$pos = $text.LastIndexOf($mark);" ^
  "if ($pos -lt 0) { throw 'Installer payload is missing.' };" ^
  "Invoke-Expression $text.Substring($pos + $mark.Length)"
set "BOOTSTRAP_RESULT=%ERRORLEVEL%"
echo.
if "%BOOTSTRAP_RESULT%"=="0" echo Blender setup finished successfully.
if "%BOOTSTRAP_RESULT%"=="1" echo Blender setup failed. See the message above.
if "%BOOTSTRAP_RESULT%"=="2" echo Blender setup was declined by the user.
if "%BOOTSTRAP_RESULT%"=="3" echo No interactive desktop is available. Rerun with --yes --path "<directory>", or install Blender manually.
if "%BOOTSTRAP_RESULT%"=="4" echo No supported Blender installation was found (--check-only).
echo.
pause
exit /b %BOOTSTRAP_RESULT%

#--POWERSHELL-BLENDER-INSTALLER--
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }

function Write-Step([string]$Message) {
    Write-Host "`n==> $Message" -ForegroundColor Cyan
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

function Find-BlenderInstallations {
    # Same discovery as the MCP installer: known roots, uninstall registry,
    # PATH and Steam. Returns the SUPPORTED (5.1/5.2) installations, best first.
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
            foreach ($libraryMatch in [regex]::Matches($libraryText, '"path"\s+"([^"]+)"')) {
                $libraryRoot = $libraryMatch.Groups[1].Value.Replace('\\', '\')
                Add-BlenderCandidate $candidates (Join-Path $libraryRoot 'steamapps\common\Blender\blender.exe')
            }
        }
    }

    $found = @($candidates | ForEach-Object { Get-BlenderVersion $_ } | Where-Object { $_ })
    return @($found | Where-Object { $_.Major -eq 5 -and $_.Minor -in 1, 2 } | Sort-Object Major, Minor, Patch -Descending)
}

function Get-RecommendedPaths {
    # 1) The standard system-drive location.
    # 2) The non-system fixed drive with the most free space; when only one
    #    drive exists, fall back to a user-writable location instead.
    $recommended = New-Object System.Collections.Generic.List[string]
    $recommended.Add((Join-Path $env:ProgramFiles 'Blender Foundation'))

    # Largest non-system FIXED drive (removable/network drives are skipped).
    $bestName = $null
    $bestFree = -1L
    foreach ($driveInfo in [System.IO.DriveInfo]::GetDrives()) {
        if ($driveInfo.DriveType -ne [System.IO.DriveType]::Fixed) { continue }
        if (-not $driveInfo.IsReady) { continue }
        if ("$($driveInfo.Name.TrimEnd('\'))" -ieq $env:SystemDrive) { continue }
        try { $free = $driveInfo.AvailableFreeSpace } catch { continue }
        if ($free -gt $bestFree) { $bestFree = $free; $bestName = $driveInfo.Name.TrimEnd('\') }
    }
    if ($bestName) {
        $recommended.Add("$bestName\Program Files\Blender Foundation")
    } else {
        $recommended.Add((Join-Path $env:LOCALAPPDATA 'Programs\Blender Foundation'))
    }
    return $recommended
}

function Show-ConfirmDialog {
    Add-Type -AssemblyName System.Windows.Forms
    $answer = [System.Windows.Forms.MessageBox]::Show(
        "检测到您没有安装 Blender 5.1/5.2。`n`n是否要自动下载并安装 Blender？`n（安装时 Windows 会弹出一次管理员确认）`n`nNo supported Blender installation was detected. Install Blender automatically?`n(One administrator confirmation will appear during installation.)",
        'Blender MCP - Blender 安装',
        [System.Windows.Forms.MessageBoxButtons]::YesNo,
        [System.Windows.Forms.MessageBoxIcon]::Question)
    return ($answer -eq [System.Windows.Forms.DialogResult]::Yes)
}

function Show-InstallPathDialog {
    # Two recommended paths + a custom-folder option. Returns the chosen
    # directory, or $null when the dialog was cancelled.
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing

    $recommended = Get-RecommendedPaths
    $form = New-Object System.Windows.Forms.Form
    $form.Text = '选择 Blender 安装路径 / Choose Blender install location'
    $form.FormBorderStyle = 'FixedDialog'
    $form.StartPosition = 'CenterScreen'
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false
    $form.TopMost = $true
    $form.Size = New-Object System.Drawing.Size(660, 240)
    $script:selectedInstallPath = $null

    $label = New-Object System.Windows.Forms.Label
    $label.Text = 'Blender 将安装到以下位置（Blender Foundation 根目录）:'
    $label.Location = New-Object System.Drawing.Point(14, 14)
    $label.Size = New-Object System.Drawing.Size(620, 20)
    $form.Controls.Add($label)

    $y = 44
    foreach ($recPath in $recommended) {
        $button = New-Object System.Windows.Forms.Button
        $button.Text = "安装到 $recPath （推荐）"
        $button.Size = New-Object System.Drawing.Size(620, 44)
        $button.Location = New-Object System.Drawing.Point(14, $y)
        $button.Tag = $recPath
        $button.Add_Click({ $script:selectedInstallPath = $this.Tag; $form.Close() })
        $form.Controls.Add($button)
        $y += 52
    }

    $custom = New-Object System.Windows.Forms.Button
    $custom.Text = '自定义路径… / Choose folder…'
    $custom.Size = New-Object System.Drawing.Size(620, 44)
    $custom.Location = New-Object System.Drawing.Point(14, $y)
    $custom.Add_Click({
        $browser = New-Object System.Windows.Forms.FolderBrowserDialog
        $browser.Description = '选择 Blender 安装目录（Blender Foundation 根目录）'
        $browser.ShowNewFolderButton = $true
        if ($browser.ShowDialog($form) -eq [System.Windows.Forms.DialogResult]::OK) {
            $script:selectedInstallPath = $browser.SelectedPath
            $form.Close()
        }
    })
    $form.Controls.Add($custom)

    [void]$form.ShowDialog()
    $form.Dispose()
    return $script:selectedInstallPath
}

# ---------------------------------------------------------------------------
# Path normalization: --path values are often natural language ("D盘",
# "d:", "D drive", "系统盘", "D盘的Program Files"), not exact directories.
# The Blender MSI (CPack/WiX) only understands one directory property
# (INSTALL_ROOT) and uses its value VERBATIM as the install directory, so
# fuzzy input must be resolved to a concrete directory BEFORE msiexec runs.
# Anything unresolvable fails fast with a clear error instead of installing
# to a wrong location; richer natural language ("largest free drive") is
# the calling agent's job to resolve before invoking this script.
# ---------------------------------------------------------------------------
function Resolve-InstallPath {
    param([string]$InputPath)
    if (-not $InputPath -or -not $InputPath.Trim()) {
        throw 'No install directory provided. Pass the target directory with --path "<directory>".'
    }
    $p = $InputPath.Trim().Trim('"').Trim("'", ' ').Trim()
    $p = $p -replace '/', '\'
    $p = $p.Trim('\', ' ')

    $sysDrive = ($env:SystemDrive -replace ':', '')
    $drive = $null
    $frag = ''

    # "D", "D:", "D盘", "D盘的...", "D drive", "D磁盘", "D:\..." all identify drive D.
    $m = [regex]::Match($p, '^([A-Za-z])\s*(:|:盘|盘|磁盘|的|drive|disk|-)?\s*(.*)$', 'IgnoreCase')
    if ($m.Success -and ($m.Groups[2].Value -ne '' -or $m.Groups[3].Value -eq '')) {
        $drive = $m.Groups[1].Value.ToUpper()
        $frag = ($m.Groups[3].Value -replace '^[的\s-]+', '').Trim('\', ' ')
    } elseif ($p -imatch '^(系统盘|系统硬盘|system\s*drive)\s*(.*)$') {
        $drive = $sysDrive
        $frag = ($Matches[2] -replace '^[的\s-]+', '').Trim('\', ' ')
    } elseif ($p -imatch '^(program files|程序文件)(\s*\\.*)?$') {
        $drive = $sysDrive
        $frag = $p.Trim('\', ' ')
    } else {
        throw "Cannot interpret install directory '$InputPath'. Pass an exact directory (e.g. 'D:\MyApps\Blender'), a drive ('D' / 'D盘' / 'D drive' / 'D盘的Program Files'), or 'Program Files\Blender Foundation' for the system drive."
    }

    $result = ''
    if ($frag -eq '' -or $frag -imatch '^(program files|程序文件)(\s*\\.*)?$') {
        # Drive-only or Program-Files-only input: use the conventional root.
        $result = "${drive}:\Program Files\Blender Foundation"
    } else {
        # Explicit directory: use verbatim (the MSI lands files directly in it).
        $result = "${drive}:\" + $frag
    }

    $result = [IO.Path]::GetFullPath($result)
    if ($result -match '^[A-Za-z]:') {
        $driveRoot = $result.Substring(0, 3)
        if (-not (Test-Path -LiteralPath $driveRoot)) {
            throw "Drive '$driveRoot' does not exist on this machine, so '$InputPath' cannot be used as the install directory."
        }
    }
    return $result
}

# ---------------------------------------------------------------------------
# Option parsing (the BAT wrapper forwards all arguments as one string)
# ---------------------------------------------------------------------------
$rawArgs = "$env:BLENDER_BOOTSTRAP_ARGS"
$tokens = @([regex]::Matches($rawArgs, '"([^"]*)"|(\S+)') |
    ForEach-Object { if ($_.Groups[1].Success) { $_.Groups[1].Value } else { $_.Groups[2].Value } })
$checkOnly = $false
$assumeYes = $false
$chosenPath = $null
$idx = 0
while ($idx -lt $tokens.Count) {
    $tok = $tokens[$idx]
    if ($tok -eq '--check-only') { $checkOnly = $true; $idx++ }
    elseif ($tok -eq '--yes') { $assumeYes = $true; $idx++ }
    elseif ($tok -eq '--path') {
        $idx++
        if ($idx -ge $tokens.Count) { throw 'Missing value after --path.' }
        $chosenPath = $tokens[$idx]
        $idx++
    }
    else { throw "Unknown option: $tok" }
}

# ---------------------------------------------------------------------------
# Check-only mode: print status JSON, no dialogs, no side effects
# ---------------------------------------------------------------------------
if ($checkOnly) {
    # @( ) re-arrays the function output: PowerShell unrolls returned arrays in
    # the pipeline, and a bare PSCustomObject has no usable .Count in PS 5.1.
    $supported = @(Find-BlenderInstallations)
    if ($supported.Count) {
        $result = [ordered]@{ supportedBlenderFound = $true; version = $supported[0].Version; path = $supported[0].Exe }
        Write-Output ($result | ConvertTo-Json -Compress)
        exit 0
    }
    Write-Output '{"supportedBlenderFound":false,"version":null,"path":null}'
    exit 4
}

try {
    Write-Host 'Blender official installer (bootstrap for the Blender MCP skill)' -ForegroundColor Green
    Write-Host 'Supported Blender versions: 5.1 and 5.2'

    $supported = @(Find-BlenderInstallations)
    if ($supported.Count) {
        foreach ($blender in $supported) {
            Write-Host "  Found Blender $($blender.Version): $($blender.Exe)"
        }
        Write-Host 'Blender is already installed; nothing to do.'
        exit 0
    }
    Write-Host 'No supported Blender installation was found.' -ForegroundColor Yellow

    if (-not $assumeYes) {
        try {
            $confirmed = Show-ConfirmDialog
        } catch {
            Write-Host 'ERROR: No interactive desktop is available to show the confirmation dialog.' -ForegroundColor Red
            Write-Host 'Rerun with --yes --path "<directory>", or install Blender manually: https://www.blender.org/download/'
            exit 3
        }
        if (-not $confirmed) {
            Write-Host 'Installation was declined by the user.' -ForegroundColor Yellow
            exit 2
        }
    }

    if (-not $chosenPath) {
        try {
            $chosenPath = Show-InstallPathDialog
        } catch {
            Write-Host 'ERROR: No interactive desktop is available to show the path selection dialog.' -ForegroundColor Red
            Write-Host 'Rerun with --yes --path "<directory>", or install Blender manually: https://www.blender.org/download/'
            exit 3
        }
        if (-not $chosenPath) {
            Write-Host 'Path selection was cancelled by the user.' -ForegroundColor Yellow
            exit 2
        }
    }

    Write-Step 'Locating the latest official Blender 5.2.x release'
    $listingBases = @(
        'https://download.blender.org/release/Blender5.2/',
        'https://mirror.clarku.edu/blender/release/Blender5.2/'
    )
    $downloadUrl = $null
    foreach ($base in $listingBases) {
        try {
            $listing = Invoke-WebRequest -UseBasicParsing -Uri $base
            $msiMatches = [regex]::Matches($listing.Content, 'blender-5\.2\.(\d+)-windows-x64\.msi')
            if ($msiMatches.Count) {
                $latest = $msiMatches | Sort-Object { [int]$_.Groups[1].Value } -Descending | Select-Object -First 1
                $downloadUrl = $base + $latest.Value
                break
            }
        } catch { }
    }
    if (-not $downloadUrl) {
        throw 'Could not locate the official Blender 5.2.x Windows MSI on download.blender.org or the fallback mirror. Download Blender manually: https://www.blender.org/download/'
    }
    Write-Host "  $downloadUrl"

    $workDir = Join-Path $env:TEMP ("blender-official-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $workDir | Out-Null
    $msiPath = Join-Path $workDir 'blender.msi'

    try {
        Write-Step 'Downloading the official Blender MSI (several hundred MB)'
        Invoke-WebRequest -UseBasicParsing -Uri $downloadUrl -OutFile $msiPath

        Write-Step "Resolving install directory"
        $installDir = Resolve-InstallPath $chosenPath
        Write-Host "  $chosenPath -> $installDir"
        Write-Step "Installing Blender into $installDir"
        $msiLog = Join-Path $env:TEMP 'blender-msi-install.log'
        # Blender's MSI (CPack/WiX) drives everything from INSTALL_ROOT and uses
        # it verbatim; INSTALLDIR is the generic WiX name this MSI ignores, kept
        # only for compatibility with other-convention MSIs (harmless here).
        $argList = "/i `"$msiPath`" INSTALL_ROOT=`"$installDir`" INSTALLDIR=`"$installDir`" /qn /norestart /l*e `"$msiLog`""
        try {
            $process = Start-Process msiexec.exe -ArgumentList $argList -Verb RunAs -Wait -PassThru
        } catch {
            Write-Host 'The administrator confirmation (UAC) was declined.' -ForegroundColor Yellow
            exit 2
        }
        if ($process.ExitCode -ne 0 -and $process.ExitCode -ne 3010) {
            if (Test-Path -LiteralPath $msiLog) {
                Get-Content -LiteralPath $msiLog -Tail 5 | ForEach-Object { Write-Host "  $_" }
            }
            throw "The Blender MSI installer failed with exit code $($process.ExitCode). Log: $msiLog"
        }
    } finally {
        Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
    }

    Write-Step 'Verifying the installation'
    $supported = @(Find-BlenderInstallations)
    if (-not $supported.Count) {
        throw 'Blender reported success but no supported blender.exe could be found afterwards. Check the MSI log: %TEMP%\blender-msi-install.log'
    }
    foreach ($blender in $supported) {
        Write-Host "  Found Blender $($blender.Version): $($blender.Exe)"
    }
    $expectedRoot = $installDir
    $inExpected = @($supported | Where-Object { $_.Exe.StartsWith($expectedRoot, [StringComparison]::OrdinalIgnoreCase) })
    if (-not $inExpected.Count) {
        Write-Host "  Note: Blender was not found under $expectedRoot (the MSI may have used its default location)." -ForegroundColor Yellow
    }

    Write-Host "`nBlender installation finished successfully." -ForegroundColor Green
    Write-Host 'Continue with the Blender MCP installer (Install_Blender_Official_MCP) to deploy the MCP bridge.'
    exit 0
} catch {
    Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
