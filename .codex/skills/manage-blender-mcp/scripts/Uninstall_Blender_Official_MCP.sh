#!/usr/bin/env bash
# Blender Official MCP uninstaller for macOS/Linux.
# Mirrors Uninstall_Blender_Official_MCP.bat (Windows) step by step; keep both in sync.
# Supported Blender versions: 5.1 and 5.2. Compatible with macOS's stock bash 3.2.
#
# The script lives inside the skill folder and is never copied into projects.
# Cleanup target resolution: $1 or $BLENDER_MCP_TARGET > CWD > script location.
# A missing target is tolerated (project-local cleanup is skipped).
# Usage:  bash Uninstall_Blender_Official_MCP.sh [Unity project root]
#      or BLENDER_MCP_TARGET=<Unity project root> bash Uninstall_Blender_Official_MCP.sh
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
  echo 'Uninstallation failed. See the message above.' >&2
  exit 1
}

# ---------------------------------------------------------------------------
# Temporary workspace, removed on any exit path; collected failures
# ---------------------------------------------------------------------------
tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/blender-official-mcp.XXXXXXXX")" \
  || die 'Could not create a temporary directory.'
trap 'rm -rf "$tmp_dir"' EXIT

failures_file="$tmp_dir/failures.txt"
: > "$failures_file"
add_failure() { printf '%s\n' "$1" >> "$failures_file"; }

# Run Blender (or flatpak Blender) with the given arguments.
# $1 = candidate path or "flatpak:<appid>"; remaining args are passed through.
blender_cmd() {
  cand="$1"; shift
  case "$cand" in
    flatpak:*) flatpak run "${cand#flatpak:}" "$@" ;;
    *) "$cand" "$@" ;;
  esac
}

resolve_dir() { (cd "$1" 2>/dev/null && pwd -P); }

good 'Blender Official MCP automatic uninstaller (macOS/Linux)'
say 'Supported Blender versions: 5.1 and 5.2'

case "$(uname -s)" in
  Darwin|Linux) os_name="$(uname -s)" ;;
  *) die 'This uninstaller supports macOS and Linux only. On Windows use Uninstall_Blender_Official_MCP.bat.' ;;
esac

# ---------------------------------------------------------------------------
# 1. Blender may stay open: if the MCP bridge is up, the running instance is
#    shut down remotely through the bridge itself before the extension files
#    are removed. Blender is never killed by this uninstaller.
# ---------------------------------------------------------------------------
blender_running=0
if pgrep -x blender >/dev/null 2>&1 || pgrep -x Blender >/dev/null 2>&1; then
  blender_running=1
  warn 'Blender is currently running; the running instance will be deactivated in place (no restart needed).'
fi

# True when the MCP bridge (127.0.0.1:9876) accepts a TCP connection.
bridge_up() { (exec 3<>"/dev/tcp/127.0.0.1/9876") 2>/dev/null; }

# ---------------------------------------------------------------------------
# 2. Locate the Unity project root (cleanup target). Optional for the
#    uninstaller: BLENDER_MCP_TARGET (argument or env var) > CWD > script
#    location. A missing target only skips project-local cleanup.
# ---------------------------------------------------------------------------
script_dir="$(cd "$(dirname "$0")" && pwd)" || die 'Could not resolve the uninstaller directory.'

resolve_unity_root() { # $1 = start path (file or dir); prints root or fails
  local p dir
  p="${1:-}"
  [ -n "$p" ] || return 1
  if [ -d "$p" ]; then
    dir="$(cd "$p" 2>/dev/null && pwd)" || return 1
  else
    dir="$(cd "$(dirname "$p")" 2>/dev/null && pwd)" || return 1
  fi
  while :; do
    if [ -d "$dir/Assets" ] && [ -d "$dir/ProjectSettings" ]; then
      printf '%s' "$dir"
      return 0
    fi
    [ "$dir" = '/' ] && return 1
    dir="$(dirname "$dir")"
  done
}

target_arg=''
if [ -n "${1:-}" ]; then
  target_arg="$1"
elif [ -n "${BLENDER_MCP_TARGET:-}" ]; then
  target_arg="$BLENDER_MCP_TARGET"
fi

unity_root=''
if [ -n "$target_arg" ]; then
  [ -d "$target_arg" ] || die "The given target directory does not exist: $target_arg"
  unity_root="$(resolve_unity_root "$target_arg")" \
    || die "The given target is not a Unity project root (needs Assets and ProjectSettings): $target_arg"
