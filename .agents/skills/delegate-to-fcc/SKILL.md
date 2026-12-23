---
name: delegate-to-fcc
description: Offload self-contained feature implementation, boilerplate scripts, UI components, and isolated file edits to Free Claude Code (FCC) or lightweight Antigravity CLI (fcc-agy) workers to conserve context window and Pro model quota.
---

# Delegate to FCC / AGY Worker (`fcc-agy`)

Use `fcc-agy` to dispatch bounded implementation work to a headless terminal worker (Free Claude Code `fcc`/`claude` when installed, or lightweight `agy -p --effort low` fallback) so the main session stays small, fast, and quota-efficient.

## When to Delegate
- Self-contained C# scripts, shaders, UI panels, mesh builders, or regression tests.
- Isolated refactors or multi-file boilerplate where exact file paths and public signatures are already known.
- Routine bug fixes scoped to 1–3 files.

## When NOT to Delegate
- Tiny 1–5 line edits you already have open in context (just use `edit_file`).
- Open-ended debugging or architectural design decisions that require iterative inspection.

## Token-Optimized Workflow (Strict)
1. **Minimize Parent Context:** Do NOT read large implementation files into this session. Check `.AI/PROJECT_MAP.md` or targeted line ranges only to confirm exact paths and signatures.
2. **Write a Compact Spec:** Specify:
   - Exact target file paths (`-Files`)
   - Public class/method signatures and expected behavior
   - Constraints (e.g., no comments in `.cs`/`.gdshader`, no unrelated refactors)
3. **Dispatch via Terminal (`fcc-agy`):**
   - Short spec:
     ```powershell
     .\fcc-agy.cmd -Task "<concise spec>" -Files "craftory/src/UI/Foo.cs" -VerifyBuild
     ```
   - Multi-line spec (avoids shell quoting issues — write spec to a scratch file first):
     ```powershell
     .\fcc-agy.cmd -SpecFile "<path-to-spec.txt>" -Files "craftory/src/UI/Foo.cs","craftory/scenes/Main.tscn" -VerifyBuild
     ```
   - Force a specific backend or effort level:
     ```powershell
     .\fcc-agy.cmd -Backend fcc -Task "<spec>"
     .\fcc-agy.cmd -Backend agy -Effort low -Task "<spec>"
     ```
4. **Cheap Verification Only:**
   - Rely on the worker's 5-bullet summary, `git diff --stat`, and `-VerifyBuild` (`dotnet build`).
   - Run `.\run_suite.ps1 -Mode test -Level err -NoLogFile` if simulation files changed.
   - Do NOT re-read full modified files unless the build/test fails.
