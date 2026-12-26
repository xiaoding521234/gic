#!/usr/bin/env bash
# Blender Official MCP installer for macOS/Linux.
# Mirrors Install_Blender_Official_MCP.bat (Windows) step by step; keep both in sync.
# Supported Blender versions: 5.1 and 5.2. Compatible with macOS's stock bash 3.2.
#
# The script lives inside the skill folder and is never copied into projects.
# Deployment target resolution: $1 or $BLENDER_MCP_TARGET > CWD > script location.
# Usage:  bash Install_Blender_Official_MCP.sh [Unity project root]
#      or BLENDER_MCP_TARGET=<Unity project root> bash Install_Blender_Official_MCP.sh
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

die() {
  printf '\n%sERROR: %s%s\n' "$C_R" "$1" "$C_0" >&2
  echo 'Installation failed. See the message above.' >&2
  exit 1
}

# ---------------------------------------------------------------------------
# Temporary workspace, removed on any exit path
# ---------------------------------------------------------------------------
tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/blender-official-mcp.XXXXXXXX")" \
  || die 'Could not create a temporary directory.'
trap 'rm -rf "$tmp_dir"' EXIT

# Run Blender (or flatpak Blender) with the given arguments.
# $1 = candidate path or "flatpak:<appid>"; remaining args are passed through.
blender_cmd() {
  cand="$1"; shift
  case "$cand" in
    flatpak:*) flatpak run "${cand#flatpak:}" "$@" ;;
    *) "$cand" "$@" ;;
  esac
}

good 'Blender Official MCP automatic installer (macOS/Linux)'
say 'Supported Blender versions: 5.1 and 5.2'

case "$(uname -s)" in
  Darwin|Linux) os_name="$(uname -s)" ;;
  *) die 'This installer supports macOS and Linux only. On Windows use Install_Blender_Official_MCP.bat.' ;;
esac

# ---------------------------------------------------------------------------
# 1. Blender may stay open: versions whose GUI is currently running are
#    "hot activated" with a Python snippet (no restart needed).
# ---------------------------------------------------------------------------
running_cmds="$(ps -axww -o command= 2>/dev/null || true)"
version_running() { # $1 = candidate exe path or "flatpak:<app id>"
  case "$1" in
    flatpak:*) printf '%s\n' "$running_cmds" | grep -qF "${1#flatpak:}" ;;
    *) printf '%s\n' "$running_cmds" | grep -qF "$1" ;;
  esac
}
hot_versions_file="$tmp_dir/hot_versions.txt"
: > "$hot_versions_file"

# True when the MCP bridge (127.0.0.1:9876) accepts a TCP connection.
bridge_up() { (exec 3<>"/dev/tcp/127.0.0.1/9876") 2>/dev/null; }

if pgrep -x blender >/dev/null 2>&1 || pgrep -x Blender >/dev/null 2>&1; then
  warn 'Blender is currently running; open instances will be activated in place (no restart needed).'
fi

command -v curl >/dev/null 2>&1 || die 'curl is required to download the official packages. Install curl and run this installer again.'
command -v unzip >/dev/null 2>&1 || die 'unzip is required to validate the downloaded package. Install unzip and run this installer again.'

# ---------------------------------------------------------------------------
# 2. Locate the Unity project root (deployment target).
#    Priority: $1 or $BLENDER_MCP_TARGET > CWD > this script's directory.
#    This script lives in the skill folder, so the target is usually explicit
#    or resolved from the Codely shell's working directory.
# ---------------------------------------------------------------------------
script_dir="$(cd "$(dirname "$0")" && pwd)" || die 'Could not resolve the installer directory.'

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
  [ -n "$unity_root" ] || die 'Could not find a Unity project root. Pass the Unity project path as the first argument (or BLENDER_MCP_TARGET env var), or run the script from inside a Unity project.'
fi
say "Unity project: $unity_root"

# ---------------------------------------------------------------------------
# 3. Discover Blender installations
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
  die 'Install Blender 5.1 or 5.2, then run this installer again. If Blender is already installed at a CUSTOM location, expose it on PATH first with this skill'"'"'s scripts/Create_Blender_Wrapper.sh "<path/to/Blender.app>" (never a symlink - symlinks break Blender'"'"'s bundled Python on macOS), then re-run.'
fi

sort -r -t'|' -k1,1 "$supported_file" -o "$supported_file"
while IFS='|' read -r bver bexe; do
  [ -n "$bver" ] || continue
  say "  Found Blender $bver: $bexe"
done < "$supported_file"

# ---------------------------------------------------------------------------
# 4. Download and validate the official extension package
# ---------------------------------------------------------------------------
step 'Reading the current official MCP download link'
page_url='https://www.blender.org/lab/mcp-server/'
page_html="$(curl -fsSL --max-time 60 "$page_url" 2>/dev/null)" \
  || die "Could not download the official page: $page_url"
