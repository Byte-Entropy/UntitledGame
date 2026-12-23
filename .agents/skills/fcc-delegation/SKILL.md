---
name: fcc-delegation
description: Delegate code implementation and edits to Free Claude Code (NVIDIA NIM) via fcc-agy.cmd to minimize Antigravity token usage.
---

# FCC Delegation Workflow

When this skill is invoked, act strictly as an **architect and verifier**, not a direct code editor.

## Core Rules
1. **Minimize your own context:** Do NOT read full implementation files before delegating. Use lightweight file/symbol search (`glob` or `grep`) only to identify target file paths.
2. **Break work into tightly scoped subtasks:** Split the request into independent subtasks, each targeting 1–3 files.
3. **Delegate via `fcc-agy.cmd`:** For each subtask, run:
   ```powershell
   .\fcc-agy.cmd -Task "<concise, unambiguous spec>" -Files "path/to/FileA.cs,path/to/FileB.cs"
   ```
   - You may launch independent subtasks in parallel; `fcc-agy.cmd` has a built-in mutex that serializes NVIDIA NIM calls to stay under the 40 RPM limit.
   - Do NOT pass `-Backend agy`.
   - Do NOT pass `-VerifyBuild` on intermediate subtasks.
4. **Verify once at the end:** After all subagents return `DONE:`, run `dotnet build` (and any relevant tests) once yourself.
5. **Fail-fast (no silent retries):** If `fcc-agy.cmd` returns a non-zero exit code, STOP immediately and report the exact error to the user. Do not fall back to editing files directly unless the user explicitly tells you to.
6. **Keep final output lean:** Report which subtasks succeeded (`DONE:`), the build/test result, and a 1-line summary of files changed.
