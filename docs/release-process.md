# Release process: branching, tags and cutting a release

## What this document is

This document describes how releases are cut and versioned in this repository. It covers the branching model (GitHub Flow on `main`), how release branches are created and maintained for patch releases, how versions and tags are assigned, and the steps to cut a release. Read [docs/versioning.md](versioning.md) for the versioning policy and breaking change rules, and [`docs/task-run.md`](https://github.com/DigitalAbsurd/TabletopCardEngine/blob/main/docs/task-run.md) for how a single change reaches `main`.

## Branching: GitHub Flow on `main`

- `main` is the only long-lived branch and is always releasable. No develop branch and no long-lived feature branches.
- Every change is a short-lived branch created from `main`, named as described in [`docs/task-run.md`](https://github.com/DigitalAbsurd/TabletopCardEngine/blob/main/docs/task-run.md#git-and-pull-request-protocol) (Git and pull request protocol section).
- Changes are merged back to `main` by squash through a pull request. The pull request title becomes the commit message on `main`.

## Release branches

- `release/X.Y` is created only when a fix is needed for an already released minor `X.Y` after `main` has moved on to `X.(Y+1)` or later. It is created from the latest `vX.Y.Z` tag.
- The fix lands on `main` first, then it is cherry-picked onto `release/X.Y` using `git cherry-pick -x`.
- The patch is tagged `vX.Y.(Z+1)` on that branch.
- A release branch is never merged back to `main`.
- It is deleted once that minor is no longer supported, as documented in `docs/support-policy.md`.

## Tags and versions

- Tags are annotated and start with `v`: `v1.0.0-preview.1`, `v1.0.0-rc.1`, `v1.0.0`.
- **Tags must be signed with an SSH key** from a YubiKey using `git tag -s vX.Y.Z -m "vX.Y.Z"`. The command prompts for a PIN and a touch. See [ADR-0010](adr/0010-release-signing.md) for the signing policy and [Signing a release tag](#signing-a-release-tag) below.
- A tag is never moved or reused. A bad release gets a new tag. There are two exceptions, both before the public launch. The deletion of the trial `v1.0.0-preview.1` and `.2` tags is recorded in [ADR-0008](adr/0008-harmonize-the-public-api.md). The first signed `v1.0.0-preview.1` tag (on `bb95c4b`) was deleted and the tag was signed again on a later commit, because its release run failed in the `build` job on a Linux-only defect ([#485](https://github.com/DigitalAbsurd/TabletopCardEngine/issues/485)) before any release, package or image existed; that decision was the maintainer's, in [#460](https://github.com/DigitalAbsurd/TabletopCardEngine/issues/460).
- The ladder for 1.0 is `preview.N`, then `rc.N`, then the stable `1.0.0`.
- A tag on a commit is what gives every package and image that version through MinVer, as documented in [`docs/task-run.md`](https://github.com/DigitalAbsurd/TabletopCardEngine/blob/main/docs/task-run.md#engine-facts) (fact 30).

## Cutting a release

1. `main` is green on the four local gates (`dotnet build`, `dotnet format --verify-no-changes`, `dotnet test`, `dotnet pack`), plus the browser gate and the provider matrix.
2. Update `CHANGELOG.md` in a pull request titled `chore(release): vX.Y.Z[-pre]` (the command is in [Changelog](#changelog)).
3. Once it is merged, tag that merge commit with a signed tag (see [Signing a release tag](#signing-a-release-tag) for how to sign): `git tag -s vX.Y.Z -m "vX.Y.Z"` and `git push origin vX.Y.Z`.
4. The release workflow does the rest, as described in [The release workflow](#the-release-workflow). After publishing, announce the release: see [Announcing a release](#announcing-a-release).

## Signing a release tag

Every release tag is signed with the maintainer's SSH key from a YubiKey (`ed25519-sk`). The CI verifies the signature against the keys in `.github/allowed_signers` on `main` (see [ADR-0010](adr/0010-release-signing.md) for the signing policy and the list of allowed keys).

To sign a release tag with the primary key:

```bash
git tag -s vX.Y.Z -m "vX.Y.Z"
```

The command prompts for the YubiKey PIN and a touch. If the tag has already been created but is unsigned or was signed with the wrong key, delete it and create it again:

```bash
git tag -d vX.Y.Z
git tag -s vX.Y.Z -m "vX.Y.Z"
```

To sign with the backup key, pass the path to its public key file as `user.signingkey`:

```bash
git -c user.signingkey=~/.ssh/id_tce_release_backup.pub tag -s vX.Y.Z -m "vX.Y.Z"
```

With `gpg.format=ssh`, `user.signingkey` is a path to a key file, not a key ID. A fingerprint (`SHA256:...`) fails with `Couldn't load public key`, and a literal `key::sk-ssh-ed25519 ...` makes `ssh-keygen` look for the key in an SSH agent, which fails with `Couldn't get agent socket` when no agent runs. The key handle file `~/.ssh/id_tce_release_backup` (no extension) must sit next to the `.pub` file: `ssh-keygen` reads it to find the credential on the YubiKey, so keep a copy of it with the backup YubiKey.

A failed tag verification in CI (the tag is unsigned, lightweight, or signed by a key not in `.github/allowed_signers`) is fatal and not overridable. The fix is a new signed tag for the next version, never a re-signed or moved tag.

## The release workflow

- A pushed `v*` tag runs `.github/workflows/release.yml`, the only workflow a tag triggers. Its first job is `verify-tag`, which checks that the tag is signed by an allowed key (see [Signing a release tag](#signing-a-release-tag)). Every other job depends on it. The verification jobs are `build` (the gates, the browser gate, and `eng/verify-packages.sh` on the packed output: one `.nupkg` per project of `TabletopCardEngine.Packages.slnf`, each ending in the tag's version), `providers` (PostgreSQL and SQL Server) and `docker` (the three images, built and not pushed).
- It then calls four reusable workflows, passing the tag as the input `tag`. Each publish stage creates a build provenance attestation for its artifacts (see [Verifying releases](verifying-releases.md)):

| Stage | Workflow | Waits for | Runs | Attestations |
|---|---|---|---|---|
| `create-release` | `create-release.yml` | `build`, `providers`, `docker` | every tag | none |
| `deploy-demo` | `deploy-demo.yml` | `build`, `providers` | a tag without `-` only (from `release.yml`); by hand also a `demo-YYYY.MM.N` tag (see [Deploying the demo between releases](#deploying-the-demo-between-releases)) | none |
| `publish-nuget` | `publish-nuget.yml` | `create-release` | only when `TCE_PUBLISH` is `enabled` (see [Publishing](#publishing)) | `.nupkg`, `.snupkg`, and extracted DLLs |
| `publish-docker` | `publish-docker.yml` | `create-release` | only when `TCE_PUBLISH` is `enabled` | pushed image digests |

- `create-release.yml` writes the notes with `git-cliff --latest` and creates the GitHub Release with them. The release carries **no packages**: no `.nupkg`, `.snupkg` or image is attached, and `publish-nuget.yml` packs from the tag itself. If the release already exists, the workflow fails with an error; deleting it is the maintainer's decision.
- A tag that contains `-` (`v1.0.0-preview.1`, `v1.0.0-rc.1`) makes a pre-release.
- Each of the four workflows checks out `refs/tags/<tag>` with full history, because MinVer reads the version from the tag at `HEAD`, and rejects a `tag` that is not `vX.Y.Z` or `vX.Y.Z-suffix` (`deploy-demo.yml` also accepts `demo-YYYY.MM.N`) or does not exist.
- A failure in `build`, `providers` or `docker` leaves no release. The fix is a new tag, never a moved one.

### Re-running one stage

A tag is never moved. When one stage fails after the others succeeded (the GitHub Release exists but the demo deploy failed, say, or nuget.org rejected a push), re-run that stage alone for the existing tag:

```bash
gh workflow run create-release.yml -f tag=v1.0.0-preview.1
gh workflow run deploy-demo.yml -f tag=v1.0.0
gh workflow run publish-nuget.yml -f tag=v1.0.0-preview.1
gh workflow run publish-docker.yml -f tag=v1.0.0-preview.1
```

The tag comes from the input, never from the branch the dispatch runs on. A manual run does not repeat the verification jobs of `release.yml`, so run a stage by hand only for a tag whose release run got past them.

### Deploying the demo between releases

When the demo changed and the change should go live before the next release, deploy it from a **demo tag** instead of a release tag. A `v*` tag would publish packages and images, which a demo-only change must not do.

```bash
git tag -s demo-2026.11.1 -m "Demo 2026.11.1" <commit on main>
git push origin demo-2026.11.1
gh workflow run deploy-demo.yml -f tag=demo-2026.11.1
```

- The name is `demo-YYYY.MM.N`: the year, the two-digit month and a counter within the month. `deploy-demo.yml` rejects any other name, a branch name and a SHA.
- The tag is annotated and signed on the YubiKey like a release tag, and `deploy-demo.yml` runs the same signature check (`eng/verify-tag.sh`; see [Signing a release tag](#signing-a-release-tag)). It is never moved or re-signed: a bad deploy gets the next number.
- Pushing the tag runs nothing, because `release.yml` triggers on `v*` only. The deploy is the manual dispatch. MinVer reads only `v` tags, so the demo's version is unchanged and its header badge shows the commit.
- The next stable release deploys the demo again anyway.
- The tag ruleset of the repository must protect `demo-*` the way it protects `v*` (a manual step by the maintainer).

### Publishing

`publish-nuget.yml` packs from the tag, checks the output with `eng/verify-packages.sh`, and pushes to nuget.org using NuGet Trusted Publishing. Trusted Publishing uses OIDC (OpenID Connect) to exchange the job's identity token for a short-lived NuGet API key, which is returned by the `NuGet/login@v1` action in the `NUGET_API_KEY` output — no long-lived API key is stored as a secret. The workflow runs only when the repository variable `TCE_PUBLISH` is `enabled`. To enable it:

1. Register `publish-nuget.yml` as a trusted publisher on nuget.org for the account `digitalabsurd`.
2. Register `release.yml` as a separate trusted publisher (the OIDC token names the top-level workflow that started the run, so `release.yml` and `publish-nuget.yml` need separate policies).
3. Set the repository variable `TCE_PUBLISH` to `enabled`.

The `--skip-duplicate` flag in the push command allows a re-run after a partial failure to push only what is missing without failing on already-uploaded packages.

`publish-docker.yml` will push the three images (sqlite, postgres, mssql) to the Docker Hub repository `digitalabsurd/tabletopcardengine` with the `DOCKERHUB_USERNAME` and `DOCKERHUB_TOKEN` secrets, which are already set.

## Announcing a release

A release is announced to the community after it is published to nuget.org and Docker Hub.

- **When:** announce only **stable** releases (without `-` in the version), after the `Release` run is green and the packages and images are visible on nuget.org and Docker Hub. Pre-releases are not announced.
- **Where:** create a post in GitHub Discussions → **Announcements**, titled `TabletopCardEngine X.Y.Z`.
- **Format:** the post has three parts:
  1. Two or three sentences on what the release is for (e.g., "X.Y.Z adds support for...", "This release fixes...", "A maintenance release that...").
  2. A short bulleted list of highlights, with each item linking to the relevant section of the GitHub Release notes at `https://github.com/DigitalAbsurd/TabletopCardEngine/releases/tag/vX.Y.Z`.
  3. An *Upgrading* line, if the release includes a migration: "See [Upgrading](https://tabletopcardengine.readthedocs.io/en/stable/migrations/#upgrading-the-package) for migration steps."
- **Close with:** an invitation to questions, ideas and sharing: "Questions? Ideas? Show and tell? Join the conversation in [Ideas](https://github.com/DigitalAbsurd/TabletopCardEngine/discussions/categories/ideas) and [Q&A](https://github.com/DigitalAbsurd/TabletopCardEngine/discussions/categories/q-a)."
- **Then:** link the Discussions post from the maintainer's social accounts (Twitter, Reddit, etc.), so replies collect in one place rather than scattered across platforms. A release goes to the channels used at launch only when it adds a user-visible feature, and never more often than the channel's rules allow.

Do not add a workflow step that posts automatically. Announcements are written by a person; an automated post that repeats the changelog is what this section exists to avoid.

## Changelog

- `CHANGELOG.md` is generated by [git-cliff](https://git-cliff.org) from the commit history, configured in `cliff.toml`. Never edit it by hand: if an entry reads badly, fix `cliff.toml` (or the commit subject, for the future).
- `npx --yes git-cliff@2.14.2 -o CHANGELOG.md` regenerates it. Untagged commits are filed under `## [Unreleased]`.
- `npx --yes git-cliff@2.14.2 --tag vX.Y.Z -o CHANGELOG.md` is the release-preparation command: it files the unreleased commits under the new version.
- `npx --yes git-cliff@2.14.2 --latest --strip all` prints the notes of the latest release, which is what `create-release.yml` uses.
- The tool is always run through `npx` with the version pinned. It is not a NuGet package, so it has no row in `THIRD-PARTY-NOTICES.md`.
- Conventional Commits are grouped by type; a breaking change (`!` or a `BREAKING CHANGE` footer) goes under **Breaking changes**. The prose verbs in `cliff.toml` (`Add`, `Fix`, `Document`, ...) exist for the history from before Conventional Commits became mandatory only. Do not set `filter_unconventional = true`: it would drop that history.

## Protecting `main`

Two repository rulesets, both enforced (`active`) and with no bypass list, stop history from being rewritten ([#464](https://github.com/DigitalAbsurd/TabletopCardEngine/issues/464)):

| Ruleset | Target | Rules |
|---|---|---|
| `protect-main` | the default branch (`main`) | Restrict deletions, Block force pushes |
| `protect-release-tags` | tags matching `v*` | Restrict deletions, Restrict updates, Block force pushes |

Nothing else is required. CI does not run on pull requests (all gates run locally), so the rulesets require no status checks, and they require no pull request or review either: the task runner (`run-next-task.ps1`) merges to `main` with the maintainer's credentials, and such a rule would block it. A new `v*` tag can still be created; once pushed it can be neither moved nor deleted, which is what [Tags and versions](#tags-and-versions) promises. Deleting and re-creating a tag locally before it is pushed, as in [Signing a release tag](#signing-a-release-tag), is unaffected.

`gh api repos/DigitalAbsurd/TabletopCardEngine/rulesets` lists them.
