# Releasing to nuget.org

Releases are published by `.github/workflows/publish.yml` when a tag `v<version>` is pushed, for
example `v0.2.0` or `v0.2.0-beta.1`. The workflow first checks that the tag points to a commit on
`main` and that its version matches `VersionPrefix` in `src/Directory.Build.props`. Then it tests on
.NET 10 and .NET 11, packs all four packages with the version from the tag, runs the package smoke
test and pushes the packages and their symbol packages to nuget.org.

The build, tests and pack run in a job without access to the OIDC token, because they execute
third-party code (NuGet packages, MSBuild tasks). A second job in the `nuget` environment, which runs
no build code, downloads the packages and pushes them.

## One-time setup

The workflow uses [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing):
GitHub proves to nuget.org which workflow is running, and nuget.org hands out an API key that is
valid for one hour. No long-lived API key is stored in GitHub.

1. On nuget.org, open your user name > **Trusted Publishing** and add a policy:
   - Repository owner: `eleasar-b`
   - Repository: `splicer`
   - Workflow file: `publish.yml`
   - Environment: `nuget`
2. In GitHub, add the repository secret `NUGET_USER` with your nuget.org **user name** (profile
   name, not the e-mail address).
3. Under **Settings > Environments > nuget**, add yourself as a required reviewer and allow only
   tags matching `v*` to deploy. Every release then waits for your approval before anything is
   pushed. Strongly recommended: without it, anyone who can push a `v*` tag can publish.
4. Optional: reserve the ID prefix `EByte.` on nuget.org (contact support), so nobody else can
   publish packages that look like yours.

## Release

1. Make sure CI on `main` is green.
2. Tag and push:
   ```sh
   git tag v0.2.0
   git push origin v0.2.0
   ```
3. Watch the **Publish** workflow. nuget.org validates and indexes new packages, which can take a
   few minutes.

A version that is already on nuget.org is skipped. nuget.org never lets you replace or delete a
published version (you can only unlist it), so publish a new version to fix a mistake.

## Without publishing

Every CI run uploads the packed packages (version `<VersionPrefix>-ci.<run>`) as the `packages` artifact.
To try them locally, download the artifact and add its folder as a package source.
