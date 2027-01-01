# Engineering Workbench for Windows

[Roadmap and backlog](https://github.com/IOnifemi/engineering-workbench/blob/main/ROADMAP.md) | [Release procedure](https://github.com/IOnifemi/engineering-workbench/blob/main/RELEASE.md)

Open Workbench.exe from the extracted portable package or bin\Workbench.exe from the development checkout. The separate setup bundle includes INSTALL.md for per-user installation. The native Windows Forms application runs locally without a web server, network connection, MATLAB or hardware. To rebuild on 64-bit Windows with the .NET Framework 4.x compiler, run build.cmd from this folder. Run test.cmd for the automated suite. Close the app before rebuilding.

## Acceptance review prototype

The app opens on Home with a synthetic pump-drive project ready to explore. Choose Continue review to see the run history. Use Ctrl+1 through Ctrl+9 for Home, Review, Drive viewer, Encoder analysis, Acquisition, Projects, Tests, Control and Python. Ctrl+K opens search. Ctrl+B toggles the sidebar. Choose an item in Next actions to open its source. Acquisition continues while you switch tabs. Check the recording indicator and stop and save your capture separately. Project files contain review data, registers and test records. Save scripts and captured data separately.

Drag the divider above Source data to resize the lower panel, or double-click it to restore the default. In Drive viewer, scroll over the plot to zoom and double-click to fit the whole recording.
 Select Original, Retest 1 or Retest 2 to review failed, passing and inconclusive speed checks. Choose Start permissive to inspect digital signals. The plot uses time relative to start. The evidence row uses file time.

Use File > Import log to start a separate project with your own DRIVE-01 recording. Add retests in chronological order. Save project writes an editable .ewp file containing raw recordings and notes. Open reloads and checks it. Create report opens the customer report editor. Use your local print dialog for PDF. Keep sensitive data private. See the [product specification](docs/PRODUCT.md).

Use the left sidebar to open the drive viewer for the selected run, encoder analysis or acquisition. Click a plot position to select its nearest recorded sample. The source table and plot cursor follow each other. Finding always shows the rule evidence, even when inspecting another sample. Project notes apply to all runs. Ready and Start have separate digital tracks.

Keyboard shortcuts include Alt+F for File, Ctrl+N for new from CSV, Ctrl+O for open, Ctrl+S for save, Ctrl+E for export and Ctrl+Tab to cycle through the lower panels. Use the arrow keys in the table and run list.

## Drive viewer

The bundled Nominal.csv is synthetic. Click either check to locate its evidence. Drag on the plot or use the arrow keys to inspect samples. Open Late.csv for a missed deadline or Gap.csv for missing evidence. Pink shading indicates missing samples. Export evidence writes JSON with the full CSV embedded as base64, SHA-256, requirement revision, verdicts and sample indices. Reopen with Open run to recompute the checks. The hash checks consistency, not authorship. Keep sensitive exports private.

## Importing industrial text exports

Use Home > Import log or Review > Add retest. Choose a UTF-8 CSV, TSV, TXT, LOG or PSV file up to 1 MiB. Use one header row with unique names and one complete sample per line. Comma, tab, semicolon and pipe delimiters are supported, including quoted fields and escaped double quotes. Select point or comma decimals. Thousands separators, multiline cells and proprietary binary formats are unsupported.

Assign six distinct columns. Choose ms, s, microseconds or ISO 8601 timestamps with explicit offset (for example 2026-01-01T12:00:00.100Z). ISO times are relative to the first sample. Select rpm, rad/s or rev/s separately for target and measured speed. Duty can be signed percent or a fraction. Ready and Start accept 0/1, ON/OFF and TRUE/FALSE, with selectable polarity.

For examples/Mapped-drive.csv choose semicolon and decimal comma. Map Clock to seconds, Interlock to active low, RunCmd to active high, SP and Motor to rev/s, and Output to fraction. Preview checks every row and displays the first ten. Expect two passes. Import only after confirming the physical meanings. On retest, matching headers reuse the last mapping for review. Recheck units if the export configuration changed.

The 100 ms drive grid still applies. No interpolation or resampling occurs. The project and drive evidence keep the original file, including unused columns. Review data before sharing. The appendix lists source tags and conversions. Use the project wizard for mapping. The standalone drive viewer and encoder tools still expect their own schemas.

## Configurable acceptance criteria

In Review, select Edit criteria. Enter a requirement ID, a symmetric tolerance (0.01 to 99 percent of the recorded target), an entry deadline, a hold time and a Ready lead time. Each time is 100 to 60000 ms in 100 ms steps. Ready must remain high at every sampled instant from the specified lead time through the start edge. The target comes from the recording.

Choose Preview to compare all current and proposed verdicts. Apply revision recalculates the entire project. Save project to keep the changes. Select a prior revision to reuse its limits as a new revision. The printable appendix distinguishes current findings from superseded verdicts. Up to 100 revisions can be added. These local snapshots are editable and do not constitute signed records.

Older projects open with the original defaults. Revised projects and exported evidence require the updated application. Raw CSV opened independently uses defaults. To inspect a run under project criteria, use Drive viewer from the review sidebar. The 100 ms sample period and input schema are fixed.

## Default criteria for DRIVE-01 revision 1.0

Use unquoted UTF-8 CSV with a header. Required columns in any order are time_ms,ready,start,target_rpm,measured_rpm,duty_pct. Use decimal points, binary flags and duty between -100 and 100. Supply 100 ms samples with one rising start edge and constant positive target from start onward. Missing whole samples are allowed. Maximum CSV size is 32 MiB. JSON imports are limited to 64 MiB.

Ready must be high immediately before and at start. Tracking requires entry within 500 ms into a +/-5% band for 300 ms of consecutive sampled evidence. Both boundaries are inclusive. These are the initial example criteria. This version cannot control hardware or validate real-time safety.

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

Equivalent full recordings are rejected. Trimmed or overlapping copies may escape detection. No physical capture, calibration or firmware deployment has been performed.

## Acquisition (milestone 2B)

Open **Acquisition**, choose **Replay CSV**, then select examples/Encoder-Estimate.csv. Playback follows the recorded device time. Stop or wait for completion, then use **Save encoder CSV** and open that file in Encoder analysis. Enter 12000 counts per revolution only for the supplied synthetic examples. **Save timing CSV** includes sequence and elapsed host read time in milliseconds. It is a diagnostic export, not an encoder input. Replay synthesizes sequence numbers starting at zero.

### Serial interface contract

The board must already stream ASCII rows without a header, terminated by LF or CRLF. Example frames follow.

    41,820,265,35
    42,840,767,35

Fields are nonnegative consecutive sequence number, device time in milliseconds, signed unwrapped encoder count and signed duty percentage (-100 through 100). Use decimal points and fixed intervals. No sequence rollover within a session. A row may contain up to 160 bytes before LF. Select the matching baud (default 115200), 8 data bits, no parity, one stop bit and no flow control. No additional driver is bundled.

Confirm the intended COM port, board identity, compatible firmware, timing and disabled outputs before choosing Open serial. No scanning or application commands are sent. DTR and RTS are off but opening the port can still reset some devices. Live hardware remains unqualified. Windows display timing is best effort. Host timestamps measure software read completion and cannot establish transport latency or control-loop deadlines.

The display shows the last 500 frames at a nominal 10 Hz. Capture stops on a missing sequence, invalid frame, irregular timestamp, transport error, two seconds without a complete serial line, manual stop or 100001 frames. Only the validated prefix remains in memory. Save to new filenames before leaving. CSV files do not encode why capture ended. Preserve the displayed fault separately. Use at least 32 samples for analysis.

## Trace inspection and issue control

In Review, click the legend for Selected rpm or Original rpm and drag across the plot. One highlighted trace owns the cursor and table. Changing traces selects the nearest recorded sample relative to start. Ready and Start work the same way. The Finding tab still describes the selected run. Drive viewer supports Measured and Target. Encoder analysis supports Measured and Predicted when a paired fit exists.

Choose a run and check, then Issue register in the sidebar. New issues use the active trace's recording and the check finding row. Enter the owner and finding, then Record update. Select an issue to record further actions, reassign, reopen, or close it with a later passing run for the same check. Verify that the asset, target, and test conditions are comparable before closing. Locate source returns to the originating run under current criteria.

Criteria revisions require a reason. Prior criteria and verdicts remain in the exported appendix. A criteria change marks previous issue dispositions Review required until reassessed. New changes record the Windows username and UTC time, both included in the project and appendix. Review these details before sharing. Save project to persist changes. Older builds cannot open the updated project format. The register allows 500 events. Local files remain editable and are not authenticated audit logs or electronic approvals.

## Customer reports

In Review select Create report (Ctrl+E). Choose the full evidence report, review summary or reduced-disclosure summary. Enter customer, preparer, organisation, document ID, issue, date and classification. Choose an accent colour and optionally a PNG up to 1 MiB, 4096 pixels per side and 8 megapixels. Header preview is illustrative. Verify the exported layout before delivery.

Apply updates the open project. Save project to persist it. Export HTML also applies the current profile. Save profile writes a reusable .ewbrand file with the header fields and embedded logo. Check dates and document numbers when reusing it. Document issue is separate from criteria revision.

The full report and regular summary contain the project title, file names, active criteria, verdicts, open issue count and pending human review. The full report additionally includes notes, source evidence, mappings, historical findings, usernames and issue events. Check for sensitive details. Open the standalone HTML locally and use Print > Microsoft Print to PDF for a PDF copy. Review page breaks before sharing.

## Recovery and local diagnostics

In the main Workbench workspace, changed review projects are checkpointed on a 30-second UI timer. A busy window can delay a checkpoint. After an interruption, use File > Recover project. Choose a timestamp and inspect the restored unsaved copy before saving under a new name. Invalid copies are rejected. Try an earlier timestamp if needed. Delete copy removes an obsolete snapshot after confirmation.

The local folder %LOCALAPPDATA%\EngineeringWorkbench\Recovery holds up to three snapshots per session and 24 overall under normal operation. Saving or intentionally discarding changes clears that session's snapshots. Copies from interrupted sessions may remain until deleted or rotated. The operations log records UTC time, operation and exception type only. It restarts at approximately 256 KiB.

When replacing a saved project, Workbench retains up to three previous versions in the adjacent folder named after the file plus .backups. Use File > Restore saved backup to select a .bak file. Keep a separate off-device backup. Avoid editing one file in multiple instances.

Recovery files contain full unencrypted project data, including embedded recordings. Apply your organisation's retention policy. Acquisition buffers, unsaved standalone tool settings, open dialogs and changes since the latest checkpoint are outside scheduled recovery. A last checkpoint on a UI exception is best effort. These features do not guarantee recovery after power loss.

## Integrity and sharing in 0.3.0-preview

Version 0.3.0 introduced the EWP-2 envelope. Its SHA-256 checksum covers the complete serialized project, including mappings, criteria, history, branding and notes. Unexpected changes or truncation cause rejection. This detects accidental changes only. Anyone able to replace the file can recalculate the checksum. Legacy projects remain readable without that checksum. Keep an original copy for older versions before resaving. Files and backups remain unencrypted.

Create report defaults to the standard summary. For external review choose Reduced disclosure to withhold branding, customer and project names, original filenames, notes, usernames, history, logo and raw evidence. The requirement identifier, criteria, attempt order, outcomes and outstanding issue count remain visible. Check those values for confidential content before distribution. Full reports require confirmation. Project and evidence files contain original recordings and are not substitutes for reduced reports.

File > About Workbench shows the product version. Each ZIP contains release-manifest.json listing executable SHA-256 values, signature status and direct managed assembly references. This inventory does not cover operating system patches, native dependencies or runtime-loaded components. The installer optionally uses the Windows Script Host shell for shortcuts.

## Project workspace in 0.4.0-preview

Open Projects (Ctrl+6) to explore the synthetic pump example. For your own work, import a new recording first. Use Rename and Save project to create a local .ewp file. Under Project files, choose a folder and double-click a project to switch. One project is active at a time. The folder selection lasts for this session.

1. Add equipment in Assets. In Overview, use Set asset to assign the original recording and every retest to one asset. Keep separate test series in separate files.
2. Add requirements with a revision and optional parent ID. Start and Speed use the current project criteria. Manual requirements and those for other assets remain unverified. Changing the assignment or criteria changes the current matrix. Archive a project copy and export before revising it.
3. Open Traceability and double-click an automated result to review its source. Export matrix writes CSV with identifiers, titles, recording names and hashes. Review these details before sharing. Overview counts run checks once each, regardless of how many requirements refer to them.
4. Use Documents for revision references. Attachments are neither embedded nor opened. Remove dependent entries before deleting an asset or parent requirement.

Version 0.4 saves and recovery snapshots use EWP-3 with the same payload checksum as EWP-2. Older files open with empty registers. Retain the original if you need to use an earlier application version.

## Test execution in 0.5.0-preview

Home shows checks for all recordings. Needs attention filters the list to failures and inconclusive results. Double-click to open the original evidence. Signed runs counts operator attestations, including failed runs.

1. Open Tests (Ctrl+7). Try the example with Nominal.csv, then repeat with Late.csv. For a new project, assign an asset under Projects > Overview first.
2. Create a procedure or revise its latest version. Start and Speed use the active project criteria and the selected recording. Expected text is descriptive. Manual steps require a verdict and an observation. The app sends no commands to equipment.
3. Use Run & sign off to inspect each result. Enter an operator name and record the sign-off. Save with Ctrl+S. A typed name is self-reported and does not authenticate the operator or approve the project.
4. Choose an execution from history or start a new execution. Comparisons use the preceding execution for the same procedure name and asset. Unchanged steps at the same position show a regression for PASS to FAIL. A change in recording or criteria can explain the difference. Double-click a step for evidence.
5. Full reports include execution evidence and operator names. Brief and reduced reports omit execution history. Manual observations do not change the automated traceability matrix.

Projects support 100 procedure revisions, 32 steps per revision and 200 executions within the file size limit. EWP-4 saves retain manual observations and rebuild automated evidence using the recorded criteria revision. Older files open with empty test libraries. Keep original copies for older app versions.

## Controller trials (0.6.0-preview)

**Monitor a recording.** See Industrial monitoring and diagnostics below.

**Compare controllers.** Select the synthetic example in Encoder analysis and choose Analyze. In Control, choose Use encoder fit. Alternatively analyze two independent, uniformly sampled recordings. The tuner accepts positive gain models whose held-out prediction beats holding the initial validation speed constant. This check cannot establish model validity outside the measured range.

The model starts from rest. A constant speed target is applied at time zero and an opposing load, expressed as equivalent duty percentage points, enters halfway through. The first-order response uses the fitted gain, lag, sample period and discrete input delay. Manual output tests fixed duty on this model. PID uses derivative on measurement and conditional integration with bounded integral state. Output is limited to zero through the selected positive duty ceiling. A negative predicted speed can occur under an opposing load. No friction or reversal constraints are modeled.

Pin current to compare two controllers on the same scenario. Suggest PI pins the existing controller and searches 18 candidate gain pairs using integrated absolute tracking error with peak and final-error penalties. Compare response, saturation, residual error and load recovery. Suggestions do not establish stability or authorize deployment. CSV export records the active trial and parameters. Tuning settings are session-local and separate from project evidence.

Design references include [tracking and disturbance rejection](https://www.mathworks.com/help/control/getstart/tune-pid-controller-to-balance-tracking-and-disturbance-rejection.html), [anti-windup methods](https://www.mathworks.com/help/simulink/slref/anti-windup-control-using-a-pid-controller.html) and [alarm configuration](https://www.docs.inductiveautomation.com/docs/2027/platform/alarming/configuring-alarms).

## Industrial monitoring and diagnostics (0.7.0-preview)

### Try it without hardware

1. Open Control (Ctrl+8), select Monitor and choose Play demo. The synthetic stream lasts about 13 seconds. Search (Ctrl+K) also offers Play monitoring demo.
2. At 3 seconds duty reaches 94 percent, then speed passes 1600 rpm. Both alarms clear near 4.5 seconds.
3. At 6 seconds the stream pauses for 1.6 seconds. Data age rises, the state changes to STALE and readings are labelled Last. Samples then resume and the state is RECOVERED for two seconds.
4. At 7 seconds of device time the shaft reverses and both alarms trip in the reverse direction. The run ends as REPLAY COMPLETE with 2 speed trips and 2 duty trips.
5. Select an event in the journal to hold the trend on it. Choose Latest to return. Open Diagnostics for sample interval, receipt rate and the longest gap. Switch the time axis to Receipt time to see the pause as empty time.
6. Change High rpm to 800 and choose Apply settings. The recording is evaluated again as revision 2. Choose All revisions to see the earlier events.
7. Choose Export evidence. Then try Signal loss, which ends as DISCONNECTED after about 8 seconds.

To use a recording instead, choose Open acquisition, Replay CSV and examples/Encoder-Validate.csv, then return to Control. Use 12000 counts per output revolution for the supplied examples. For an actual encoder, enter its calibrated effective count including quadrature and gearing.

### Data states

| State | Meaning |
| --- | --- |
| WAITING | The source is open and no sample has arrived. |
| HEALTHY | The last sample arrived within the stale limit. |
| STALE | No sample for longer than the stale limit. Readings are the last received values. |
| RECOVERED | Samples resumed within the last two seconds. |
| REPLAY COMPLETE, STOPPED, FRAME LIMIT | The capture ended normally. Readings are historical. |
| DISCONNECTED | The source was lost, or serial input had no complete line for two seconds. |
| FAULT | The source could not be opened or sent invalid data. The reason is shown. |

Data age uses the monotonic host clock, measured from when the last complete sample was received. Device timestamps are used only for speed and the device time axis. A paused stream can therefore have continuous device time and still be stale. Set the stale limit above the sample interval. For serial sources use less than 2000 ms, because the connection is closed at that point.

### Alarms and settings

Speed is the mean over each interval between adjacent samples and belongs to the later sample. An alarm trips when the magnitude is at or above its limit and clears below the limit minus the deadband. A reversal closes the event in one direction and opens another. Every received sample is evaluated, whichever page is open.

Settings take effect when you choose Apply settings. Each change evaluates the whole recording from its start as a new revision. Earlier revisions stay in the journal and in exports. A recording allows 20 revisions and then refuses further changes. Settings last for the session.

### Evidence export

JSON contains the source, outcome, all settings revisions, events, units, clock definitions and every sample. encoder_csv_sha256 matches the file written by Save encoder CSV. CSV contains one row per event with its UTC, receipt and device times. UTC is the host wall clock at capture start plus receipt time and is not synchronized to the device. Exporting during capture produces a partial record marked finished false. Exports are written only to new files. They include the source file name or port, without its folder. They are editable and are not signed records.

Closing or starting a new capture asks before discarding unsaved samples or an unexported journal. Demo runs can be repeated, so they do not ask.

This display is a diagnostic aid. Refresh is nominally 10 Hz and Windows scheduling and serial buffering add delay. It is not a protective function and sends nothing to the device.

## Local Python analysis

Open Python (Ctrl+9). Select a recording in the sidebar and press F5 to run the example. The active recording is available as run and the collection as runs. Use run.time, run.target and run.measured for arrays. Save scripts as .py files. Stop interrupts a calculation. A forced restart clears session variables. Interactive input() is unsupported.

Only execute code you trust. The bundled interpreter runs with your Windows permissions and can access files, devices and the network. Scripts are not sandboxed.

For a source build with Python, run GetPython.ps1 once from the source folder before build.cmd. The script retrieves the pinned Windows x64 runtime and NumPy. Normal use requires no download. Packaging requires the runtime, and checks all files against python/runtime.sha256. See THIRD-PARTY.md for notices.
