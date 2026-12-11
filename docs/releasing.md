# Releasing to nuget.org

Releases are published by `.github/workflows/publish.yml` when a tag `v<version>` is pushed, for
example `v0.1.0` or `v0.2.0-beta.1`. The workflow tests on .NET 10 and .NET 11, packs all three
packages with the version from the tag, runs the package smoke test and pushes the packages and
their symbol packages to nuget.org.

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
3. Optional: under **Settings > Environments > nuget**, add yourself as a required reviewer. Every
   release then waits for your approval before anything is pushed.
4. Optional: reserve the ID prefix `EByte.` on nuget.org (contact support), so nobody else can
   publish packages that look like yours.

## Release

1. Make sure CI on `main` is green.
2. Tag and push:
   ```sh
   git tag v0.1.0
   git push origin v0.1.0
   ```
3. Watch the **Publish** workflow. nuget.org validates and indexes new packages, which can take a
   few minutes.

A version that is already on nuget.org is skipped. nuget.org never lets you replace or delete a
published version (you can only unlist it), so publish a new version to fix a mistake.

## Without publishing

Every CI run uploads the packed packages (version `0.1.0-ci.<run>`) as the `packages` artifact.
To try them locally, download the artifact and add its folder as a package source.
