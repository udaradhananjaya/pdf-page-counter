# App versioning

- Bump the minor version for backward-compatible features. Bump the major version for breaking changes or a substantial redesign. Use patch releases for fixes without new features.
- Update the assembly version in `AppAppearance.cs` to `MAJOR.MINOR.PATCH.0`. The About dialog reads it from the assembly.
- When publishing a release, build the executable, tag the matching commit as `vMAJOR.MINOR.PATCH`, and attach the portable executable to the GitHub release.
