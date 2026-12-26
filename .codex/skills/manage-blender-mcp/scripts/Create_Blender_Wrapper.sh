#!/usr/bin/env bash
# Create_Blender_Wrapper.sh — safely expose a custom-location Blender on PATH.
#
# Usage:
#   bash Create_Blender_Wrapper.sh "<path/to/Blender.app | blender binary>" ["<wrapper path>"]
#
# Default wrapper path: ~/.local/bin/blender
#
# WHY an exec wrapper and NEVER a symlink (real incident, macOS 2026-09-09):
#   Blender resolves its installation prefix (and its bundled Python) from
#   argv[0]. A symlink makes argv[0] point outside the .app bundle, so every
#   python-dependent command dies with:
#       "Internal error initializing Python!
#        Fatal Python error: No module named 'encodings'"
#   A 2-line exec wrapper keeps argv[0] = the real binary path inside the
#   bundle and works for every invocation mode. (Linux reads /proc/self/exe
#   and happens to tolerate symlinks, but the wrapper is uniformly correct.)
#
# WHY the destination symlink is removed before writing (real incident):
#   `>` redirection FOLLOWS symlinks — writing through a symlink path would
#   write into the target file (once nearly overwrote the real Blender
#   binary; only macOS code-signing EPERM saved it). This helper refuses to
#   create symlinks and always removes an existing one at the destination
#   before writing.

set -u

warn() { printf 'WARNING: %s\n' "$*" >&2; }
die()  { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

target="${1:-}"
dest="${2:-$HOME/.local/bin/blender}"

[ -n "$target" ] || die "Usage: Create_Blender_Wrapper.sh \"<path/to/Blender.app | blender binary>\" [wrapper-path] (got no target)"

# Resolve .app bundles to their inner binary
case "$target" in
  *.app) bin="$target/Contents/MacOS/Blender" ;;
  *)     bin="$target" ;;
esac

[ -f "$bin" ] || die "Blender binary not found: $bin"
[ -x "$bin" ] || die "Blender binary is not executable: $bin"

version_line="$( "$bin" --version 2>&1 | head -1 || true )"
case "$version_line" in
  "Blender "*) : ;;
  *) die "Target does not behave like Blender (--version said: $version_line)" ;;
esac

dest_dir="$(dirname "$dest")"
mkdir -p "$dest_dir" || die "Cannot create wrapper directory: $dest_dir"

# Safety: never write through a symlink (redirect follows links)
if [ -L "$dest" ]; then
  rm "$dest" || die "Existing symlink at $dest could not be removed - remove it manually and retry"
  warn "Removed existing symlink at $dest (symlinks break Blender's bundled Python on macOS)."
fi

# Back up an existing regular file instead of clobbering it blindly
if [ -f "$dest" ]; then
  backup="${dest}.bak.$(date +%Y%m%d%H%M%S)"
  mv "$dest" "$backup" || die "Could not back up existing file: $dest"
  warn "Existing file at $dest backed up to $backup"
fi

printf '#!/bin/sh\nexec "%s" "$@"\n' "$bin" > "$dest" || die "Failed to write wrapper: $dest"
chmod +x "$dest" || die "Failed to chmod +x: $dest"

# Verify the wrapper itself runs Blender with a healthy Python
verify_line="$( "$dest" --version 2>&1 | head -1 || true )"
case "$verify_line" in
  "Blender "*) : ;;
  *) die "Wrapper verification failed --version said: $verify_line" ;;
esac

# Inform about PATH if the wrapper directory is not on it
case ":$PATH:" in
  *":$dest_dir:"*) on_path='yes' ;;
  *) on_path='no' ;;
esac

printf 'wrapper_created=1\n'
printf 'wrapper=%s\n' "$dest"
printf 'target_binary=%s\n' "$bin"
printf 'version=%s\n' "$version_line"
if [ "$on_path" = 'no' ]; then
  printf 'note=%s is NOT on the current PATH. Add it (e.g. export PATH="%s:$PATH") or move the wrapper onto an existing PATH directory.\n' "$dest_dir" "$dest_dir"
fi
