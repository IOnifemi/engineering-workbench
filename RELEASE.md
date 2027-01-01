# Release procedure

Build and run tests with test.cmd in a clean checkout. The default package.cmd rebuilds and publishes local evaluation ZIPs only. It accepts unsigned builds. Distribute neither as a signed release.

For a controlled release, set Version.cs, run test.cmd and sign both bin executables through the approved publisher process with timestamping. Keep private keys outside the repository. Run the already compiled test executables again without rebuilding. Then run the following in Windows PowerShell with the approved certificate thumbprint set in the environment.

    .\PackageRelease.ps1 -RequireSigned -PublisherThumbprint $env:WORKBENCH_PUBLISHER_THUMBPRINT

Do not run package.cmd after signing because it rebuilds both binaries. The strict path checks both Windows signature statuses, publisher certificate thumbprints, timestamps, version agreement, direct framework references and staged executable hashes. Use a fresh output directory and distribute only the results of a successful strict run. Publish checksums via a separately trusted channel. Verify the extracted binaries on a clean standard-user machine. Signed-path success remains unqualified until a publisher identity is available.

## GitHub Actions

Run GetPython.ps1 once in a clean source checkout before packaging. Run VerifyRelease.ps1 after package.cmd to verify the extracted binaries, runtime inventory, checksum files and NumPy import.

Windows validation runs on pull requests to main, pushes to main, version tags and manual dispatch. Each run uses a fresh hosted Windows machine. The required check is named **Windows build and tests**. Pull requests validate packages without uploading them. Other successful runs retain the two ZIPs and checksum files as a GitHub Actions artifact for 14 days. Download the artifact from the run summary and extract it before selecting an edition.

For a versioned evaluation build, tag the reviewed main commit with v followed by the exact informational version in Version.cs. A mismatched tag fails validation. These artifacts are unsigned. The workflow does not publish a GitHub Release or use signing credentials. Follow the controlled release procedure above for distribution.