else
  unity_root="$(resolve_unity_root "$PWD")"
  if [ -z "$unity_root" ]; then
    unity_root="$(resolve_unity_root "$script_dir")"
  fi
fi

if [ -n "$unity_root" ]; then
  say "Unity project: $unity_root"
else
  warn 'No Unity project root was found; project-local MCP Server cleanup will be skipped.'
fi

# ---------------------------------------------------------------------------
# 3. Discover Blender installations (same search as the installer)
# ---------------------------------------------------------------------------
step 'Searching for Blender installations'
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

if [ -d "$steam_root" ]; then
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

if [ ! -s "$supported_file" ]; then
  if [ -s "$found_file" ]; then
    warn 'Found Blender, but no supported 5.1/5.2 installation:'
    cat "$found_file"
  else
    warn 'No Blender installation was found.'
  fi
  warn 'Skipping Blender Extension removal, but continuing with MCP Server and client-configuration cleanup.'
fi

sort -r -t'|' -k1,1 "$supported_file" -o "$supported_file"
while IFS='|' read -r bver bexe; do
  [ -n "$bver" ] || continue
  say "  Found Blender $bver: $bexe"
done < "$supported_file"

# ---------------------------------------------------------------------------
# 3b. Stop the MCP bridge inside the running Blender (hot uninstall)
# ---------------------------------------------------------------------------
bridge_still_up=0
if [ "$blender_running" = '1' ] && bridge_up; then
  step 'Stopping the MCP bridge inside the running Blender'
  disable_py="$tmp_dir/disable-mcp.py"
  cat > "$disable_py" <<'PYEOF4'
import bpy
key = "bl_ext.user_default.mcp"
result = {"was_enabled": key in bpy.context.preferences.addons, "disabled": False}
if result["was_enabled"]:
    bpy.ops.preferences.addon_disable(module=key)
    result["disabled"] = True
PYEOF4
  client_py=''
  if [ -n "$unity_root" ] && [ -x "$unity_root/.blender-mcp/.venv/bin/python" ]; then
    client_py="$unity_root/.blender-mcp/.venv/bin/python"
  elif command -v python3 >/dev/null 2>&1; then
    client_py='python3'
  elif command -v python >/dev/null 2>&1; then
    client_py='python'
  fi
  # Disabling the add-on runs its unregister(), which stops the bridge server;
  # the socket therefore closes mid-request and the response is normally lost.
  # The port is verified afterwards instead.
  if [ -n "$client_py" ]; then
    "$client_py" "$script_dir/bridge_client.py" "$disable_py" 30 >/dev/null 2>&1 || true
  fi
  sleep 1
  if bridge_up; then
    bridge_still_up=1
    warn '  The bridge is still listening; the running Blender keeps it until it is closed.'
  else
    good '  MCP bridge stopped - no Blender restart needed.'
  fi
elif [ "$blender_running" = '1' ]; then
  step 'MCP bridge is not running; removing files directly'
  warn '  The running Blender may still list the extension until it is closed; the stale entry is ignored on the next start.'
fi

# ---------------------------------------------------------------------------
# 4. Remove the extension from every supported Blender
# ---------------------------------------------------------------------------
while IFS='|' read -r bver bexe; do
  [ -n "$bver" ] || continue
  step "Checking Blender $bver"

  if ! ext_list="$(blender_cmd "$bexe" --command extension list 2>&1)"; then
    add_failure "Blender $bver: could not list installed extensions."
    bad '  Could not list installed extensions.'
    continue
  fi

  # Blender's extension list prints package IDs at the start of a line.
  if ! printf '%s' "$ext_list" | grep -Eq '^[[:space:]]*mcp([[:space:]:]|$)'; then
    warn '  Official MCP extension is not installed; nothing to remove.'
    continue
  fi

  step "Uninstalling MCP from Blender $bver"
  if ! blender_cmd "$bexe" --command extension remove mcp; then
    add_failure "Blender $bver: extension remove failed."
    bad '  Blender reported an uninstall error.'
    continue
  fi

  if ! after_list="$(blender_cmd "$bexe" --command extension list 2>&1)" ||
     printf '%s' "$after_list" | grep -Eq '^[[:space:]]*mcp([[:space:]:]|$)'; then
    add_failure "Blender $bver: MCP still appears in the extension list after removal."
    bad '  Verification failed: MCP is still listed.'
    continue
  fi

  good "  Blender $bver: official MCP extension removed and verified."
done < "$supported_file"

