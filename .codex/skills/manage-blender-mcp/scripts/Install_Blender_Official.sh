#!/usr/bin/env bash
# Blender Official installer (bootstrap for the Blender MCP skill) for macOS/Linux.
# Mirrors Install_Blender_Official.bat (Windows); keep both in sync.
# Supported Blender versions: 5.1 and 5.2. Compatible with macOS's stock bash 3.2.
#
# Detects a supported Blender. If none is installed: asks whether to download and
# install the latest official Blender 5.2.x (native dialog), lets the user pick an
# install location (two recommended paths + a custom folder), installs and verifies.
#   macOS:  osascript dialogs; mounts the official .dmg and copies Blender.app.
#   Linux:  zenity/kdialog (TTY fallback); extracts the official tar.xz; /opt uses
#           one polkit/sudo confirmation; best-effort ~/.local/bin symlink.
#
# Options:
#   --check-only      Only print status JSON and exit. No dialogs, no install.
#   --yes             Skip the confirmation dialog (non-interactive install).
#   --path "<dir>"    Install into this directory (skip the path dialog).
#
# Exit codes: 0 = found or installed; 1 = error; 2 = declined by the user;
#             3 = no interactive method available (use --yes --path);
#             4 = --check-only and no supported Blender found.
#
# The script lives inside the skill folder and is never copied into projects.
set -u

# ---------------------------------------------------------------------------
# Output helpers (colors only when stdout is a terminal)
# ---------------------------------------------------------------------------
if [ -t 1 ]; then
  C_G=$'\033[32m'; C_Y=$'\033[33m'; C_R=$'\033[31m'; C_C=$'\033[36m'; C_0=$'\033[0m'
else
  C_G=''; C_Y=''; C_R=''; C_C=''; C_0=''
fi

say()  { printf '%s\n' "$1"; }
step() { printf '\n%s==> %s%s\n' "$C_C" "$1" "$C_0"; }
warn() { printf '%s%s%s\n' "$C_Y" "$1" "$C_0"; }
good() { printf '%s%s%s\n' "$C_G" "$1" "$C_0"; }
bad()  { printf '%s%s%s\n' "$C_R" "$1" "$C_0"; }

die() {
  printf '\n%sERROR: %s%s\n' "$C_R" "$1" "$C_0" >&2
  echo 'Blender installation failed. See the message above.' >&2
  exit 1
}

tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/blender-official.XXXXXXXX")" \
  || die 'Could not create a temporary directory.'
trap 'rm -rf "$tmp_dir"' EXIT

case "$(uname -s)" in
  Darwin) os_name='Darwin' ;;
  Linux)  os_name='Linux' ;;
  *) die 'This installer supports macOS and Linux only. On Windows use Install_Blender_Official.bat.' ;;
esac
arch="$(uname -m)"

# Run Blender (or flatpak Blender) with the given arguments.
blender_cmd() {
  cand="$1"; shift
  case "$cand" in
    flatpak:*) flatpak run "${cand#flatpak:}" "$@" ;;
    *) "$cand" "$@" ;;
  esac
}

can_gui() {
  if [ "$os_name" = 'Darwin' ]; then return 0; fi
  [ -n "${DISPLAY:-}" ] || [ -n "${WAYLAND_DISPLAY:-}" ]
}

# ---------------------------------------------------------------------------
# Option parsing
# ---------------------------------------------------------------------------
check_only=0
assume_yes=0
chosen_path=''
while [ $# -gt 0 ]; do
  case "$1" in
    --check-only) check_only=1; shift ;;
    --yes) assume_yes=1; shift ;;
    --path)
      [ $# -ge 2 ] || die 'Missing value after --path.'
      chosen_path="$2"
      shift 2
      ;;
    *) die "Unknown option: $1" ;;
  esac
done

# ---------------------------------------------------------------------------
# Discover installed Blender installations (same search as the MCP scripts)
# ---------------------------------------------------------------------------
cand_file="$tmp_dir/candidates.txt"
: > "$cand_file"

