# Engineering Workbench roadmap

The current baseline is 0.7.0-preview for Windows x64. The priorities below are proposed delivery order. The version numbers are planning targets.

| Stage | Engineering outcome | Exit criteria |
| --- | --- | --- |
| Delivered - Reproducible validation | A reviewer can repeat a proposed change on a clean Windows runner. | PR checks build the app, exercise Python and installation, verify both ZIPs, and block a failed merge. |
| 0.8 - Recorded evidence | An engineer can reproduce a tuning decision from the project. | Reopening a trial restores model provenance, settings, baseline and metrics. Old projects remain readable. |
| 0.7 - Monitoring and diagnostics, implemented | A technician can distinguish stale telemetry, a speed excursion and a disconnected sensor. | Replay fixtures verify timeouts, alarm transitions, calibration and event export without attached equipment. |
| 1.0 candidate - Distribution | A customer can evaluate an identified build and recover from an interrupted update. | Signed artifacts, clean Windows installation and rollback tests, display scaling checks, documented support scope and independent acceptance review. |

## Prioritized backlog

| ID | Priority | Deliverable | Verification |
| --- | --- | --- | --- |
| WB-01 | P0 | Validate scaling and keyboard navigation | Exercise all nine pages at 100%, 125% and 150% with focus order and no clipping. |
| WB-02 | Implemented in 0.7 | Detect stale capture data | Pause a synthetic stream and display data age and stale status before resuming. |
| WB-03 | P1 | Save control studies | Restore source hashes, sample interval, constraints and controller comparison from a versioned fixture. |
| WB-04 | Implemented in 0.7 | Export a timestamped alarm journal | Compare event count, direction, trip and clear times against a calibrated replay. |
| WB-05 | P1 | Compare desktop and embedded control calculations | Replay identical reference vectors through MIL and SIL and report deviations against declared tolerances. |
| WB-06 | P2 | Qualify a read-only bench adapter | Use the [lab register](LAB.md) to verify interface, firmware identity and disconnect behavior before PIL or HIL. |

## Delivery policy

Start from current main. Link the backlog ID or issue to the pull request, include reproducible evidence and keep production data outside the repository. Review changes to the workflow and installer as carefully as controller logic. Resolve review discussions and pass Windows validation before merging. Release steps are in [RELEASE.md](RELEASE.md).
