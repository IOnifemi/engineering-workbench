# Windows deployment pilot

This is an unsigned internal evaluation build. Use only an archive from a trusted source. Compare the SHA-256 of the downloaded ZIP with a separately trusted value before extracting it. A checksum bundled with a file is useful for detecting corruption but does not authenticate its publisher. Follow your organisation's software approval process.

## Choose a package

- Portable. Extract EngineeringWorkbench.zip to a writable local folder. Open Workbench.exe beside the examples directory. No installation is necessary.
- Per-user setup. Extract EngineeringWorkbench-Setup.zip completely. Close any running Workbench instance. Run Setup.exe as the intended Windows user and select the install action. Keep this extracted folder for maintenance and removal. The application runs locally without additional services.

## Updating and recovery

Keep project files, customer profiles and recordings in a separate data folder. Save changes and back up that folder before upgrading. Retain the previous trusted release. Run setup from a freshly extracted package. If installation fails, save the error text and check the existing app before retrying. The previous portable build is an alternative for compatible projects. Older builds may not understand later project formats. Preserve pre-upgrade copies.

## Acceptance before wider distribution

Test under a standard account on each supported Windows configuration. Verify shell shortcuts, a fresh start with sample data, project save and reopen, upgrade while the program is locked, interrupted installation, removal, and recovery with customer data intact. Confirm display scaling at 100% and 150%. Signing, enterprise deployment tooling and customer IT review remain open.

## Setup details

Setup installs Workbench.exe, the bundled Python and NumPy runtime with its licenses, and seven sample recordings under %LOCALAPPDATA%\Programs\EngineeringWorkbench. The Start menu shortcut is optional. To remove, reopen the extracted Setup.exe and select removal. Setup does not register an Apps & Features entry. Edited example files and unrelated project files are retained. A marker may remain when personal files are present.

The installer refuses linked or redirected installation paths. It does not compare release versions or offer automatic rollback. Check the selected release before updating. If an update is interrupted, close the app and rerun the same trusted installer. The portable ZIP remains available independently.