add_candidate() { # resolve a dir / .app bundle / raw path into a blender binary
  p="${1:-}"
  [ -n "$p" ] || return 0
  p="${p%\"}"; p="${p#\"}"
  case "$p" in
    *.app)
      if [ -f "$p/Contents/MacOS/Blender" ]; then
        printf '%s\n' "$p/Contents/MacOS/Blender" >> "$cand_file"
      fi
      return 0
      ;;
  esac
  if [ -d "$p" ]; then
    if [ -f "$p/Blender" ]; then p="$p/Blender"
    elif [ -f "$p/blender" ]; then p="$p/blender"
    else return 0
    fi
  fi
  if [ -f "$p" ]; then printf '%s\n' "$p" >> "$cand_file"; fi
  return 0
}

find_binaries() { # append executables named blender/Blender inside $1
  find "$1" -maxdepth 6 \( -name blender -o -name Blender \) -type f 2>/dev/null >> "$cand_file" || true
}

if blender_in_path="$(command -v blender 2>/dev/null || true)"; then
  add_candidate "$blender_in_path"
fi

steam_root=''
if [ "$os_name" = 'Darwin' ]; then
  shopt -s nullglob
  for app in /Applications/Blender*.app "$HOME"/Applications/Blender*.app; do
    add_candidate "$app"
  done
  shopt -u nullglob
  steam_root="$HOME/Library/Application Support/Steam"
else
  for p in /usr/local/bin/blender /usr/bin/blender /snap/bin/blender; do
    if [ -f "$p" ]; then add_candidate "$p"; fi
  done
  shopt -s nullglob
  for d in /opt/blender* /opt/Blender* "$HOME/blender" "$HOME"/.local/opt/blender* "$HOME"/.local/share/blender*; do
    add_candidate "$d"
  done
  shopt -u nullglob
  if command -v flatpak >/dev/null 2>&1 && flatpak info org.blender.Blender >/dev/null 2>&1; then
    printf '%s\n' 'flatpak:org.blender.Blender' >> "$cand_file"
  fi
  steam_root="$HOME/.local/share/Steam"
  if [ -d "$HOME/.steam/steam" ]; then steam_root="$HOME/.steam/steam"; fi
fi

add_steam_lib() {
  lib_root="${1:-}"
  if [ -n "$lib_root" ] && [ -d "$lib_root/steamapps/common" ]; then
    shopt -s nullglob
    for d in "$lib_root/steamapps/common/Blender"*; do
      if [ -d "$d" ]; then find_binaries "$d"; fi
    done
    shopt -u nullglob
  fi
  return 0
}

if [ -n "$steam_root" ] && [ -d "$steam_root" ]; then
  add_steam_lib "$steam_root"
  library_vdf="$steam_root/steamapps/libraryfolders.vdf"
  if [ -f "$library_vdf" ]; then
    grep -Eo '"path"[[:space:]]+"[^"]+"' "$library_vdf" 2>/dev/null |
      sed -E 's/"path"[[:space:]]+"([^"]+)"/\1/; s/\\\\/\\/g' |
      while IFS= read -r lib; do
        add_steam_lib "$lib"
      done
  fi
fi

found_file="$tmp_dir/found.txt"
supported_file="$tmp_dir/supported.txt"
: > "$found_file"; : > "$supported_file"

sort -u "$cand_file" > "$cand_file.uniq" 2>/dev/null || cp "$cand_file" "$cand_file.uniq"

while IFS= read -r cand; do
  [ -n "$cand" ] || continue
  ver_text="$(blender_cmd "$cand" --version 2>/dev/null || true)"
  ver="$(printf '%s' "$ver_text" | head -n1 | sed -nE 's/^Blender[[:space:]]+([0-9]+\.[0-9]+(\.[0-9]+)?).*/\1/p')"
  [ -n "$ver" ] || continue
  printf '  Blender %s: %s\n' "$ver" "$cand" >> "$found_file"
  major="$(printf '%s' "$ver" | cut -d. -f1)"
  minor="$(printf '%s' "$ver" | cut -d. -f2)"
  if [ "$major" = '5' ] && { [ "$minor" = '1' ] || [ "$minor" = '2' ]; }; then
    printf '%s|%s\n' "$ver" "$cand" >> "$supported_file"
  fi
