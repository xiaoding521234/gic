#!/usr/bin/env bash
# Check_Blender_MCP.sh — verify Blender MCP install/deploy/bridge status (macOS/Linux).
# Exit 0 = installed & deployed, exit 1 = not. Always prints one-line JSON:
# { installed, settingsEntry, deployed, deployKnown, bridgeUp, blenderRunning, target }
TARGET="${BLENDER_MCP_TARGET:-}"

# Resolve target: walk up from CWD looking for a Unity project root (Assets + ProjectSettings)
if [ -z "$TARGET" ]; then
  dir="$PWD"
  while true; do
    if [ -d "$dir/Assets" ] && [ -d "$dir/ProjectSettings" ]; then TARGET="$dir"; break; fi
    parent="$(dirname "$dir")"
    [ "$parent" = "$dir" ] && break
    dir="$parent"
  done
fi

# 1. Codely CLI settings entry ("blender" server)
settingsEntry=false
for sp in "$HOME/.codely-cli/settings.json" "$HOME/.codely/Default/.codely-cli/settings.json"; do
  if [ -f "$sp" ] && grep -q '"blender"[[:space:]]*:' "$sp" 2>/dev/null; then
    settingsEntry=true
    break
  fi
done

# 2. Deployment (venv server binary inside the target project)
deployed=false
deployKnown=false
if [ -n "$TARGET" ] && [ -d "$TARGET" ]; then
  deployKnown=true
  [ -f "$TARGET/.blender-mcp/.venv/bin/blender-mcp" ] && deployed=true
fi

# 3. Bridge port 9876 (Blender extension listening)
bridgeUp=false
if command -v nc >/dev/null 2>&1; then
  nc -z -w 1 127.0.0.1 9876 >/dev/null 2>&1 && bridgeUp=true
elif command -v lsof >/dev/null 2>&1; then
  lsof -nP -iTCP:9876 -sTCP:LISTEN >/dev/null 2>&1 && bridgeUp=true
fi

# 4. Blender running
blenderRunning=false
pgrep -x blender >/dev/null 2>&1 && blenderRunning=true
pgrep -x Blender >/dev/null 2>&1 && blenderRunning=true

installed=false
[ "$settingsEntry" = true ] && [ "$deployed" = true ] && installed=true

printf '{"installed":%s,"settingsEntry":%s,"deployed":%s,"deployKnown":%s,"bridgeUp":%s,"blenderRunning":%s,"target":"%s"}\n' \
  "$installed" "$settingsEntry" "$deployed" "$deployKnown" "$bridgeUp" "$blenderRunning" "$TARGET"

[ "$installed" = true ] && exit 0
exit 1
