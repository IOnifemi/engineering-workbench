# Engineering workbench delivery plan

## First engineering question

Did a drive start with permission, reach the requested speed by its deadline and hold it? If it failed, show the command, permissive, measured speed and controller output together with the exact failing samples. Reuse the same requirement and evidence format across model, software, processor, HIL and bench runs.

Start with one encoder-equipped DC motor. It exercises calibration, identification, control, sequencing and traceability before vehicle steering or SLAM complicate diagnosis. See [lab register](LAB.md) for hardware gates.

## Architecture

- A versioned JSON project links subsystem, interface, requirement revision, I/O mapping, units, calibration, test procedure and verdict. Mark results stale when linked inputs change.
- A native Windows Forms desktop executable imports CSV and JSON locally without a server. Keep analysis independent of rendering. Use a local acquisition process later for device access and timestamped streaming to the viewer. Select its runtime after checking the intended host. Keep replay usable without it.
- Each data source implements identify, capabilities, configure, start, read and stop. Separate recording, deployment and command permissions. Default to replay. Do not expose a generic device-write interface.
- A portable C controller owns initialization, one fixed-period step and reset. Isolate hardware timers, encoder capture, PWM and watchdog behind a target adapter. The target owns deadlines and output disable. Windows handles experiment setup, visualization and evidence.
- Preserve original data, sample sequence, device ticks, time base, host receipt time, units, quality flags and configuration hash. Use a common marker or measured clock mapping for multiple devices. If timing uncertainty can change a verdict, return inconclusive.
- Evaluate full-resolution data. Use bounded queues, count lost frames, decimate only for plots and make imports cancellable. Derive sample period from measured dynamics and validate transport capacity before selecting telemetry rate.

## Increment sequence and independent acceptance

| Stage | Deliverable | Exit test |
| --- | --- | --- |
| 1. Offline evidence viewer | Map a log to one requirement, plot synchronized signals, navigate violations and export a verdict with source hash and revision | Pass the fixture contract below, reject malformed units and timestamps, reopen an export and reproduce verdicts |
| 2. Instrumentation and identification | Import board or scope data, convert counts to shaft speed, estimate delay and dynamics from recorded excitation | Verify calibration against known counts, split estimation and validation runs, compare held-out residuals with a baseline and document operating range. If no motor logs exist, qualify capture first under the lab gates |
| 3. Model-in-the-loop (MIL) | Simulink reference controller and identified plant with saturation, disturbance and feedback loss cases | Freeze parameters, test vectors, sample period, limits and tolerances before comparing runs. Verify tracking, recovery and disable behavior. Check MATLAB licenses first |
| 4. Software-in-the-loop (SIL) | Compile portable controller C on host and replay identical vectors against the plant | Compare every output and state transition with MIL within documented numeric tolerances. Test reset, saturation and anti-windup. A native C harness avoids requiring code generation |
| 5. Processor-in-the-loop (PIL) | Execute controller on Nucleo with host-supplied vectors and actuator outputs disabled | Compare with SIL, log target cycle times, verify resets and dropped-frame handling. Host pacing does not prove real-time operation |
| 6. Hardware-in-the-loop (HIL) | Nucleo runs production control I/O against an F407 real-time plant emulator. Capture PWM and return synthesized encoder edges. No motor attached | Qualify interfaces first. Use the scope to measure loop timing and jitter. Require zero missed deadlines over a declared run, correct direction and count, and expected disable response to feedback loss. Use BCIT only if available and compatible |
| 7. Physical validation and automation | Run the secured motor bench after readiness review. Correlate LOGO! permissive events with controller telemetry | Compare bench and HIL results under matched conditions, record model error and verify independent stop. Report sequencing separately from speed tracking |
| 8. Vehicle reuse | Apply the same evidence model to Jetson propulsion, steering and LiDAR recordings | Verify time alignment and dropped-scan reporting on archived runs before a separate motion review |

## First increment acceptance contract

The first release covers offline import, timeline, checks and export. No device access or new packages. Use synthetic fixtures clearly labelled as such. The manager supplies expected results and reviews boundary cases independently.

CSV columns are time_ms, ready, start, target_rpm, measured_rpm and duty_pct. For this fixture only, use 100 ms samples, a start edge at 100 ms, target 1000 rpm, inclusive band 950 to 1050 rpm, entry by 500 ms after start and continuous sampled dwell of 300 ms. Require ready high before and at start. Evaluate deadline at entry and confirm dwell afterward. These values are test data only.

- Ready high from 0 ms, first in-band at 600 ms and still in band through 900 ms yields two passes.
- Ready low at start yields sequence fail. A simultaneous ready and start rise yields inconclusive ordering.
- First entry at 700 ms with full evidence through 1000 ms fails tracking. A band exit at 800 ms following entry at 600 ms also fails if no earlier qualifying interval exists.
- Missing 700 ms sample during the only possible dwell or recording ending at 800 ms yields inconclusive tracking. Reject duplicate or decreasing timestamps. Preserve raw row references.

## Management and release

One Claude assignment at a time. Manager checks scope, independently runs tests, reviews diffs and commits accepted work. Stop at usage warnings or two failed attempts and record the blocker. No recurring agents. Benchmark 100,000 rows on the actual host, aiming for first plot under five seconds and less than 500 MiB incremental memory. Run MATLAB separately. Record measured results before raising load.

Track code, schemas, fixtures, requirements and small reference outputs in Git. Keep large captures outside Git with hashed manifests. Run git diff --check, git status --short --branch and git fsck --full. Reproduce releases from a fresh clone. GitHub hosts the shared repository. See [roadmap and backlog](ROADMAP.md).
