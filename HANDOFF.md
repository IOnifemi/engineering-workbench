# Engineering Workbench continuation

Native offline Windows Forms on .NET Framework, C# 5. Keep agent usage low. One bounded increment at a time. No external packages or hardware needed. Use git status and git log for the current checkpoint. Run test.cmd from the repository root. package.cmd rebuilds, tests and writes bin/EngineeringWorkbench.zip. Close Workbench before rebuilding.

Report setup and reusable profiles live in Reports.cs, project integration in Review.cs, HTML generation in Appendix.cs, regression checks in tests/ReviewChecks.cs. The test suite emits two synthetic sample reports. See README.md for operation. Human review stays pending. HTML printing to PDF is manual. No physical printer or customer template has been validated.

Next useful verification is print pagination with long issue histories and a real authorized customer template. Keep customer validation separate from software tests. See docs/PRODUCT.md and docs/PHASE-A.md. No remote backup configured.
Deployment pilot added. Setup.cs implements per-user setup. PackageRelease.ps1 builds portable and setup ZIPs plus SHA-256 sidecars. See INSTALL.md. Live shortcut, signing and rollback qualification remain outstanding.
Reliability milestone: RecoveryStore.cs and Reliability.cs handle local project checkpoints, replacement backups and limited diagnostics. tests/RecoveryChecks.cs includes a child-process exit simulation. See README.md for limits. Do not use real customer projects in fault tests.
0.3.0-preview: EWP-2 project checksum, reduced-disclosure reports and release manifests. See RELEASE.md for strict signed packaging. No publisher certificate supplied.
0.4.0-preview adds Projects (Ctrl+6), asset-scoped traceability, document references and EWP-3. Run test.cmd for migration, navigation and attribution checks.
0.5.0-preview adds Tests, project dashboard filters and EWP-4. Rebuild app identity from assets/icon.svg using assets/BuildIcon.ps1. Full reports include operator observations.
0.6.0-preview adds the nine-page shell, model-based speed control trials, a passive speed monitor and Python. GetPython.ps1 prepares a release checkout. The tracked runtime inventory also restricts Setup file ownership.
0.7.0-preview adds the capture monitor. Diagnostics.cs holds the states, alarm journal, settings revisions, evidence export and synthetic demo source. MonitorDesk.cs is the Control > Monitor page. tests/MonitorChecks.cs runs on a controlled clock except for the bundled demos, which take about 25 seconds. No serial device has been used to qualify it.
