# Release procedure

Build and run tests with test.cmd in a clean checkout. The default package.cmd rebuilds and publishes local evaluation ZIPs only. It accepts unsigned builds. Distribute neither as a signed release.

For a controlled release, set Version.cs, run test.cmd and sign both bin executables through the approved publisher process with timestamping. Keep private keys outside the repository. Run the already compiled test executables again without rebuilding. Then run the following in Windows PowerShell with the approved certificate thumbprint set in the environment.

    .\PackageRelease.ps1 -RequireSigned -PublisherThumbprint $env:WORKBENCH_PUBLISHER_THUMBPRINT

Do not run package.cmd after signing because it rebuilds both binaries. The strict path checks both Windows signature statuses, publisher certificate thumbprints, timestamps, version agreement, direct framework references and staged executable hashes. Use a fresh output directory and distribute only the results of a successful strict run. Publish checksums via a separately trusted channel. Verify the extracted binaries on a clean standard-user machine. Signed-path success remains unqualified until a publisher identity is available.
