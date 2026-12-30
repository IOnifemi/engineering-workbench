# Customer discovery field guide

Status at issue: no contacts made, interviews conducted, customer files obtained or sales agreed. Use the accompanying CSV as an empty research log. Record firm codes and role, not confidential project or contact details.

## Recruiting

Start in BC for interview access. These are public research leads, not qualified buyers.

- [InnovENG](https://innoveng.ca/services/plc-dcs-scada-system-design-integration/) serves Western Canadian integration projects. Seek a controls lead and ask about mixed PLC and SCADA evidence.
- [VitroVentures](https://vitroventures.ca/plc-hmi-programming) describes BC programming services. Ask how machine changes are demonstrated to customers.
- [Powertech Labs](https://www.apegs.ca/assets/powertech-labs-inc-senior-controls-plc-engineer-hydrogen-stations.pdf#page=2) has historically advertised FAT leadership responsibilities. Seek workflow feedback only. Do not assume an active opening or request sensitive data.
- Recruit three additional independent integrators or OEMs and two end-user reviewers. Include a satisfied incumbent-tool user to test the case against switching.

### Unsent invitation

I'm researching how controls teams document factory acceptance tests after a failed check and retest. Could we spend 25 minutes walking through how your last project went from recorded data to a customer-reviewed report? No confidential files, machine access or preparation needed. I'm especially interested in what already works well.

## Interview sequence

1. Ask about the most recent witnessed test, its date, deliverable, tools and who reviewed it. Avoid describing the proposed product yet.
2. Reconstruct one failed check and retest. Where did the evidence originate? How did the reviewer find the right file, revision and exact interval? What was sent back for correction?
3. Record hours by role, number of packages last year, revisions, waiting time and consequences. Separate measured time from recollections. Who bears the cost on fixed-price versus hourly work?
4. Which steps cannot change? Ask about customer templates, restricted sites, permitted exports, approved software, retention, signing and purchasing procedures. What did the last approved tool replace?
5. Ask for an authorized redacted walkthrough or synthetic equivalent. Do not retain files without explicit scope and deletion terms. Ask who can approve a timed pilot and what would make it unacceptable.
6. Only now show the sample appendix. Ask what the reviewer would reject. Offer the fixed-scope pilot if suitable. Log a dated next step or a refusal and the reason.

## Paper prototype for review

Illustrative only. No client data. DRIVE-01 rev 1.0, test T02, 100 ms samples. Start at 100 ms. Target 1000 rpm. Require entry into 950 through 1050 rpm by 600 ms and a 300 ms continuous sampled dwell.

| Record | Evidence | Disposition |
| --- | --- | --- |
| Late.csv | Row 8 at 600 ms reads 924 rpm. First entry occurs at 700 ms. | Fail, 100 ms late |
| Nominal.csv | Row 8 at 600 ms reads 957 rpm. Rows 8 through 11 stay in band through 900 ms. | Pass on retest, preserve prior failure |
| Gap.csv | The 700 ms observation is missing. | Inconclusive, request new evidence |

For the pilot add source hashes, asset and build IDs, rule revision, issue owner, corrective action, reviewer, date and disposition. Never infer what changed in the machine from the trace alone.

## Timed comparison

Use matched historic cases of comparable complexity and counterbalance which workflow runs first. Agree ground truth with the reviewer before starting. Include mapping, setup, corrections and handoff. Record time for the incumbent and proposed processes separately. Have a second reviewer locate a failing row and detect the missing sample without coaching. Record all disagreements and support minutes. The decision owner reviews the Phase A gates after ten interviews or sooner if the premise is disproven.
