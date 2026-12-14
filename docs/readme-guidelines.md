# README guidelines

How the top-level `README.md` of this repository is written and kept up to date. The rules come from
a survey of well-maintained open-source projects (December 2026); the projects that show a rule
best are named next to it so you can look at a real example.

## What the README is for

The README is the landing page. A visitor decides within a few seconds whether the project solves
their problem, and within a minute whether it is easy to try. Everything else (concepts in depth,
every option, the repository layout) belongs in `docs/`, `CONTRIBUTING.md` or the changelog, and
the README links to it.

A good README answers five questions, in this order:

1. **What is it?** One sentence. (Humanizer, Serilog, Refit)
2. **Why would I use it?** What it does that the alternatives do not. (uv, tokio, FastAPI)
3. **How do I try it?** Install command and a short, complete example. (Humanizer, MediatR, Spectre.Console)
4. **Where do I learn more?** Links to the documentation, samples and changelog. (tokio, ripgrep)
5. **Can I use it?** Status, platform, license, security notes. (DotNetCorePlugins, ripgrep)

## Structure

Use this order of sections. Leave a section out rather than fill it with little content.

| Section | Contents |
|---|---|
| Title and badges | Project name as the only `#` heading, then one row of badges |
| Tagline | One sentence that says what the project is, in plain words |
| Pitch | Two or three sentences: the problem, and what makes this project different |
| Highlights | Four to seven bullets, each starting with a **bold** key phrase |
| Status | One alert block if the project is pre-1.0, deprecated or has a notable constraint |
| Quick start | Install, a minimal complete example, and the expected result |
| Packages | A table when there is more than one package: name, version badge, purpose |
| Features | Short sections, one per main feature, each with a few lines of code and a link to its docs |
| Documentation | A table of links into `docs/` |
| Samples | What they show and the command to run them |
| Security | Trust model and how to report vulnerabilities |
| Contributing | One paragraph and a link to `CONTRIBUTING.md` |
| License | One line with a link |

Projects that follow this shape closely: Humanizer, tokio, uv, Refit. Projects whose README has
grown into the full manual (Bogus with 1,250 lines, ripgrep with 540) show why the depth should
move to `docs/`.

## Badges

- **Few and useful.** Three to five badges, in one row, directly under the title. Every badge must
  answer a question a user has: does it build, what is the current version, does it run on my
  platform, may I use it. Leave out vanity badges (stars, followers, social links).
- **Order:** build status, package version, platform, license. (Refit, tokio, Humanizer)
- **One style** for all badges: [shields.io](https://shields.io) with the same `style` and `logo`
  settings, plus the native GitHub Actions badge for CI.
- **Every badge links** to what it reports: the CI badge to the workflow, the NuGet badge to the
  package page, the license badge to `LICENSE`.
- **Per-package version badges** go into the packages table, not the header. (Polly, Serilog)
- Use reference-style links (`[nuget-badge]: ...` at the end of the block or file) when the badge
  URLs are long, so the source stays readable. (tokio, DotNetCorePlugins)

## Wording

- **Lead with the benefit, then the mechanism.** "Load plug-ins at run time and unload them
  completely" before "collectible `AssemblyLoadContext`".
- **Plain, precise and concrete.** No marketing superlatives ("blazing fast", "revolutionary")
  unless a benchmark backs them. Say what happens, with numbers or names where possible.
- **Short paragraphs** (one to three sentences) and lists for anything that can be enumerated.
- **Second person and present tense:** "you load a plug-in", "Splicer checks the version".
- **Name the limits honestly.** A short "not a sandbox" or "not supported yet" earns more trust
  than silence. (ripgrep's "Why shouldn't I use ripgrep?", DotNetCorePlugins' version note)
- **Consistent terms.** Use the project's glossary: here *plug-in* (with hyphen), *host*,
  *contract*, *contract package*, *key*, *id*, *unload*.
- Use GitHub alerts (`> [!NOTE]`, `> [!IMPORTANT]`, `> [!CAUTION]`) sparingly: at most one or two
  per README, for the status and for security. (Polly, Spectre.Console)
- Use English throughout, like everything else in this repository.

## Code examples

- **Copy, paste, run.** The quick start must work as printed against the current release: real
  package names, real version numbers, all `using` directives, no `...` inside the code that must
  run. Mark omissions with a comment (`// your services`), never with prose around the block.
- **Show the whole loop once.** For Splicer: a contract, a plug-in, a host that loads, calls and
  unloads it. Each block is small; together they form a working program. (Humanizer, MediatR)
- **Show the result.** Add the expected output as a comment or a short output block. (Humanizer)
- **Language tags on every block:** `csharp`, `xml`, `sh` (or `console`).
- **Short blocks.** Up to about 25 lines per block in the quick start, up to about 10 per feature section.
  Longer examples go into `samples/` and are linked.
- **Follow the repository's own conventions** in examples (variable names after the type, block
  bodies), so that the README does not teach a different style than the code.
- **Keep versions in sync.** Every version number in the README (for example
  `EByte.Splicer.Sdk/0.6.0`) is updated in the release commit, together with `CHANGELOG.md`.

## Layout and formatting

- One `#` heading (the title), `##` for sections, `###` only when a section really needs
  subsections. Sentence case in headings.
- Tables for lists of packages, documents and samples; bullets for features.
- No HTML except where Markdown cannot do it (centering a header block, a `<picture>` for a logo
  with dark mode support). The README must also read well as plain text on nuget.org, in an IDE
  and in a terminal.
- Wrap lines at about 100 characters in the source, like the rest of the docs.
- Relative links to files in the repository (`docs/concepts.md`), absolute links only to external
  sites.
- A logo is welcome once there is one: put it above the title, with a dark-mode variant. (Vite, uv)

## Maintenance

- **Length:** aim for 150 to 300 lines, of which a complete quick start may take a third. When a section grows past a screen, move the details to
  `docs/` and keep a summary with a link.
- **Release checklist:** update version numbers, check that the quick start still runs, check that
  all links resolve.
- **Anchors are API.** Other documents link to README headings (`README.md#quick-start`). When you
  rename a heading, search the repository for links to it.
