# Product specification | Acceptance evidence review

Draft 0.1, 29 December 2026. Phase B discovery prototype. Product owner decision pending. This specification authorizes a retrospective demonstration only. Demand and price remain unvalidated. See [commercial discovery](PHASE-A.md).

## Intended purchase and outcome

An automation integrator needs to demonstrate that a failed machine test was repeated successfully without losing evidence of the original failure. A controls engineer prepares the appendix, the project manager checks exceptions, and the client reviewer verifies the decision against source data. Preserve the existing customer test form and attach the appendix.

The user should be able to answer four questions from the package. Which requirement revision applied? What happened at the deadline? Which recording and source row support the conclusion? What remains unresolved? The reviewer owns the acceptance decision. The product does not authorize equipment operation.

## Demonstration contract

Start with a synthetic pump-drive project. The original speed is 924 rpm at the 500 ms deadline, below the 950 rpm lower bound. The retest reaches 957 rpm at that deadline and remains within limits through the next 300 ms. A third attempt lacks a sample and cannot establish dwell. These are separate attempts. A later pass cannot erase an earlier failure. The record does not identify a root cause.

| ID | Required behavior | Prototype evidence |
| --- | --- | --- |
| P01 | Start from a drive CSV. Append retests in supplied order. Reject byte-identical repeats without changing the project. | ReviewProject.Add and duplicate test |
| P02 | Keep separate sequence and tracking findings. Identify the decisive source line, raw timestamp and reason. Mark incomplete evidence inconclusive when it could change the result. | Engine tests and example navigation |
| P03 | Overlay the original and selected speeds aligned to the rising start command. Show the selected target band and deadline values. Break traces at missing intervals. | Native review screen and manual inspection |
| P04 | Retain source bytes, source name, hash, order, requirement revision and project notes in a local project. Reject unsupported revisions or hash mismatches. Recalculate on reopen. | Project round-trip and tamper tests |
| P05 | Generate a self-contained printable appendix with per-attempt results, source hashes, row values, pending review and escaped text. | Report tests and sample export |
| P06 | Keep the existing analysis and capture workflows accessible without auto-opening a port. | Engineering tools entry and regression suite |

### Scope and constraints

Native Windows Forms and .NET Framework, local files, no account or server. One user, one project at a time. Project files contain the original data in readable form. The prototype supports 12 drive runs of at most 1 MiB each, 2000 characters of notes and the fixed DRIVE-01 revision 1.0 CSV schema in the [operating guide](../README.md). Encoder captures require a separate workflow. Attempt order follows import order. The plot focuses on -100 to +1000 ms relative to start. Evidence rows use absolute file time. The selected band applies to the selected recording only.

The project is editable. Hash comparison detects inconsistent bytes, not deliberate replacement of both bytes and hashes. No authenticated identity, immutable audit trail, access controls, approval routing, digital signatures or regulated-use claims. Use public, approved redacted or synthetic data only. HTML printing depends on the local viewer. Preserve the original project with the report.

## Pilot backlog and exit conditions

| Priority | Next requirement | Acceptance test before a customer pilot |
| --- | --- | --- |
| Must | Map approved customer columns, units, sample quality and time bases | Two authorized exports from different systems reproduce reviewer-labelled reference cases. Unknown units and ambiguous ordering block automatic passes |
| Must | Version requirements, thresholds, asset ID, firmware build, procedure and run metadata | Changing a requirement creates a new revision, marks old results stale and preserves previous evidence |
| Must | Link retests to issues, owners and dispositions | A reviewer can trace a closed issue to the corrective action and original failure. A new missing sample cannot silently clear it |
| Must | Customer template and export manifest | Client reviewer accepts a printable PDF with identifiers, pagination and evidence references. Manifest verifies in a separate offline session |
| Must | Deployment and reliability | Test clean installation, rollback, interrupted saves, malformed projects, keyboard access and 100/150% display scaling. Verify no unsolicited network or device access |
| Should | Bulk import and custom rules | Time 100000 rows against a five-second first-view target on the agreed host. Measure peak memory, operation cancellation and false verdicts |
| Deferred | Cloud collaboration, licensing service, full PLC editor, HIL and live commands | Reopen only with buyer evidence and separate risk review |

## Moderated evaluation

Give the reviewer the example without guidance. Ask them to locate the original failure, identify the retest measurement, explain why attempt three cannot be accepted, add a note, reopen a saved copy and export the appendix. Record time, wrong answers, assistance and objections. Observe whether the native interface and exported appendix tell the same story.

For two prospect comparisons, use matched cases and alternate workflow order. Include preparation, rework, support and reviewer time. Gate further investment on the customer evidence in [Phase A](PHASE-A.md), including at least 30% less total effort, no unsupported passes or missed failures, accepted format and an authorized paid pilot. No customer trial has been conducted.
