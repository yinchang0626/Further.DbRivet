# Releases

`common.props` is the version authority for both packages. The git tag must be
`v<Version>`. Never move a published tag or reuse its version for different code.

## One-time setup

- NuGet.org: sign in as the package owner and configure Trusted Publishing for
  owner `yinchang0626`, repository `Further.DbRivet`, workflow `release.yml`,
  environment `release`. Limit publishing to `Further.DbRivet` and
  `Further.DbRivet.Contracts`.
- GitHub: set repository variable `NUGET_USER` to the actual NuGet.org username.
  The GitHub and NuGet.org usernames do not need to match.
- After the first GitHub Packages publish, check that both packages are public.
  A public repository does not guarantee public package visibility. GitHub NuGet
  downloads still require authentication; prefer NuGet.org for consumers.

## Publish

1. Update `common.props` in a reviewed PR. CI restores only public dependencies,
   builds, runs module and PostgreSQL integration tests, and validates the two
   packages including source commit, license and dependency versions.
2. After merging and passing CI, create and push `v<Version>` on that commit.
3. Release reuses CI to build once. Both registry jobs download the same immutable
   workflow artifact and verify SHA-256 checksums before publishing.
4. If one registry fails, rerun only the failed job from that workflow run so it
   uses the original artifacts. Do not rebuild the same version with different code.
   Artifacts are retained for 30 days; retain release binaries separately when
   longer recovery is necessary. A duplicate version may only be skipped when
   it belongs to the same release. Investigate an unexpected existing version.
5. Confirm both package versions are available on NuGet.org before updating any
   consumer. NuGet.org indexing can lag behind a successful push.

## Consumers with a source submodule

Use fixed NuGet versions for normal builds. Pin the optional source submodule to
the same commit as the release tag and the `.nuspec` repository commit. Update
both pins in one consumer PR; do not point the submodule at a moving branch.
Open this repository's solution separately for source development.

Do not remove released packages needed by historical consumer commits. Clean up
temporary CI artifacts instead of breaking reproducible restores.
