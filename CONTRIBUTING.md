# Contributing

1. Update a clean clone of `main` and create a feature branch.
2. Make a focused change. Cover relevant regression cases with automated checks.
3. Restore locked dependencies, build and run tests locally. Launch the Windows app for user interface or audio changes.
4. Use synthetic data for screenshots and diagnostics. Review the diff, changed paths and dependency audit.
5. Update the documentation and CHANGELOG. Submit a pull request or prepare a reviewed commit. Let CI finish.
6. Set the version in `Directory.Build.props`, add release notes and retest the package. Update the lock files only as required by a dependency change.
7. Push an annotated `vMAJOR.MINOR.PATCH[-PRERELEASE]` tag. The release workflow repeats locked restore, tests and packaging before creating the release. Mark 0.x releases as previews.
8. Verify the published assets, download links and SHA-256 differences against the output of the release job. Run a fresh install and an upgrade while preserving a synthetic profile.

Use new patch releases to fix published stable versions. Preserve public history. Review license obligations whenever dependencies change.
