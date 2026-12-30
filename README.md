# Engineering Workbench for Windows

Open bin\Workbench.exe. The native Windows Forms application runs locally without a web server, network connection, MATLAB or hardware. To rebuild on 64-bit Windows with the .NET Framework 4.x compiler, run build.cmd from this folder. Run test.cmd for the automated suite. Close the app before rebuilding.

## First run

The bundled Nominal.csv is synthetic. Click either check to locate its evidence. Drag on the plot or use the arrow keys to inspect samples. Open Late.csv for a missed deadline or Gap.csv for missing evidence. Pink shading indicates missing samples. Export evidence writes JSON with the full CSV embedded as base64, SHA-256, requirement revision, verdicts and sample indices. Reopen with Open run to recompute the checks. The hash checks consistency, not authorship. Keep sensitive exports private.

## Input contract for DRIVE-01 revision 1.0

Use unquoted UTF-8 CSV with a header. Required columns in any order are time_ms,ready,start,target_rpm,measured_rpm,duty_pct. Use decimal points, binary flags and duty between -100 and 100. Supply 100 ms samples with one rising start edge and constant positive target from start onward. Missing whole samples are allowed. Maximum CSV size is 32 MiB. JSON imports are limited to 64 MiB.

Ready must be high immediately before and at start. Tracking requires entry within 500 ms into a +/-5% band for 300 ms of consecutive sampled evidence. Both boundaries are inclusive. These are fixed example criteria. This version cannot control hardware or validate real-time safety.

See [delivery plan](PLAN.md) and [lab integration register](LAB.md).

## Encoder analysis (MOTOR-02 revision 1.0)

Choose **Encoder analysis**, **Synthetic example**, then **Analyze**. Inspect the validation trace and select **Show residuals**. To see a poor fit, replace the validation recording with Encoder-Mismatch.csv. All bundled encoder examples are synthetic.

For your own data, choose the estimation CSV and enter effective counts per output-shaft revolution, including quadrature and gearing exactly once. Verify against known shaft revolutions and an independent speed reference. Reverse polarity if the positive shaft direction is opposite the counting direction. One file calculates speed. Add an independent recording from the same setup to identify and test the model.

Encoder analysis requires this exact UTF-8 header with unquoted numeric rows and decimal points.

    time_ms,encoder_count,duty_pct
    0,0,0
    20,0,35
    40,15,35

Supply 32 to 100001 rows per recording, up to 16 MiB, using the same fixed period and no missing samples. Counts are signed cumulative integers with rollover already resolved. Duty ranges from -100 to 100 percent. Speeds are interval averages labelled at the end of each interval, using the command at its start.

**Export samples** writes full-resolution speeds for the displayed recording. With two files it includes validation predictions and measured-minus-predicted residuals. **Export summary** saves input hashes, calibration, duty ranges, model and error metrics in JSON. Keep the original files with the report. Only drive evidence JSON can be reopened in the drive viewer.

### Model scope

The estimator minimizes free-running squared speed error on the estimation record using a first-order, zero-offset model with integer delay from zero to eight intervals. The time constant search spans one tenth of an interval to the estimation duration. Prediction starts at the first observed speed with earlier duty assumed equal to the first command. Validation compares subsequent predictions with measured speed and a baseline holding the initial speed. Lower error alone cannot establish suitability for control. Inspect residuals, saturation, load changes, backlash and dead zones.

Equivalent full recordings are rejected. Trimmed or overlapping copies may escape detection. No live capture, physical calibration or firmware deployment has been performed.