download_url="$(printf '%s' "$page_html" | grep -Eo "https://projects\.blender\.org/lab/blender_mcp/releases/download/[^\"'<> ]*mcp-[^\"'<> ]*\.zip[^\"'<> ]*" | head -n1)"
download_url="${download_url//&amp;/&}"
[ -n "$download_url" ] || die "The official page did not expose a recognized MCP add-on download. The page may have changed: $page_url"
say "  $download_url"

zip_path="$tmp_dir/mcp.zip"
step 'Downloading and validating the official extension package'
curl -fsSL --max-time 300 -o "$zip_path" "$download_url" \
  || die "Could not download the MCP add-on package: $download_url"

manifest="$(unzip -p "$zip_path" blender_manifest.toml 2>/dev/null || true)"
[ -n "$manifest" ] || die 'Downloaded ZIP has no root blender_manifest.toml.'
printf '%s' "$manifest" | grep -Eq '^id[[:space:]]*=[[:space:]]*"mcp"[[:space:]]*$' \
  || die 'Downloaded package identity does not match the official Blender Lab MCP extension.'
printf '%s' "$manifest" | grep -Eq '^website[[:space:]]*=[[:space:]]*"https://www\.blender\.org/lab/mcp-server/"[[:space:]]*$' \
  || die 'Downloaded package identity does not match the official Blender Lab MCP extension.'
printf '%s' "$manifest" | grep -Eq '^maintainer[[:space:]]*=[[:space:]]*"Blender Lab"[[:space:]]*$' \
  || die 'Downloaded package identity does not match the official Blender Lab MCP extension.'

if command -v sha256sum >/dev/null 2>&1; then
  zip_hash="$(sha256sum "$zip_path" | cut -d' ' -f1)"
elif command -v shasum >/dev/null 2>&1; then
  zip_hash="$(shasum -a 256 "$zip_path" | cut -d' ' -f1)"
else
  zip_hash='(no sha256 tool found; skipped)'
fi
say "  SHA-256: $zip_hash"

# ---------------------------------------------------------------------------
# 5. Install the extension into every supported Blender
# ---------------------------------------------------------------------------
server_root="$unity_root/.blender-mcp"
mkdir -p "$server_root" || die 'Could not create the deployment folder.'

flatpak_staging=''
while IFS='|' read -r bver bexe; do
  [ -n "$bver" ] || continue
  step "Installing into Blender $bver"

  app_id=''
  case "$bexe" in
    flatpak:*) app_id="${bexe#flatpak:}" ;;
  esac

  # A flatpak sandbox can only read files under $HOME; stage inputs there.
  if [ -n "$app_id" ]; then
    flatpak_staging="$HOME/.blender-mcp-installer-staging"
    mkdir -p "$flatpak_staging" || die 'Could not create the flatpak staging folder.'
    cp -f "$zip_path" "$flatpak_staging/mcp.zip" || die 'Could not stage the extension package for the flatpak sandbox.'
  fi

  if ! ext_list="$(blender_cmd "$bexe" --command extension list 2>&1)"; then
    die 'Could not list Blender extensions.'
  fi

  if printf '%s' "$ext_list" | grep -Eq '^[[:space:]]*mcp([[:space:]:]|$)'; then
    warn '  Official MCP extension is already installed; keeping the installed package.'
  else
    install_file="$zip_path"
    [ -n "$app_id" ] && install_file="$flatpak_staging/mcp.zip"
    if ! blender_cmd "$bexe" --command extension install-file -r user_default -e "$install_file"; then
      die 'Blender extension installation failed.'
    fi
  fi

  if version_running "$bexe"; then
    # The running GUI owns its user preferences; writing them from a second
    # instance would race with the GUI's own save on exit. The running
    # instance is activated in place with the snippet written below (hot
    # mode), so no restart is needed.
    printf '%s\n' "$bver" >> "$hot_versions_file"
    warn "  Blender $bver: files installed; the running instance will be activated in place (hot mode)."
  else
    # The official add-on already implements delayed auto-start. It requires
    # Online Access, so persist both settings and save the user preferences.
    configure_py="$tmp_dir/configure-mcp-$bver.py"
    cat > "$configure_py" <<'PYEOF'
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
PYEOF

    configure_target="$configure_py"
    if [ -n "$app_id" ]; then
      configure_target="$flatpak_staging/configure-mcp.py"
      cp -f "$configure_py" "$configure_target" || die 'Could not stage the configuration script for the flatpak sandbox.'
    fi

    if ! blender_cmd "$bexe" --background --online-mode --python-exit-code 10 --python "$configure_target"; then
      die 'MCP auto-start configuration failed.'
    fi

    good "  Blender $bver: installed, enabled, Online Access enabled, Auto Start enabled."
  fi
