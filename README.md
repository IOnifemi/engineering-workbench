# Engineering Workbench for Windows

Open bin\Workbench.exe. The native Windows Forms application runs locally without a web server, network connection, MATLAB or hardware. To rebuild on 64-bit Windows with the .NET Framework 4.x compiler, run build.cmd from this folder. Run test.cmd for the automated suite. Close the app before rebuilding.

## First run

The bundled Nominal.csv is synthetic. Click either check to locate its evidence. Drag on the plot or use the arrow keys to inspect samples. Open Late.csv for a missed deadline or Gap.csv for missing evidence. Pink shading indicates missing samples. Export evidence writes JSON with the full CSV embedded as base64, SHA-256, requirement revision, verdicts and sample indices. Reopen with Open run to recompute the checks. The hash checks consistency, not authorship. Keep sensitive exports private.

## Input contract for DRIVE-01 revision 1.0

Use unquoted UTF-8 CSV with a header. Required columns in any order are time_ms,ready,start,target_rpm,measured_rpm,duty_pct. Use decimal points, binary flags and duty between -100 and 100. Supply 100 ms samples with one rising start edge and constant positive target from start onward. Missing whole samples are allowed. Maximum CSV size is 32 MiB. JSON imports are limited to 64 MiB.

Ready must be high immediately before and at start. Tracking requires entry within 500 ms into a +/-5% band for 300 ms of consecutive sampled evidence. Both boundaries are inclusive. These are fixed example criteria. This version cannot control hardware or validate real-time safety.

See [delivery plan](PLAN.md) and [lab integration register](LAB.md).
