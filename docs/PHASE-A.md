# Phase A | Commercial discovery decision

29 December 2026 | Desk research complete | Customer validation pending

## Recommendation

Fund customer discovery and a sample deliverable. Defer platform expansion, live commissioning and a UI rewrite. Test whether controls integrators will pay for a local Windows tool that converts recorded machine signals into a client-ready factory acceptance test (FAT) evidence package and shows exactly what changed on retest.

Start with Western Canadian automation integrators and packaged equipment builders delivering repeated pump, drive or skid projects. Seek firms performing at least two witnessed tests per quarter with electronic traces, client-specific templates and repeated revisions. These are screening hypotheses. The operator is a controls engineer, the approver is a project or engineering manager carrying delivery costs, and the reviewer is the end customer's representative. Ask IT about local installation and data handling separately.

A project qualifies only when the team has a measurable report or retest burden, usable data and discretion to change how evidence is assembled. Avoid safety certification, regulated electronic signatures and projects where acceptance is entirely visual. No market size, sales forecast or customer commitment has been established.

## Why this problem

[ISA's summary of IEC 62381](https://www.isa.org/standard/isa-62381) identifies acceptance testing in process automation. The [CSIA practices manual](https://controlsys.org/wp-content/uploads/2024/05/BPB-V6.1-Release.pdf#page=138) discusses integrator responsibilities around client participation and documented requirements. A [practitioner discussion](https://www.plctalk.net/forums/threads/panel-building-fat-and-field-install-check-lists.146550/) illustrates checklist creation difficulties. These support the existence of the workflow. They do not establish recurring rework costs, prevalence of CSV exports, a preference for offline operation or willingness to pay.

### Alternatives and buying objections

- **Existing templates and scripts.** Treat Excel, Word, screenshots and internal scripts as the default alternative to investigate. Replacing a customer-approved template could make adoption uneconomic. First try attaching an evidence appendix to it.
- **Digital FAT execution.** [Operations1](https://operations1.com/en/software/fat-software) already offers configurable checklists and automated documentation. If the main problem is collecting signatures or completing forms, investigate partnering or stop.
- **Controller testing.** [Siemens TIA Portal Test Suite](https://cache.industry.siemens.com/dl/files/229/109825229/att_1157426/v2/TestSuiteOLH_enUS_en-US.pdf) supports PLC testing. Ask whether teams already deliver its output directly and whether mixed-vendor work causes extra effort.
- **Model verification.** [MathWorks](https://www.mathworks.com/help/sltest/ug/requirements-specification-and-management.html) documents requirements-linked tests and reporting. A team standardized on that workflow has little reason to replace it. Accept their exports where useful.
- **Measurement reporting.** [NI DIAdem](https://www.ni.com/en/shop/data-acquisition-and-control/application-software-for-data-acquisition-and-control-category/what-is-diadem/select-edition.html) is a credible alternative for analyzing and automating measurement reports. Ask how much custom scripting and maintenance their current workflow requires.
- **Test management.** [Testmo](https://www.testmo.com/pricing/) lists $59/month for five users and $249/month for fifteen on its pricing page. This is an adjacent software budget reference, not an industrial FAT quote. No like-for-like public price was established for the proposed workflow.

The proposed advantage is a repeatable path from mixed-source data through a versioned acceptance rule to exact failure evidence and an auditable retest history, all on the customer's Windows workstation. Competitor documentation does not prove that this combination is unique.

## Product decision

Three directions were considered. A general engineering suite demands several mature toolchains before a buyer sees value. A standalone acquisition tool creates immediate device support costs and competes with instrument software. Evidence preparation can be tested using one completed project, without controller access or migration. It also connects systems requirements, controls analysis and automation sequences in one deliverable.

For the first demonstration, import an approved, redacted trace and map signal names, units, polarity and timestamps. Link a requirement revision and procedure to each check. Show expected and observed values, source rows, uncertainty, exceptions and the original failed result beside the retest. Export a customer-formatted PDF appendix plus a portable evidence manifest. Require a human reviewer to decide acceptance. No claim of compliance or certification.

The existing build provides a fixed drive rule, plots, recording replay and hashed evidence. General mapping, a project revision history, configurable requirements, cross-run comparison and a client-ready report are proposed work. Prototype the report manually before implementing those features. Defer MIL through HIL, licensing infrastructure and new equipment purchases until buyer evidence justifies them.

## Commercial experiment

Offer one retrospective pilot covering one machine, two recordings, three agreed checks and one report revision for CAD 750 fixed, with no production connection. Test CAD 2,400 per team per year for up to five authors and unrestricted PDF recipients as a separate renewal question. These are proposed tests, not established prices. Ask for a real approval step and document objections. Track engineering support time to identify bespoke consulting work.

Illustrative break-even at CAD 100 per recoverable hour and 12 packages per year is two saved hours per package before onboarding. With six hours of onboarding it becomes 2.5 hours. At four packages it becomes 7.5 hours including onboarding. Replace all assumptions with buyer data. Count time saved only where the buyer can recover it. Measure report preparation, corrections and reviewer time together.

## Gate to Phase B

Interview ten people at six or more independent firms, including three budget owners and two client reviewers. Count each firm once. Require four firms with a recent quantified problem, three willing to walk through permitted redacted artifacts, two agreeing to a timed comparison, and one authorized paid pilot or purchase order. In the comparisons target at least 30% less total effort with no missed failures or unsupported passes and reviewer acceptance of the format. Require evidence of positive annual value after onboarding.

If eligible customers cannot export signals, investigate another workflow before building adapters. If documentation dominates and traces rarely matter, test an exception and retest register instead. If savings are weak or no budget owner commits after two offers, pause development and revisit the segment. A paid project alone does not establish repeatable software demand.
