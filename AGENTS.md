# gic agent instructions

For shader validation, follow the Shader toolchain section of `CLAUDE.md`.
Use `tools/validate-shaders.py` only; do not invoke the pinned binaries directly, including for previews.
On macOS, use `--check-toolchain` unless the user explicitly confirms Starpoint has approved the operation.
Only then pass `--run-approved`. Stop after a block; do not retry, rebuild, or re-sign to work around it.
Never build, store, or launch shader-tool executables in `/tmp` or `/private/tmp`.
Do not rebuild or re-sign the tools during validation. Use explicit repair only for missing tools, and honor Starpoint approval.

## Visual sources and runtime evidence

- Start from this checkout's assets, scenes, and code, and references the user provided for this task. Do not search previous Codex previews, earlier task output, or `Temp/` for game assets or a visual baseline. Use this task's own scratch only for its intended validation or cleanup; inspect a specific older artifact only when the user asks.
- Code inspection, exported meshes, browser previews, concept art, and a checked-in image of unknown origin do not establish how GIC renders. For a runtime claim, use an engine/build capture with provenance (revision or build, platform, scene and relevant state), or say that it has not been verified in game.
- Keep synthetic previews outside `Assets/`. Label them visibly as non-runtime previews in the user's language, even if they reuse GIC sprites or geometry. Do not import them as game assets or use them as screenshot baselines.