done < "$supported_file"

# ---------------------------------------------------------------------------
# 5b. Hot activation for the currently running Blender
# ---------------------------------------------------------------------------
if [ -s "$hot_versions_file" ]; then
  step 'Preparing hot activation for the running Blender'
  activate_py="$server_root/activate-blender-mcp.py"
  cat > "$activate_py" <<'PYEOF3'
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
PYEOF3
  clip_done=0
  if command -v pbcopy >/dev/null 2>&1 && pbcopy < "$activate_py" 2>/dev/null; then
    clip_done=1
  elif command -v wl-copy >/dev/null 2>&1 && wl-copy < "$activate_py" 2>/dev/null; then
    clip_done=1
  elif command -v xclip >/dev/null 2>&1 && xclip -selection clipboard < "$activate_py" 2>/dev/null; then
    clip_done=1
  elif command -v xsel >/dev/null 2>&1 && xsel --clipboard --input < "$activate_py" 2>/dev/null; then
    clip_done=1
  fi
  if [ "$clip_done" = '1' ]; then
    good '  The activation snippet has been copied to the clipboard.'
  else
    warn '  (No clipboard tool found; open the snippet file below in the Text Editor instead.)'
  fi
  good "  Snippet file: $activate_py"
  say '  In the running Blender: open the Python Console (Scripting workspace), paste the'
  say '  snippet and press Enter. The bridge starts about one second later.'
fi

if [ -n "$flatpak_staging" ]; then
  rm -rf "$flatpak_staging"
fi

# ---------------------------------------------------------------------------
# 6. Deploy the official MCP Server (git source + pinned uv venv)
# ---------------------------------------------------------------------------
step 'Deploying the official Blender MCP Server for Llama.cpp'
# Keep generated server files project-local but outside Assets, so Unity does
# not import them and the project remains portable.
server_source="$server_root/source"
server_venv="$server_root/.venv"
server_exe="$server_venv/bin/blender-mcp"
repo_url='https://projects.blender.org/lab/blender_mcp.git'

uv_exe="$(command -v uv 2>/dev/null || true)"
if [ -z "$uv_exe" ] && [ -f "$HOME/.local/bin/uv" ]; then uv_exe="$HOME/.local/bin/uv"; fi
if [ -z "$uv_exe" ]; then
  warn '  uv is missing; installing it with the official installer...'
  uv_install_sh="$tmp_dir/install-uv.sh"
  curl -fsSL -o "$uv_install_sh" https://astral.sh/uv/install.sh \
    || die 'Could not download the uv installer. Install uv from https://docs.astral.sh/uv/getting-started/installation/ and run this installer again.'
  sh "$uv_install_sh" \
    || die 'Could not install uv. Install it from https://docs.astral.sh/uv/getting-started/installation/ and run this installer again.'
  uv_exe="$HOME/.local/bin/uv"
  if [ ! -f "$uv_exe" ]; then uv_exe="$(command -v uv 2>/dev/null || true)"; fi
  [ -n "$uv_exe" ] || die 'uv was installed but is not yet available. Open a new terminal once, then run this installer again.'
fi

if ! git_exe="$(command -v git 2>/dev/null)"; then
  die 'Git is required to download the official MCP Server. Install Git (macOS: brew install git; Debian/Ubuntu: sudo apt install git; Fedora: sudo dnf install git) and run this installer again.'
fi

if [ ! -e "$server_source" ]; then
  say '  Cloning the official Blender MCP Server source...'
  git clone --depth 1 "$repo_url" "$server_source" \
    || die 'Could not clone the official MCP Server repository.'
else
  say "  Reusing deployed server source: $server_source"
fi

pyproject="$server_source/mcp/pyproject.toml"
[ -f "$pyproject" ] || die 'The deployed MCP Server source does not contain mcp/pyproject.toml.'
origin="$(git -C "$server_source" remote get-url origin 2>/dev/null || true)"
case "$origin" in
  'https://projects.blender.org/lab/blender_mcp'|'https://projects.blender.org/lab/blender_mcp.git') ;;
  *) die 'The deployed MCP Server source is not linked to the official Blender Lab repository.' ;;
esac
grep -Eq '^name[[:space:]]*=[[:space:]]*"blender-mcp"[[:space:]]*$' "$pyproject" \
  || die 'Deployed source identity does not match the official Blender MCP Server.'

say '  Creating/updating the isolated server environment...'
if [ ! -x "$server_venv/bin/python" ]; then
  "$uv_exe" venv "$server_venv" || die 'uv could not create the server environment.'
fi
# The current official server source uses the MCP Python SDK 1.x FastMCP
# API. Its upstream dependency is only lower-bounded, which currently
# resolves to incompatible MCP SDK 2.x unless we explicitly constrain it.
"$uv_exe" pip install --python "$server_venv/bin/python" --upgrade "$server_source/mcp" 'mcp[cli]>=1.2.0,<2' \
  || die 'uv could not install the official MCP Server.'
