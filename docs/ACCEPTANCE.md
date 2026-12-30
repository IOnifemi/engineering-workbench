# Increment 2A acceptance record

Scope is commissioning from recorded encoder data. No equipment access. This is a pre-bench engineering aid. Model estimates are not controller settings.

| ID | Acceptance criterion | Verification |
| --- | --- | --- |
| CAL-01 | Convert signed cumulative counts to interval-average shaft rpm with effective counts per output revolution and direction. Preserve interval-end time and interval-start duty. | Hand calculation, reverse polarity and CSV export |
| CAL-02 | Reject missing or nonuniform samples, bad units, bad calibration, malformed counts and nonfinite commands. | Negative fixtures |
| ID-01 | Estimate a stable first-order discrete response and integer delay using only the estimation recording. | Quantized synthetic reference, 20 ms period, gain 18 rpm per duty point, time constant 180 ms, delay 40 ms. Limits are 2% gain, 5% time constant and exact delay |
| ID-02 | Verify on separate data, reject equivalent runs and unequal periods. Do not refit on validation data. | Compare against independently calculated fixed-speed baseline, require nominal RMSE below 2 rpm. Deliberately mismatched validation must expose poor prediction |
| UI-01 | Allow single-record calibration, paired identification and evidence export. Invalidate stale results when inputs change. | Exercise native window, plot, file export and reset |
| REG-01 | Preserve drive checks. Package and build from a fresh checkout without third-party downloads. | Run test.cmd, verify archive and Git |

The synthetic limits check the implementation only. Establish physical limits after inspecting actual motor data. Hardware acquisition and real-time timing validation remain separate interface gates.

## Verification record

See tests/MotorChecks.cs, tests/Checks.cs and the independent reference generator tests/GenerateFixtures.ps1. At 12000 counts per output revolution, the synthetic validation case returned 18.00000 rpm per duty point, 179.9988 ms time constant, 40 ms delay, 0.0901 rpm validation RMSE and 468.8546 rpm baseline RMSE. The mismatched run lost to the baseline.

Before bench work, establish motor and encoder identifiers, decoder mode, gearing, board timer configuration, timestamp source, transport and electrical compatibility. Compare known revolutions and scope timing with recorded values. Keep actuator commands disabled during interface qualification.

## Increment 2B

tests/AcquisitionChecks.cs exercises scheduled replay, cancellation, device and host timing, encoder round trip, native display, buffer limits, serial framing and injected timing, sequence and transport failures. Hardware acceptance is pending. On an identified, output-disabled target compare transmitted sequence counts and timing with an independent reference, test disconnect and port release, then document sustained throughput and driver behavior before qualifying the adapter.
