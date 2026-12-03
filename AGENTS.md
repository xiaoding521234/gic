# gic agent instructions

For shader validation, follow the Shader toolchain section of `CLAUDE.md`.
Use `tools/validate-shaders.py` only; do not invoke the pinned binaries directly, including for previews.
On macOS, use `--check-toolchain` unless the user explicitly confirms Starpoint has approved the operation.
Only then pass `--run-approved`. Stop after a block; do not retry, rebuild, or re-sign to work around it.
Never build, store, or launch shader-tool executables in `/tmp` or `/private/tmp`.
Do not rebuild or re-sign the tools during validation. Use explicit repair only for missing tools, and honor Starpoint approval.
