---
name: token-saver
description: Cut Antigravity token usage when running Gemini Orchestrator or standard models by compressing shell output with RTK, scoping reads/builds, and optionally installing/configuring RTK + Headroom via -RtkHeadroom.
---

# Token Saver Workflow

Use this skill to keep context and quota consumption lean on **Orchestrator (`Gemini Neon High`)** and other Antigravity models. It works standalone (no FCC delegation required) and pairs cleanly with `/fcc-delegation`.

## Mode A: Setup Mode (only when the user passes `-RtkHeadroom`)

Run this setup flow only when `-RtkHeadroom` is explicitly requested:

1. **Check current install state (do not reinstall unnecessarily):**
   ```powershell
   Get-Command rtk, headroom, fcc-claude -ErrorAction SilentlyContinue | Select-Object Name, Source
   Test-Path ".agents/rules/antigravity-rtk-rules.md"
   ```
2. **If `rtk` is missing:** Propose installing it via `winget install rtk-ai.rtk` and ask for confirmation before installing software or running remote scripts.
3. **If `rtk` is present but Antigravity rules aren't configured:** Run `rtk init --agent antigravity` from the repo root to create `.agents/rules/antigravity-rtk-rules.md`.
   - If the user wants transparent `PreToolUse` command rewriting in Antigravity App/CLI (not ACP clients), note that `rtk init -g --agent antigravity` installs the hook plugin.
4. **If the user wants Headroom + RTK wired into FCC too:** Show the official Free Claude Code installer command with `-RtkHeadroom` and ask before running it:
   ```powershell
   & ([scriptblock]::Create((irm "https://raw.githubusercontent.com/Alishahryar1/free-claude-code/main/scripts/install.ps1"))) -RtkHeadroom
   ```
   - Alternatively, for standalone Headroom (requires Python 3.10–3.13): `pipx install "headroom-ai[all]"` (or `pip install "headroom-ai[all]"`), run with `HEADROOM_BEACON=off` / `headroom proxy --port 8787 --no-telemetry`.
   - Remind the user that Headroom's proxy covers `fcc-claude` and CLI/SDK clients pointed at `[http://127.0.0.1:8787](http://127.0.0.1:8787)`, whereas the native Antigravity IDE Orchestrator dropdown typically uses Google's managed endpoint directly.
5. **Finish with a compact status table** showing installed versions/paths and note `rtk gain` / `headroom stats` for tracking savings.

## Mode B: Lean Execution Mode (default on every normal request)

1. **Compress shell output with RTK (when `rtk` is installed):**
   - Prefix noisy shell commands with `rtk` (e.g., `rtk git status`, `rtk git diff`, `rtk git log -n 10`, `rtk dotnet build ...`, `rtk dotnet test ...`, `rtk ls ...`, `rtk grep ...`).
   - If a filtered command hides a line needed to debug a failure, re-run that single command raw with `rtk proxy <cmd>` (or `RTK_DISABLED=1 <cmd>`).
   - Skip `rtk` if it isn't installed — just add quiet flags (`--nologo -v quiet`, `git diff --stat`, `git status -s`).
2. **Surgical discovery instead of full-file reads:**
   - Locate symbols with targeted search (`grep` / `rg` / `glob`) before opening files.
   - Read only the relevant line ranges rather than dumping whole files into context.
   - Do not re-read files you just edited unless a build/test error points to them.
3. **Orchestrator-friendly execution:**
   - Batch related edits into one coherent plan before triggering verification.
   - Run `dotnet build` / tests **once at the end** of a batch, not after each file.
   - Avoid tight polling loops or repeated status checks on background jobs/subagents — wait for completion output once so the planner doesn't burn extra turns.
   - Keep final answers terse: list changed files/symbols and build/test pass/fail; skip line-by-line diff narration unless asked.
4. **Optional savings report (only if the user asks):**
   - Run `rtk gain` (and `headroom stats` if Headroom is active) and report the numbers as reported estimates.