# ---------------------------------------------------------------------------
# 5. Remove the Codely CLI Blender MCP configuration
# ---------------------------------------------------------------------------
step 'Removing Codely CLI Blender MCP configuration'
codely_folder="$HOME/.codely-cli"
if [ ! -d "$codely_folder" ]; then
  warn '  No ~/.codely-cli folder was found under the current user.'
else
  python3_exe="$(command -v python3 2>/dev/null || true)"
  if [ -z "$python3_exe" ]; then
    add_failure 'python3 is required to update the Codely CLI settings.json. Remove the mcpServers.blender entry from ~/.codely-cli/settings.json manually.'
    bad '  python3 was not found; the Codely CLI settings.json was not updated.'
  else
    if ! "$python3_exe" - "$codely_folder/settings.json" <<'PYEOF2'
import json, os, shutil, sys, time

settings_path = sys.argv[1]
if not os.path.exists(settings_path):
    print("  No settings.json in: " + os.path.dirname(settings_path))
    sys.exit(0)
try:
    with open(settings_path, "r", encoding="utf-8") as f:
        settings = json.load(f)
except Exception:
    sys.exit("Codely CLI settings.json is not valid JSON: " + settings_path)
if not isinstance(settings, dict):
    sys.exit("Codely CLI settings.json root is not a JSON object: " + settings_path)

mcp_servers = settings.get("mcpServers")
if not isinstance(mcp_servers, dict) or "blender" not in mcp_servers:
    print("  No Blender MCP entry in: " + settings_path)
    sys.exit(0)

backup_path = settings_path + ".backup-" + time.strftime("%Y%m%d-%H%M%S")
shutil.copy2(settings_path, backup_path)
del mcp_servers["blender"]
if not mcp_servers:
    del settings["mcpServers"]
with open(settings_path, "w", encoding="utf-8") as f:
    json.dump(settings, f, indent=2, ensure_ascii=False)
    f.write("\n")
print("  Removed Blender MCP entry; backup created: " + backup_path)
PYEOF2
    then
      message='Could not update the Codely CLI settings.json.'
      add_failure "$message"
      bad "  $message"
    fi
  fi
fi

# ---------------------------------------------------------------------------
# 6. Remove the deployed official MCP Server
# ---------------------------------------------------------------------------
step 'Removing the deployed official MCP Server'
if [ -n "$unity_root" ]; then
  server_dir="$unity_root/.blender-mcp"
  if [ -d "$server_dir" ]; then
    # Refuse unexpected paths (symlinks pointing elsewhere), mirroring the BAT guard.
    expected="$(resolve_dir "$unity_root")/.blender-mcp"
    resolved="$(resolve_dir "$server_dir")"
    if [ -n "$resolved" ] && [ "$resolved" != "$expected" ]; then
      add_failure "Refusing to remove an unexpected MCP Server path: $resolved"
      bad "  Unexpected MCP Server path: $resolved"
    elif rm -rf "$server_dir" && [ ! -e "$server_dir" ]; then
      good "  Removed: $server_dir"
    else
      add_failure "Could not remove deployed MCP Server directory: $server_dir"
      bad "  Server directory still exists: $server_dir"
    fi
  else
    warn "  No deployed MCP Server directory found: $server_dir"
  fi
fi

# Leftovers from an interrupted flatpak install (the installer normally cleans this itself).
staging_dir="$HOME/.blender-mcp-installer-staging"
if [ -d "$staging_dir" ]; then
  if rm -rf "$staging_dir" && [ ! -e "$staging_dir" ]; then
    good "  Removed: $staging_dir"
  else
    add_failure "Could not remove installer staging directory: $staging_dir"
    bad "  Staging directory still exists: $staging_dir"
  fi
fi

# ---------------------------------------------------------------------------
# Result
# ---------------------------------------------------------------------------
if [ -s "$failures_file" ]; then
  printf '\n'
  bad 'One or more items could not be processed:'
  while IFS= read -r failure; do
    say "  - $failure"
  done < "$failures_file"
  exit 1
fi

printf '\n'
good 'Done. The official Blender MCP extension, deployed MCP Server, and Codely CLI Blender configuration were removed.'
if [ "$blender_running" = '1' ]; then
  if [ "$bridge_still_up" = '1' ]; then
    warn 'Note: a Blender instance still holds the bridge; it stops when that Blender is closed.'
  else
    warn 'Note: a Blender instance was open during the uninstall - it needs no action; the extension entry it may still show disappears when it is closed.'
  fi
fi
say 'This does not remove MCP configuration from Codex, Claude, VS Code, or other LLM clients.'
say 'Blender Online Access is left unchanged because other extensions may use it.'
echo 'Uninstallation finished successfully.'
exit 0