done < "$cand_file.uniq"

sort -r -t'|' -k1,1 "$supported_file" -o "$supported_file"

# ---------------------------------------------------------------------------
# Check-only mode: print status JSON, no dialogs, no side effects
# ---------------------------------------------------------------------------
if [ "$check_only" = '1' ]; then
  if [ -s "$supported_file" ]; then
    fver=''; fexe=''
    while IFS='|' read -r fver fexe; do break; done < "$supported_file"
    printf '{"supportedBlenderFound":true,"version":"%s","path":"%s"}\n' "$fver" "$fexe"
    exit 0
  fi
  printf '{"supportedBlenderFound":false,"version":null,"path":null}\n'
  exit 4
fi

good 'Blender official installer (bootstrap for the Blender MCP skill)'
say 'Supported Blender versions: 5.1 and 5.2'

if [ -s "$supported_file" ]; then
  while IFS='|' read -r bver bexe; do
    say "  Found Blender $bver: $bexe"
  done < "$supported_file"
  good 'Blender is already installed; nothing to do.'
  echo 'Blender setup finished successfully.'
  exit 0
fi
warn 'No supported Blender installation was found.'

# ---------------------------------------------------------------------------
# Dialogs (confirm install + choose install location)
# ---------------------------------------------------------------------------
confirm_install() { # 0 = install, 1 = declined, 2 = no interactive method
  local text='检测到您没有安装 Blender 5.1/5.2。是否要自动下载并安装 Blender？(No supported Blender installation was detected. Install automatically?)'
  if [ "$os_name" = 'Darwin' ]; then
    local out
    out="$(osascript -e 'button returned of (display dialog ("检测到您没有安装 Blender 5.1/5.2。" & return & "是否要自动下载并安装 Blender？" & return & "No supported Blender installation was detected. Install automatically?") with title "Blender MCP" buttons {"取消", "安装"} default button "安装" with icon caution)' 2>/dev/null)" || return 2
    case "$out" in
      *安装*) return 0 ;;
      *) return 1 ;;
    esac
  fi
  if can_gui; then
    if command -v zenity >/dev/null 2>&1; then
      if zenity --question --title='Blender MCP' --text="$text" 2>/dev/null; then
        return 0
      fi
      return 1
    elif command -v kdialog >/dev/null 2>&1; then
      if kdialog --yesno "$text" 2>/dev/null; then
        return 0
      fi
      return 1
    fi
  fi
  if [ -t 0 ]; then
    printf '%s [y/N] ' "$text"
    local answer=''
    IFS= read -r answer
    case "$answer" in
      y|Y|yes|YES|是) return 0 ;;
      *) return 1 ;;
    esac
  fi
  return 2
}

