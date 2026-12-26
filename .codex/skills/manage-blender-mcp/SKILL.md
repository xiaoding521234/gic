---
name: manage-blender-mcp
description: Install, uninstall, or AUTO-VERIFY the official Blender MCP (Blender Lab mcp add-on plus its local MCP Server) via the scripts bundled in this skill (BAT pair for Windows, SH pair for macOS/Linux; target = the user's Unity project, scripts never copied into projects). Hot install/uninstall: Blender may stay open — closing or restarting Blender is never required. Also BOOTSTRAPS BLENDER ITSELF: when a Blender task arrives but no supported Blender (5.1/5.2) is installed, the agent asks the user IN-SESSION via ask_user (install? + install-location choice on Windows/Linux; macOS is fixed to /Applications with no location question) and then runs the guided installer NON-INTERACTIVELY (--yes --path) to download and install the latest official Blender 5.2.x (Windows/macOS/Linux) before deploying the MCP — native OS dialogs are never popped from Codely. Two triggers: (1) explicit install/uninstall requests — 安装/卸载/移除/重装 blender mcp, install/uninstall/set up blender mcp; (2) MANDATORY pre-work gate on EVERY task that will operate Blender itself (Blender 建模/场景/资产/几何节点/渲染/导出, use Blender to..., 在blender中..., drive Blender via MCP) — FIRST check Blender presence + MCP install status, deploy whatever is missing (Blender missing → guided install via ask_user; MCP missing → auto-install it), launch Blender if it is not running, and confirm the bridge is up (port 9876); execute the actual work ONLY after the gate passes, through the bridge (session blender MCP tools or scripts/bridge_client.py direct protocol). BRIDGE-ONLY WORK (user mandate 2026-09-14) — headless batch mode (blender -b / --background / -P script / --python, CLI rendering, execute_blender_code_for_cli) is FORBIDDEN as an execution path for task work; a closed Blender gets launched, never worked around with headless.
version: 1.0.1
---

# Manage Blender Official MCP (install / uninstall)

**Self-contained skill**: the installer scripts live in this skill's `scripts\` folder. The skill directory is the single source of truth — **never copy the scripts into a project**. Only the *generated deployment* (`.blender-mcp\` venv, launchers, settings entry) goes into the target Unity project.

The scripts do everything — checks, download, install, cleanup. Never reimplement their logic; run the right one for the OS and relay its output. All installers mirror each other step by step (running-Blender hot/cold split, target resolution, Blender discovery, official extension download + manifest validation, auto-start config, uv venv server deployment, Codely CLI settings.json) and print the same markers: `ERROR: ...` on failure, `Installation finished successfully.` / `Uninstallation finished successfully.` on success.

| OS | User request | Script (inside this skill) |
|---|---|---|
| Windows | Install / set up / reinstall / update | `scripts\Install_Blender_Official_MCP.bat` |
| Windows | Uninstall / remove | `scripts\Uninstall_Blender_Official_MCP.bat` |
| macOS/Linux | Install / set up / reinstall / update | `scripts/Install_Blender_Official_MCP.sh` |
| macOS/Linux | Uninstall / remove | `scripts/Uninstall_Blender_Official_MCP.sh` |
| Windows | Blender itself missing → guided install | `scripts\Install_Blender_Official.bat` |
| macOS/Linux | Blender itself missing → guided install | `scripts/Install_Blender_Official.sh` |
| macOS/Linux | Custom-location Blender → expose on PATH safely | `scripts/Create_Blender_Wrapper.sh` |

The concrete skill path is shown as the skill `location` in the activation message; by default the skill lives at `%USERPROFILE%\.codely-cli\skills\manage-blender-mcp\` (Windows) or `~/.codely-cli/skills/manage-blender-mcp/` (macOS/Linux). Resolve `scripts/` relative to it.

## Hot install & uninstall (Blender may stay open)

The scripts **never require closing or restarting Blender**. A running GUI is handled in place:

- **Install (hot mode)** — per Blender version: versions that are closed get the normal background configure (enable + preferences). The version whose GUI is open skips that step (a second instance writing `userpref.blend` would race with the GUI's own save on exit) and instead writes an **activation snippet** to `<target>\.blender-mcp\activate-blender-mcp.py` and copies it to the **clipboard**. The user pastes it into the running Blender's **Python Console** (Scripting workspace) once and presses Enter — the bridge opens about one second later. The installer then polls port 9876 for up to 60 seconds and prints whether hot activation was verified. This one paste is the theoretical minimum: a fresh Blender has no remote-execution channel, so code cannot be injected into a running instance from outside.
- **Why it works** — the official add-on's `register()` schedules the delayed auto-start timer whenever the add-on is *enabled* (not only at Blender startup); `bpy.app.online_access` follows the preference immediately; and `addon_utils.enable()` refreshes the extension list itself, so the GUI can enable packages that another instance installed on disk after it started. The snippet is idempotent (it disables + re-enables if already enabled).
- **Uninstall (hot mode)** — if the bridge is up, the uninstaller sends a disable request **through the bridge itself** (`addon_disable` → `unregister()` stops the server). The socket closes mid-request, so the response is normally lost — expected; the port is verified afterwards instead. The extension files are then removed while the GUI still has them imported (pure-Python add-on, no file locks); a still-listed entry in the running GUI disappears when it is closed. On Windows the uninstaller also stops the `.blender-mcp\` venv processes (a Codely session's MCP server) before deleting the deployment. Blender itself is never force-killed.
- **Caveat** — a Blender launched with `--offline-mode` cannot enable the bridge at runtime; the snippet reports this clearly instead of failing silently.

## Blender itself missing → guided install (in-session ask_user, never native dialogs)

When a Blender task arrives but the machine has no supported Blender (5.1/5.2), do NOT just relay "install Blender manually" — offer the guided bootstrap. **HARD RULE: never run `Install_Blender_Official.*` with no arguments from Codely — the no-arg mode pops native OS dialogs (confirmation + path chooser), which the user explicitly rejected (2026-09-08). Ask the questions in-session with the `ask_user` tool, then run the script non-interactively with `--yes --path`.**

1. **Detect presence**: run `Install_Blender_Official.bat --check-only` (Windows) or `Install_Blender_Official.sh --check-only` (macOS/Linux). It prints one-line JSON `{"supportedBlenderFound":bool,"version":...,"path":...}` and exits 0 (found) or 4 (not found). Read-only, no dialogs, no side effects.
2. **If not found** → ask the user in-session with `ask_user` (one call, up to two questions):
   - Q1 (yesno): 「未检测到 Blender 5.1/5.2。是否自动下载并安装官方 Blender 5.2.x？（约 350MB）」
   - Q2 (choice, **Windows/Linux only — never ask this on macOS**): install location — mirror the old dialog's recommendations as options:
     - **Windows**: ① 系统盘 `%ProgramFiles%\Blender Foundation` ② 最大非系统固定盘 `…:\Program Files\Blender Foundation`（单盘机器回退 `%LOCALAPPDATA%\Programs\Blender Foundation`）③ 其他（'Other' 自定义路径）。安装走 `msiexec INSTALL_ROOT=… /qn` 静默方式（Blender 的 MSI 用 INSTALL_ROOT 作安装目录且**逐字使用**该值；通用惯例的 INSTALLDIR 对该 MSI 无效），仍会有一次系统级 UAC 提权确认（系统安全机制，无法避免）。
     - **Linux**: ① `/opt/blender`（一次 sudo/pkexec 确认）② `~/blender`（免 sudo）③ 其他。
   - **macOS: never ask for the install location — always install to `/Applications`**（用户指定，2026-09-09）: the system Applications folder where the other common apps live; admin users can write it without sudo (plain `cp -R`, no elevation prompts), and the MCP installer's unquoted `/Applications/Blender*.app` discovery glob finds it directly — no PATH wrapper needed. After the user confirms Q1, run `--yes --path "/Applications"`. Only deviate when the user explicitly volunteers a different directory; if `/Applications` is not writable (non-admin user), relay the script's error and fall back to asking the location once (suggest `~/Applications`).
   - **Natural-language answers — translate before invoking, never pass raw NL text as `--path`** (moot on macOS: the path is fixed to `/Applications`, so no translation is ever needed unless the user explicitly requests another location): the user's custom answer is often a description, not an exact path (e.g. 「D盘的Program Files」「装到F盘」「系统盘就行」). Resolve it into a concrete directory first: ①「X盘 / X drive / X:」→ `<X>:\Program Files\Blender Foundation`；②「系统盘 / 默认」→ `%ProgramFiles%\Blender Foundation`；③「最大(非系统)盘 / 剩余空间最大的盘」→ `Get-PSDrive -PSProvider FileSystem` 选最大非系统固定盘后套用 ①；④ 明确绝对路径 → 原样使用（会被逐字当作安装目录）。约定不明（「随便」「哪里都行」）→ 追加一次简短 ask_user 给 2-3 个具体候选，不要猜。The Windows BAT itself additionally normalizes simple drive forms (`D`, `D:`, `D盘`, `D drive`, `D磁盘`, `系统盘`, `D盘的Program Files` → `<drive>:\Program Files\Blender Foundation`) and **fails fast with `Cannot interpret install directory` on anything it cannot resolve** — if the script prints that error, re-ask the user with concrete options; do not retry the same input.
   - If the user answers 否 to Q1 → relay and stop; the Blender work cannot proceed.
3. **Run non-interactively** with the chosen path, in background (the download is several hundred MB):
   - Windows: `'' | cmd /c %USERPROFILE%\.codely-cli\skills\manage-blender-mcp\scripts\Install_Blender_Official.bat --yes --path "<chosen dir>"` (the BAT ends with `pause`; the empty-string pipe handles it, same as the MCP pair).
   - macOS: `bash <skill dir>/scripts/Install_Blender_Official.sh --yes --path "/Applications"`.
   - Linux: `bash <skill dir>/scripts/Install_Blender_Official.sh --yes --path "<chosen dir>"`.
4. **On success** (marker `Blender installation finished successfully.`, exit 0) → **deploy the MCP next — MANDATORY, never skip even if the task looks like a one-shot batch/export job** (the 2026-09-11 tanghulu session skipped this and went headless; that path is now forbidden): run the MCP installer (`Install_Blender_Official_MCP.*`), then launch Blender, pass the pre-work gate (`installed=true, bridgeUp=true`), and only then do the work via the bridge — see the HARD RULE.

Behavior notes:

- **Idempotent**: reruns are safe. If a supported Blender already exists, the script prints the found paths and exits 0 without any dialog.
- **Exit codes**: `0` found or installed · `1` error · `2` declined by the user (only reachable in the unused no-arg dialog mode; with the ask_user flow the decline happens in-session and the script is simply not run) · `3` no interactive method available (should not occur from Codely because `--yes --path` is always passed) · `4` `--check-only` and not found.
- The script only INSTALLS Blender when missing; it never replaces, upgrades or removes an existing Blender installation.

## HARD RULE — bridge-only work; headless batch mode is FORBIDDEN (user mandate 2026-09-14)

All Blender task work (modeling, scene/asset edits, geometry nodes, rendering, exports, asset-library linking — anything that executes bpy against the user's data) runs ONLY through the live MCP bridge against a RUNNING Blender GUI: session `blender` MCP tools, or the Direct bridge protocol below when the tools are not yet loaded. The pre-work gate below must report `installed=true, bridgeUp=true` before any work starts.

- **Never execute the work headlessly.** No `blender -b`, no `--background`, no `-P script.py` / `--python`, no CLI render of the user's files, and do NOT use the `execute_blender_code_for_cli` MCP tool (it silently opens a headless Blender — use `execute_blender_code` against the live bridge instead). This holds even when headless looks simpler or faster, even when a ready-made `op_*.py` script from an earlier session exists, and even when the asset was previously produced that way (the 2026-09-11 tanghulu headless rebuild is exactly the path the user has now forbidden).
- **Blender being closed is a reason to LAUNCH Blender, never a reason to go headless.** Start it per "Starting Blender & verifying the bridge" and work through the bridge. If the user does not want Blender launched, relay that the work cannot proceed under the bridge-only mandate and stop — do not fall back to headless.
- The bundled installers' own internal `blender --background` calls (extension configuration) are the scripts' business — the agent never hand-writes headless invocations for task work.
- If the bridge cannot be brought up (install declined/failed, snippet not pasted, Online Access off), fix that first via the table below; the work does not proceed via any other channel.

## Mandatory pre-work gate (before ANY Blender work — user mandate 2026-09-14)

Whenever a prompt will operate Blender itself (any Blender modeling / scene / asset / geometry-nodes / rendering / export work), run this gate BEFORE starting the actual work, and start the work only once the check reports `installed=true, bridgeUp=true`:

1. **Check MCP install + bridge status** — run the bundled status check (fast, read-only, prints one-line JSON; exit 0 = installed & deployed):

```powershell
# Windows
powershell -NoProfile -ExecutionPolicy Bypass -File "$HOME\.codely-cli\skills\manage-blender-mcp\scripts\Check_Blender_MCP.ps1"
```
```bash
# macOS/Linux
bash <skill dir>/scripts/Check_Blender_MCP.sh
```

   Even when the session already has the `blender` MCP tools loaded, do not assume the bridge is alive — Blender may have been closed since the last success. Prove it with one cheap read-only tool call (e.g. `get_blendfile_summary_path_info`); success satisfies the bridge half of the gate (the tools being loaded already proves the install half). A failed call is NOT a pass — fall back to the Check script and the table below.

2. **Blender itself must exist**: run `Install_Blender_Official.bat --check-only` (Windows) / `Install_Blender_Official.sh --check-only` (macOS/Linux). If the JSON reports `supportedBlenderFound=false`, follow the "Blender itself missing → guided install (in-session ask_user)" section ABOVE (ask_user questions, then `--yes --path` — never the no-arg dialog mode) before deploying the MCP; after it succeeds, continue here.

3. Act on the JSON verdict:

| Verdict | Meaning | Action |
|---|---|---|
| `installed=true`, `bridgeUp=true` | Fully operational — **gate PASSED** | Do the work via session MCP tools, or the **Direct bridge protocol** below. Never headless. |
| `installed=true`, `bridgeUp=false`, `blenderRunning=false` | Deployed but Blender is not open (bridge auto-starts ~1s after Blender opens) | **Launch Blender** per the "Starting Blender & verifying the bridge" section — never substitute headless batch mode — wait ~2s, re-run the check, then proceed. |
| `installed=true`, `bridgeUp=false`, `blenderRunning=true` | Blender is open but the bridge is down (Blender started before the install, extension disabled, or Online Access off) | Re-run the **installer** — hot mode re-activates the running instance (clipboard snippet + 60s wait) — then re-check. The saved snippet `<target>\.blender-mcp\activate-blender-mcp.py` also works on its own. |
| `installed=false` | Not installed (or partially: settings entry without deployment) | **Auto-install**: a Blender-work prompt is standing consent for install — follow the "How to run" section now (background, `run_in_background: true`). No need to ask about closing Blender: the scripts handle an open Blender automatically (hot mode). After a hot install, relay the paste instruction to the user and wait for the installer's final verdict, then re-run the check. |
| `installed=false`, `deployKnown=false` | No Unity project target resolvable | Set `BLENDER_MCP_TARGET` (or pass arg 1) to the workspace root and re-run the check. |

4. After a successful auto-install, CONTINUE the Blender work in the same session via the **Direct bridge protocol** (the `blender` MCP tools only appear after a Codely session restart). Also tell the user: restart the Codely CLI session to get the `blender` MCP tools. In hot mode Blender needs NO restart — only the snippet paste (if not already done). Loop back to step 1 and re-verify `installed=true, bridgeUp=true` before the first work call.

If the user declines the guided install in `ask_user`, or the non-interactive run fails (exit 1), relay the reason — the Blender work cannot proceed without a supported Blender (5.1/5.2).

## Failed-response guard — never blindly retry non-idempotent operations

A Blender tool call (MCP tool or direct-bridge request) can fail with `[Error: Could not parse tool response]` or a timeout while the operation ALREADY EXECUTED in Blender — only the response was lost (observed 2026-09-09: a retried modeling call duplicated every object with `.001` name suffixes). Rules:

- On such a failure, do NOT immediately re-send a write operation (modeling, scene edits, exports, saves). First send a READ-ONLY query (`get_objects_summary`, or a state readback via a small `execute_blender_code`) and compare against the state before the failed call.
- Re-send the write only after confirming it did NOT take effect.
- Prefer idempotent scripts (check-before-create, unique names, verify counts in the returned `result`) so an accidental double execution is harmless.

## Direct bridge protocol (same-session fallback after install)

The Blender extension listens on TCP `127.0.0.1:9876`; the deployed MCP server wraps the same socket. When session MCP tools are unavailable, talk to the bridge directly with the bundled client — write the Python operation to a temp file, then run it with the DEPLOYED venv python:

```powershell
# Windows
& "<target>\.blender-mcp\.venv\Scripts\python.exe" "$HOME\.codely-cli\skills\manage-blender-mcp\scripts\bridge_client.py" "C:\path\to\op.py" 600
```
```bash
# macOS/Linux
"<target>/.blender-mcp/.venv/bin/python" <skill dir>/scripts/bridge_client.py /path/to/op.py 600
```

Protocol rules (the client implements them; know them when debugging):

- Request: JSON `{"type": "execute", "code": "<python code>", "strict_json": true}` followed by a `\0` byte. Response: JSON + `\0`, shape `{"status": "ok", "result": {...}}` or `{"status": "error", "message": "<traceback>"}`.
- A lost response (client timeout, response parse failure) does NOT mean the code did not run — it may have fully executed. Apply the failed-response guard above before retrying any non-idempotent operation.
- The executed code must assign `result` to a JSON-serializable dict (return values via `result = {"key": ...}`); stdout/stderr are captured into the response.
- Code runs on Blender's MAIN thread — the UI freezes for the duration; long operations (library loads, heavy geometry) need a larger timeout argument.
- The Blender Python env is the real bpy API; verify results by reading state back into `result` (e.g. counts, names), not by trusting side effects.

What they do (context for answering follow-up questions):
- **Install**: installs the official Blender Lab MCP extension into every supported Blender (5.1/5.2) with Online Access + Auto Start enabled; deploys the MCP Server to `<target>\.blender-mcp\` (git source + pinned .venv); adds the `blender` MCP server entry to `~\.codely-cli\settings.json` (timestamped backup first); creates a Llama.cpp HTTP launcher (`Start-Blender-MCP-HTTP.cmd` on Windows, `start-blender-mcp-http.sh` on macOS/Linux). When a supported Blender is currently open, it additionally prepares the hot-activation snippet (file + clipboard) and waits for the bridge.
- **Uninstall**: if the bridge is up, first shuts it down remotely through the bridge itself; removes the MCP extension from all supported Blender installs (with post-removal list verification), removes the `blender` entry from Codely settings.json (backup first), and deletes the deployed MCP Server directory (on Windows after stopping the `.blender-mcp\` venv processes holding it). Windows also cleans legacy `%LOCALAPPDATA%\BlenderOfficialMCP`; macOS/Linux also cleans `$HOME/.blender-mcp-installer-staging` (flatpak-staging leftovers). If no supported Blender is found, extension removal is skipped with a warning but MCP Server and client-configuration cleanup continues, and the uninstaller can exit 0. Other LLM clients (Codex, Claude, VS Code) and Blender Online Access are left untouched.

## Deployment target resolution

The scripts are NOT required to live inside a Unity project. They resolve the target in this order:

1. **Command-line argument 1** — the Unity project root.
2. **`BLENDER_MCP_TARGET` env var** — same meaning; the cleanest option from the Codely shell (avoids all cmd quoting problems).
3. **CWD walk-up** — walk up from the current working directory looking for `Assets` + `ProjectSettings`. The Codely shell tool's default working directory IS the workspace root, so this usually resolves with no argument at all.
4. **Script-location walk-up** — legacy fallback (only works if someone copied a script into a project root).

Rules: an explicitly passed target (arg or env var) that does not exist or is not a Unity project root is a hard error. The **installers** require a resolved target and fail otherwise; the **uninstallers** tolerate a missing target (skip project-local cleanup with a warning) but still validate an explicitly passed one. The MCP Server always deploys to `<target>\.blender-mcp`.

## macOS/Linux: exposing a custom-location Blender on PATH (never a symlink)

Discovery covers `/Applications/Blender*.app`, `~/Applications/Blender*.app`, `PATH`, and Steam. If Blender is installed at a location none of these cover (the guided installer supports custom `--path` locations, e.g. an external volume), expose it on PATH with the bundled helper — do NOT improvise:

```bash
bash <skill dir>/scripts/Create_Blender_Wrapper.sh "<path/to/Blender.app>"
# or point it at the binary directly; optional 2nd arg = wrapper path (default ~/.local/bin/blender)
```

The helper validates the target runs Blender, **refuses to create symlinks**, removes any existing symlink at the destination FIRST, backs up an existing regular file, writes a 2-line `exec` wrapper, and verifies the wrapper launches Blender.

**HARD RULES (both learned from real incidents on 2026-09-09):**

- **NEVER create a `blender` symlink** to the binary inside `Blender.app` (or any Blender binary). Blender resolves its install prefix — and therefore its bundled Python — from `argv[0]`; a symlink path lies outside the bundle, so every Python-dependent invocation (`--background`, `--command extension list`, MCP code execution) dies with `Fatal Python error: No module named 'encodings'`. An exec wrapper keeps `argv[0]` = the real path inside the bundle. (Linux reads `/proc/self/exe` and happens to tolerate symlinks, but the wrapper is uniformly correct.)
- **NEVER `>` redirect onto a path that is (or may be) a symlink** — redirection follows the link and writes into the TARGET file. (A real incident attempted to write a wrapper over a symlink at `~/.local/bin/blender`; the redirect followed the link into `Blender.app/Contents/MacOS/Blender` and only macOS code-signing `EPERM` saved the binary from corruption.) `rm` the symlink before writing to its path; the helper does this for the wrapper destination.

Note: discovery of `/Applications/Blender*.app` and `~/Applications/Blender*.app` was fixed on 2026-09-09 (the glob used to sit inside double quotes and never expanded, so `~/Applications` installs were invisible to the installers — this is what forced the PATH improvisation in the first place). Both locations are now natively discovered; the wrapper is only needed for genuinely custom locations.

## How to run (critical details)

### Windows (BAT pair)

1. **No preparation needed** — the scripts detect a running Blender and switch to hot mode automatically; Blender is never closed or killed. (You may check `tasklist /FI "IMAGENAME eq blender.exe"` purely to predict hot vs cold mode output.)
2. Both BATs end with an interactive `pause`. The Codely shell tool executes commands through PowerShell, where `<` is a reserved operator — the old `cmd /c "X.bat <NUL"` form fails with `The '<' operator is reserved for future use` before the BAT even starts. Instead, pipe an empty string into `cmd /c`: `pause` gets EOF on stdin and returns immediately, and the BAT runs to completion.
3. **Invocation** — set the target via the env var, then run the BAT by its skill-relative path (`cmd /c` expands `%USERPROFILE%` itself; quote the path if the user home contains spaces):

```powershell
$env:BLENDER_MCP_TARGET = '<workspace root>'
'' | cmd /c %USERPROFILE%\.codely-cli\skills\manage-blender-mcp\scripts\Install_Blender_Official_MCP.bat
'' | cmd /c %USERPROFILE%\.codely-cli\skills\manage-blender-mcp\scripts\Uninstall_Blender_Official_MCP.bat
```

   The env var is the preferred form because it survives any quoting quirks of the PowerShell→cmd boundary. (The CWD fallback makes even the env var optional when the Codely shell runs from the workspace root — still set it for explicitness.)

### macOS/Linux (SH pair)

1. **No preparation needed** — same hot-mode behavior as the Windows scripts (the `pgrep` gate of older versions is gone).
2. Run it with `bash` (macOS's stock bash 3.2 is supported; no `pause`, no stdin tricks needed), passing the target as the first argument or via the env var:

```bash
BLENDER_MCP_TARGET='<workspace root>' bash <skill dir>/scripts/Install_Blender_Official_MCP.sh
bash <skill dir>/scripts/Uninstall_Blender_Official_MCP.sh '<workspace root>'
```

3. Platform differences handled by the script — do not "fix" them: venv layout is `.blender-mcp/.venv/bin/blender-mcp` (not `Scripts\`), the launcher is `start-blender-mcp-http.sh`, Codely settings live at `~/.codely-cli/settings.json`, uv is auto-installed via the official astral.sh installer (not winget), and a flatpak `org.blender.Blender` install is supported (inputs are staged under `$HOME` for the sandbox). Git is NOT auto-installed — the installer aborts with per-distro install hints if missing; the uninstaller needs `python3` to edit settings.json (warns + records a failure if missing). Clipboard tools (`pbcopy`/`wl-copy`/`xclip`/`xsel`) are optional — without one, the user opens the saved snippet file instead.

### Common

- Run in background (`run_in_background: true`) — a full pass can take minutes (downloads, repeated `blender --background` runs, possible package-manager installs). In hot mode the **installer** may additionally wait up to ~60 seconds for the pasted snippet before printing its final marker.
- When it finishes, read the output. Final markers:
  - `Installation finished successfully.` (installer) / `Uninstallation finished successfully.` (Windows uninstaller) → exit code 0.
  - `Installation failed. See the message above.` / `Uninstallation failed. See the message above.` → exit code 1; the reason is the `ERROR: ...` line printed above it.

## Relay rules (known check outcomes)

Quote or translate the script output faithfully, in the user's language, together with the actionable fix:

| Script output | What to tell the user |
|---|---|
| `Blender is currently running; open instances will be activated in place (no restart needed).` | Informational — hot mode engaged. After the installer finishes, paste the clipboard snippet into the running Blender's Python Console. |
| `Hot activation verified: the MCP bridge is up. No Blender restart needed.` | Success — Blender needs no restart; restart the Codely CLI session to load the `blender` MCP tools. |
| `The bridge is not up yet. Paste the snippet in the running Blender (see above), then verify...` | The user has not pasted yet (or pasted into the wrong window/editor). Paste the snippet (file path printed by the installer) into the running Blender's **Python Console**, then re-run the Check script. |
| `The bridge is still listening; the running Blender keeps it until it is closed.` (uninstaller) | Files are removed; the still-open Blender serves the old in-memory copy until it is closed — close it normally when convenient. |
| `Blender installation finished successfully.` (exit 0) | Success — continue with the MCP installer, then the Blender task. |
| `Blender setup was declined by the user.` (exit 2) | Only reachable in the unused no-arg dialog mode. From Codely a decline happens in `ask_user` (the script is then never run) — relay and stop; the Blender task cannot proceed. |
| `No interactive desktop is available. Rerun with --yes --path "<directory>"...` (exit 3) | The script was invoked without `--yes --path` — should not happen from Codely; after the in-session ask_user questions, re-run with `--yes --path "<dir>"`. |
| `No supported Blender installation was found (--check-only).` (exit 4) | Expected from `--check-only` — proceed to the guided install: ask_user questions, then `--yes --path` (never the no-arg dialog mode). |
| `ERROR: Cannot interpret install directory '<input>'...` (exit 1) | The `--path` value could not be resolved (neither an exact directory nor a simple drive form). Do NOT retry the same input — re-ask the user with 2-3 concrete directory options (see the natural-language rules above), then re-run with the resolved path. |
| `ERROR: The given target directory does not exist: ...` / `ERROR: The given target is not a Unity project root (needs Assets and ProjectSettings): ...` | The passed target is wrong — re-check the workspace root path and rerun. |
| `ERROR: Could not find a Unity project root. Pass the Unity project path as the first argument (or BLENDER_MCP_TARGET env var), or run the script from inside a Unity project.` | No explicit target and the CWD is not inside a Unity project. Set `BLENDER_MCP_TARGET` to the workspace root and rerun. |
| `No Blender installation was found.` … `Install Blender 5.1 or 5.2, then run this installer again. If Blender is already installed at a CUSTOM location…` | No supported Blender (5.1/5.2) discovered. If the user says Blender IS installed, it is at a custom location — run `bash <skill dir>/scripts/Create_Blender_Wrapper.sh "<path/to/Blender.app>"` and re-run the installer (discovery checks PATH first). Otherwise proceed with the guided install. Note: the **uninstaller** instead prints a warning, skips extension removal, still cleans the MCP Server and Codely config, and can exit 0. |
| `ERROR: Access to the path '...' is denied.` (while removing `.blender-mcp`) | Now rare — the uninstaller stops the locking `.blender-mcp\` processes itself. If it still appears, find them with `Get-Process \| Where-Object { $_.Path -like "*\.blender-mcp\*" }`, kill them (expected during an uninstall — that session's Blender tools stop working), then re-run the uninstaller: it is idempotent and finishes the deletion. |
| any other `ERROR: ...` | Relay verbatim (download failure, winget/git/uv problems, Blender extension command failed, …). |

## After a successful install, tell the user

- **Hot mode (Blender was open)**: Blender needs NO restart. Paste the snippet (already on the clipboard) into the running Blender's Python Console (Scripting workspace) and press Enter; the bridge starts about one second later. If the clipboard is lost, the snippet file is at `<workspace root>\.blender-mcp\activate-blender-mcp.py` (paste its contents, or open + run it in the Text Editor).
- **Cold mode (Blender was closed)**: just start Blender; the MCP bridge auto-starts about one second after Blender opens. Other installed supported versions that were closed during the install are configured automatically; the open one uses the snippet.
- Restart the Codely CLI session so the new `blender` MCP server entry is loaded; the running session cannot pick it up (until then, use the Direct bridge protocol).
- Optional verification: `Test-Path "<workspace root>\.blender-mcp\.venv\Scripts\blender-mcp.exe"` returns True (Windows; on macOS/Linux the path is `.blender-mcp/.venv/bin/blender-mcp`), a `blender` entry exists in `~\.codely-cli\settings.json`, and the Check script reports `bridgeUp=true` after activation.

## Starting Blender & verifying the bridge (part of the mandatory pre-work gate, or whenever the user wants it connected now)

Launching Blender is a normal, expected step of the pre-work gate — the bridge-only mandate means work never happens without a running Blender. Do not ask permission to launch; just do it (if the user objects to the window, relay that the work cannot proceed and stop — never fall back to headless).

1. Get the exe path from the install log line `Found Blender 5.x.y: <path>` — do NOT guess default install paths (Blender may be installed on any drive, or be a flatpak id like `flatpak:org.blender.Blender`).
2. Launch it:
   - Windows: `Start-Process -FilePath "<path from log>"`.
   - macOS: `open -a "<path from log>.app"` (or `open -a Blender`).
   - Linux: `nohup "<path from log>" >/dev/null 2>&1 &` (for flatpak: `nohup flatpak run org.blender.Blender >/dev/null 2>&1 &`).
3. After a few seconds, confirm the bridge port is listening:
   - Windows: `Get-NetTCPConnection -State Listen | Where-Object LocalPort -eq 9876` — a hit whose `OwningProcess` matches blender.exe means the MCP bridge is up.
   - macOS/Linux: `lsof -nP -iTCP:9876 -sTCP:LISTEN` (or `nc -z 127.0.0.1 9876`) — a hit for a blender process means the MCP bridge is up.
4. The user still must restart the Codely CLI session to load the `blender` MCP server entry — the running session cannot pick it up.

## Rules

- **Bridge-only work (user mandate 2026-09-14):** every Blender task first passes the pre-work gate (Blender installed + MCP deployed + Blender running + bridge up on 9876) and is then executed through the bridge (session `blender` MCP tools or the Direct bridge protocol). Headless batch execution (`blender -b` / `--background` / `-P` / `--python`, CLI rendering, `execute_blender_code_for_cli`) is forbidden as a task-work path; a closed Blender gets launched, never worked around. See the HARD RULE section.
- Run the **uninstaller** only on an explicit uninstall request — it performs real removal, never run it just to test.
- The **installer** may run in two cases: an explicit install request, OR the pre-work gate above (Blender-work prompt + check says not installed). Rerunning is safe (idempotent).
- The scripts **never close or force-kill Blender itself** — only the deployed `.blender-mcp\` venv processes are stopped during a Windows uninstall (expected; that session's Blender tools stop working).
- **Never copy the scripts out of the skill folder.** The skill's `scripts\` directory is the single source of truth; projects receive only the generated `.blender-mcp` deployment. The check/bridge scripts also always run FROM the skill folder.
- Never edit the installer scripts or replicate their steps with ad-hoc commands — they embed the safety checks (hot/cold split, 5.1/5.2 version gate, downloaded-ZIP identity validation, settings.json backups). Keep the BAT and SH installers in sync when changing either.
- The `Install_Blender_Official` pair only INSTALLS a missing Blender (latest official 5.2.x); it never upgrades, replaces or removes an existing Blender installation. Keep its BAT and SH in sync when changing either.
- **From Codely, NEVER run `Install_Blender_Official.*` with no arguments** — the no-arg mode pops native confirmation/path dialogs the user rejected (2026-09-08). The Codely flow is always: `--check-only` → `ask_user`（装不装？Windows/Linux 另问装哪里；macOS 固定 `/Applications`，不问路径 — 用户指定 2026-09-09）→ `--yes --path "<dir>"`.
- Only Blender 5.1 and 5.2 are supported; other installed Blender versions are ignored by all scripts.
- On macOS/Linux, NEVER expose Blender on PATH via a **symlink** — use `scripts/Create_Blender_Wrapper.sh` (exec wrapper). A symlink makes Blender resolve its bundled Python from the link path and die with `No module named 'encodings'`; and `>` redirection through a symlink writes into the TARGET file (once nearly overwrote the real Blender binary). See the "macOS/Linux: exposing a custom-location Blender on PATH" section.
- On Windows also never replace the `'' | cmd /c X.bat` invocation with `<NUL` redirection — see the How-to-run section.