[ -f "$server_exe" ] || die 'The MCP Server executable was not created after installation.'
"$server_exe" --help >/dev/null 2>&1 || die 'The installed MCP Server failed its --help verification.'

start_http_path="$server_root/start-blender-mcp-http.sh"
# Host and port are passed as CLI arguments; no environment variables needed.
cat > "$start_http_path" <<EOF
#!/usr/bin/env bash
exec "$server_exe" --transport http --host 127.0.0.1 --port 9191
EOF
chmod 755 "$start_http_path" || die 'Could not mark the Llama.cpp launcher as executable.'

llama_guide_path="$server_root/LLAMA_CPP_SETUP.txt"
cat > "$llama_guide_path" <<'GUIDEEOF'
Official Blender MCP Server deployment complete.

1. Start Blender. The installed MCP add-on starts its local bridge automatically.
2. Start your llama-server, then run start-blender-mcp-http.sh from this folder.
3. In llama.cpp Web UI: Settings > MCP > Add New Server.
4. Enter: http://127.0.0.1:9191/
5. Enable the MCP server for each new chat.

The MCP HTTP server and Blender bridge are intentionally bound to localhost only.
Source: https://projects.blender.org/lab/blender_mcp/wiki/Llama.cpp
GUIDEEOF

good "  MCP Server deployed: $server_exe"
good "  Llama.cpp launcher created: $start_http_path"

# ---------------------------------------------------------------------------
# 7. Point Codely CLI at the pinned server executable
# ---------------------------------------------------------------------------
step 'Configuring Codely CLI, if installed'
codely_folder="$HOME/.codely-cli"
if [ ! -d "$codely_folder" ]; then
  warn '  No ~/.codely-cli folder was found; skipped Codely CLI configuration.'
else
  # The venv's python is guaranteed to exist (uv created the venv above).
  # Do not launch the server for Codely via 'uv run': uv re-resolves the upstream
  # project dependencies on every start, whose MCP SDK constraint is only
  # lower-bounded and therefore installs the incompatible 2.x SDK, crashing the
  # server on import. Point Codely at the pinned executable verified above.
  "$server_venv/bin/python" - "$codely_folder/settings.json" "$server_exe" <<'PYEOF2'
import json, os, shutil, sys, time

settings_path, server_exe = sys.argv[1], sys.argv[2]
settings = {}
if os.path.exists(settings_path):
    try:
        with open(settings_path, "r", encoding="utf-8") as f:
            settings = json.load(f)
    except Exception:
        sys.exit("Codely CLI settings.json is not valid JSON: " + settings_path)
    if not isinstance(settings, dict):
        sys.exit("Codely CLI settings.json root is not a JSON object: " + settings_path)
    backup_path = settings_path + ".backup-" + time.strftime("%Y%m%d-%H%M%S")
    shutil.copy2(settings_path, backup_path)
    print("  Backed up existing settings: " + backup_path)
else:
    print("  settings.json not found; a new one will be created: " + settings_path)

mcp_servers = settings.setdefault("mcpServers", {})
if not isinstance(mcp_servers, dict):
    sys.exit("mcpServers is not a JSON object: " + settings_path)
mcp_servers["blender"] = {"command": server_exe, "args": []}
with open(settings_path, "w", encoding="utf-8") as f:
    json.dump(settings, f, indent=2, ensure_ascii=False)
    f.write("\n")
print("  Updated Codely CLI MCP configuration: " + settings_path)
PYEOF2
  if [ $? -ne 0 ]; then
    die 'Updating the Codely CLI MCP configuration failed.'
  fi
fi

# ---------------------------------------------------------------------------
# Done
# ---------------------------------------------------------------------------
echo
if [ -s "$hot_versions_file" ]; then
  good 'Done. Waiting up to 60 seconds for the MCP bridge (127.0.0.1:9876)...'
  say '  (Paste the snippet in the running Blender to bring it up.)'
  bridge_ok=1
  i=0
  while [ "$i" -lt 20 ]; do
    if bridge_up; then
      bridge_ok=0
      break
    fi
    sleep 3
    i=$((i + 1))
  done
  if [ "$bridge_ok" = '0' ]; then
    good 'Hot activation verified: the MCP bridge is up. No Blender restart needed.'
  else
    warn 'The bridge is not up yet. Paste the snippet in the running Blender (see above),'
    warn 'then verify with the Check_Blender_MCP script from the skill.'
  fi
else
  good 'Done. Start Blender; the MCP bridge server starts about one second after Blender opens.'
fi
say "For Llama.cpp, run: $server_root/start-blender-mcp-http.sh"
echo
echo 'Installation finished successfully.'
exit 0