choose_path() { # prints the chosen directory, or nothing when cancelled; rc 2 = no method
  local choice custom
  if [ "$os_name" = 'Darwin' ]; then
    choice="$(osascript -e 'button returned of (display dialog ("选择 Blender 安装位置 / Choose install location" & return & "Blender 将安装到该文件夹中。") with title "Blender MCP" buttons {"/Applications（推荐）", "~/Applications（推荐）", "自定义…"} default button 1)' 2>/dev/null)" || return 2
    case "$choice" in
      '/Applications（推荐）') printf '%s' '/Applications' ;;
      '~/Applications（推荐）') printf '%s' "$HOME/Applications" ;;
      自定义*)
        custom="$(osascript -e 'POSIX path of (choose folder with prompt "选择 Blender 安装文件夹")' 2>/dev/null)" || return 0
        printf '%s' "${custom%/}"
        ;;
      *) return 0 ;;
    esac
    return 0
  fi
  if can_gui; then
    if command -v zenity >/dev/null 2>&1; then
      choice="$(zenity --list --title='选择 Blender 安装路径' --text='Blender 将安装到以下位置' --hide-header --column='选项' \
        '/opt/blender（推荐 · 需要管理员）' \
        "$HOME/blender（推荐 · 无需 sudo）" \
        '自定义…' 2>/dev/null)" || return 0
      case "$choice" in
        '/opt/blender（推荐 · 需要管理员）') printf '%s' '/opt/blender' ;;
        "$HOME/blender（推荐 · 无需 sudo）") printf '%s' "$HOME/blender" ;;
        自定义*)
          custom="$(zenity --file-selection --title='选择安装文件夹' --directory 2>/dev/null)" || return 0
          printf '%s' "$custom"
          ;;
      esac
      return 0
    elif command -v kdialog >/dev/null 2>&1; then
      choice="$(kdialog --menu '选择 Blender 安装路径 / Choose install location' \
        a '/opt/blender（推荐 · 需要管理员）' \
        b "$HOME/blender（推荐 · 无需 sudo）" \
        c '自定义…' 2>/dev/null)" || return 0
      case "$choice" in
        a) printf '%s' '/opt/blender' ;;
        b) printf '%s' "$HOME/blender" ;;
        c)
          custom="$(kdialog --getexistingdirectory "$HOME" --title '选择安装文件夹' 2>/dev/null)" || return 0
          printf '%s' "$custom"
          ;;
      esac
      return 0
    fi
  fi
  if [ -t 0 ]; then
    printf '选择 Blender 安装路径:\n  1) /opt/blender (推荐, 需要管理员)\n  2) %s/blender (推荐, 无需 sudo)\n  3) 自定义\n请输入编号: ' "$HOME"
    local number=''
    IFS= read -r number
    case "$number" in
      1) printf '%s' '/opt/blender' ;;
      2) printf '%s' "$HOME/blender" ;;
      3)
        printf '路径: '
        local manual=''
        IFS= read -r manual
        [ -n "$manual" ] && printf '%s' "$manual"
        ;;
    esac
    return 0
  fi
  return 2
}

if [ "$assume_yes" = '0' ]; then
  confirm_install
  confirm_rc=$?
  case "$confirm_rc" in
    0) ;;
    1)
      warn 'Installation was declined by the user.'
      echo 'Blender setup was declined by the user.'
      exit 2
      ;;
    *)
      bad 'No interactive method is available to ask for confirmation.'
      echo 'Rerun with --yes --path "<directory>", or install Blender manually: https://www.blender.org/download/' >&2
      exit 3
      ;;
  esac
fi

if [ -z "$chosen_path" ]; then
  chosen_path="$(choose_path)"
  choose_rc=$?
  if [ "$choose_rc" = '2' ]; then
    bad 'No interactive method is available to choose the install location.'
    echo 'Rerun with --yes --path "<directory>", or install Blender manually: https://www.blender.org/download/' >&2
    exit 3
  fi
  if [ -z "$chosen_path" ]; then
    warn 'Path selection was cancelled by the user.'
    echo 'Blender setup was declined by the user.'
    exit 2
  fi
fi

# ---------------------------------------------------------------------------
# Download the latest official Blender 5.2.x for this platform
# ---------------------------------------------------------------------------
step 'Locating the latest official Blender 5.2.x release'
case "$os_name:$arch" in
  Linux:x86_64)  artifact_pat='blender-5\.2\.[0-9]+-linux-x64\.tar\.xz' ;;
  Linux:aarch64|Linux:arm64) artifact_pat='blender-5\.2\.[0-9]+-linux-arm64\.tar\.xz' ;;
  Darwin:arm64)  artifact_pat='blender-5\.2\.[0-9]+-macos-arm64\.dmg' ;;
  Darwin:x86_64) artifact_pat='blender-5\.2\.[0-9]+-macos-(x64|x86_64|universal2?)\.dmg' ;;
  *) die "Unsupported platform/architecture for the automatic download: $os_name $arch. Install Blender manually: https://www.blender.org/download/" ;;
esac

download_url=''
for base in 'https://download.blender.org/release/Blender5.2/' 'https://mirror.clarku.edu/blender/release/Blender5.2/'; do
  listing="$(curl -fsSL --max-time 60 "$base" 2>/dev/null)" || continue
  best_name=''
  best_n=-1
  for name in $(printf '%s' "$listing" | grep -Eo "$artifact_pat" | sort -u); do
    n="$(printf '%s' "$name" | sed -nE 's/blender-5\.2\.([0-9]+)-.*/\1/p')"
    [ -n "$n" ] || continue
    if [ "$n" -gt "$best_n" ]; then best_n="$n"; best_name="$name"; fi
  done
  if [ -n "$best_name" ]; then
    download_url="$base$best_name"
    break
  fi
