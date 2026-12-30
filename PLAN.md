# Windows system monitor delivery plan

Help the desktop owner answer "Why is my PC slow?" Start with a local, read-only view of resource pressure. No administrator rights, background service, telemetry, process termination or automatic cleanup.

## Working agreement

The manager sets one acceptance test at a time, reviews the diff, reruns tests independently and records a checkpoint. Claude owns one bounded implementation task at a time. Use one agent, short reports and targeted tests. Stop on a quota warning or repeated failure and save the failing command and remaining task. No recurring agent jobs. Actual provider quotas are unknown.

Use built-in Windows PowerShell 5.1 and WPF on this Windows 10 desktop. The i7-6700 has eight logical processors and about 32 GiB of RAM. Treat the following performance targets as provisional until measured.

## Milestones and release gates

1. **Collect a single snapshot.** Read CPU load, physical memory use, free space on the system drive and local sample time. Check numeric ranges, timestamp freshness and disk agreement with Windows. Run from a fresh PowerShell process. Reject invalid readings before displaying them.
2. **Show a desktop window.** Display units, drive letter, last update and refresh control. Sample off the UI thread every five seconds with at most one request running. Simulate delayed and failed queries, show unavailable or stale data, recover on success and verify closing stops work. Check normal and 150% display scaling.
3. **Explain slowdowns.** Add an on-demand top five by working set and CPU delta. Test process exit, PID reuse, inaccessible processes and multi-core normalization with fixtures. Compare with Task Manager over the same interval. Keep at most 60 samples in memory.
4. **Validate and package.** Measure process CPU time divided by elapsed time and logical processor count over ten idle minutes after warmup. Target below 1% total CPU on average and below 150 MiB working set. Check for growth over 30 minutes, test sleep/resume and launch twice as a standard user. Ship only after documenting launch, exit and removal, including a launch method compatible with local script policy.

## Reproducible checks

From the project root run the following after the collector lands. RemoteSigned applies only to this test process. Leave machine and user policy unchanged.

    powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\Snapshot.Tests.ps1
    git diff --check
    git status --short --branch
    git fsck --full

Record the results with each milestone. Keep each accepted change in a separate commit. Use git revert for a defective committed change. Local history has no off-device backup until a remote is selected and verified.
