# Controls and automation engineering workbench

The first release answers one question from recorded evidence. When a machine misses a requirement, which command, permissive or measured response explains the result?

## First end-to-end workflow

Select a subsystem and a requirement, map tags from an exported log, and run a verification procedure. Show the command, permissives, setpoint and measured response on one time axis. Select a failed check to jump to its evidence. Export the result with requirement revision, source file hash, signal mapping, units, thresholds and algorithm version. Preserve raw samples.

For an illustrative speed loop, require the drive-ready signal before a start command. After a valid start, require measured speed to enter a configured band around the target by a deadline and remain there for a dwell period. Report sequence and tracking checks separately. Missing evidence yields inconclusive. These are example checks, not equipment settings.

## Scope and environment

Use a local Windows desktop UI over a separate, deterministic analysis library. Start with CSV and versioned JSON project files. Use C# and WPF provisionally, verify build tools before adopting a compiler target. No resident service, cloud dependency or required MATLAB license. Bound plot memory with display downsampling, run checks on full-resolution samples.

MATLAB R2026a, AutoCAD 2027, NI-VISA and LabVIEW runtime components were detected. MATLAB folders suggest Simulink, Stateflow, Control System Toolbox, System Composer and Simulink Test. Verify licenses before making integrations depend on them. No specific controller or instrument confirmed. Document model, firmware, transport, available export and time base before selecting an adapter.

## Delivery sequence

| Increment | Claude delivers | Manager verifies before merge |
| --- | --- | --- |
| 1. Project and signal mapping | Subsystem, interfaces, requirement IDs and revisions, I/O direction, physical units and CSV mapping with preview | Round-trip a project, reject duplicate tags and ambiguous units, flag timestamp reversals and gaps with row numbers |
| 2. Sequence verification | Event timeline and command/permissive checks with links to raw rows | Hand-labelled traces for valid, early, simultaneous and missing events. Do not infer order within a single timestamp |
| 3. Control response | Aligned plots, tracking error, overshoot and time in tolerance for a selected step | Compare rising and falling steps with hand calculations. Test zero step, irregular sampling, missing dwell and exact threshold boundaries |
| 4. Traceability and review | Requirement-to-test matrix, evidence report and comparison of two runs | Repeat a run from saved inputs, reproduce verdicts, mark stale results after a requirement or mapping change |
| 5. Bench integration | One read-only adapter chosen from confirmed equipment, plus recorded replay | Compare capture against a known export. Test disconnect, timeout and recovery. No command writes or automatic device scans |

An increment is done when a user can demonstrate it, fixtures pass independently, limitations are recorded and a clean checkout reproduces the result. First usable release covers increments 1 through 4. Defer full diagram editors, PLC code generation and live control.

## Team and resource limits

Manager owns scope, fixtures, acceptance and Git checkpoints. Assign Claude one bounded change at a time. Review the diff and rerun relevant tests before committing. Stop at provider warnings or two failed attempts and record the blocker. Quota remaining is unknown.

On the i7-6700 with 32 GB RAM, benchmark a 100,000-row, eight-channel file first. Provisional goals are under five seconds to first plot, below 500 MiB peak working set and cancellable import. Record timings and memory before increasing scale. Run optional MATLAB comparisons separately.

Use git diff --check, git status --short --branch and git fsck --full before handoff. Verify release builds in a fresh local clone. Local history has no remote backup.