done
[ -n "$download_url" ] || die 'Could not locate the official Blender 5.2.x package for this platform on download.blender.org or the fallback mirror. Install Blender manually: https://www.blender.org/download/'
say "  $download_url"

artifact="$tmp_dir/${download_url##*/}"
step 'Downloading Blender (several hundred MB)'
curl -fsSL --max-time 3600 -o "$artifact" "$download_url" \
  || die "Could not download: $download_url"

# ---------------------------------------------------------------------------
# Install
# ---------------------------------------------------------------------------
step "Installing Blender into $chosen_path"
binary=''
if [ "$os_name" = 'Darwin' ]; then
  case "$chosen_path" in
    /Applications) mkdir -p /Applications 2>/dev/null ;;
    *) mkdir -p "$chosen_path" || die "Could not create: $chosen_path" ;;
  esac
  mnt="$tmp_dir/mnt"
  mkdir -p "$mnt"
  hdiutil attach -readonly -nobrowse -mountpoint "$mnt" "$artifact" >/dev/null \
    || die 'Could not mount the downloaded disk image.'
  if ! cp -R "$mnt/Blender.app" "$chosen_path/" 2>/dev/null; then
    hdiutil detach "$mnt" >/dev/null 2>&1
    die "Could not copy Blender.app into $chosen_path (permission denied? try ~/Applications)."
  fi
  hdiutil detach "$mnt" >/dev/null 2>&1
  binary="$chosen_path/Blender.app/Contents/MacOS/Blender"
else
  command -v xz >/dev/null 2>&1 \
    || die 'xz is required to extract the Blender archive. Install xz-utils (Debian/Ubuntu: sudo apt install xz-utils; Fedora: sudo dnf install xz) and run this installer again.'
  case "$chosen_path" in
    /opt/*|/usr/*)
      elevate=''
      if command -v pkexec >/dev/null 2>&1; then
        elevate='pkexec'
      elif sudo -n true >/dev/null 2>&1; then
        elevate='sudo'
      fi
      if [ -z "$elevate" ]; then
        die "Installing into $chosen_path needs administrator rights, but neither pkexec nor passwordless sudo is available. Choose a path under your home directory instead."
      fi
      "$elevate" mkdir -p "$chosen_path" || die "Could not create: $chosen_path"
      "$elevate" tar -xJf "$artifact" -C "$chosen_path" --strip-components=1 \
        || die "Could not extract Blender into $chosen_path."
      ;;
    *)
      mkdir -p "$chosen_path" || die "Could not create: $chosen_path"
      tar -xJf "$artifact" -C "$chosen_path" --strip-components=1 \
        || die "Could not extract Blender into $chosen_path."
      ;;
  esac
  binary="$chosen_path/blender"
  # Best-effort PATH symlink so the MCP scripts find this Blender via PATH.
  if [ "$chosen_path" != "$HOME/.local/bin" ] && mkdir -p "$HOME/.local/bin" 2>/dev/null; then
    if ln -sf "$binary" "$HOME/.local/bin/blender" 2>/dev/null; then
      good "  Symlink created: $HOME/.local/bin/blender"
      warn '  (Make sure ~/.local/bin is on PATH, or keep using the full path.)'
    fi
  fi
fi

# ---------------------------------------------------------------------------
# Verify
# ---------------------------------------------------------------------------
step 'Verifying the installation'
[ -x "$binary" ] || [ -f "$binary" ] || die "Blender was installed but the binary was not found at: $binary"
ver_line="$("$binary" --version 2>/dev/null | head -n1 || true)"
[ -n "$ver_line" ] || die "Blender was installed but the binary could not be run: $binary"
good "  Found $ver_line"
good "  $binary"

printf '\n'
good 'Blender installation finished successfully.'
say 'Continue with the Blender MCP installer (Install_Blender_Official_MCP) to deploy the MCP bridge.'
exit 0
