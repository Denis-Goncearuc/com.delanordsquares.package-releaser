# Package Releaser

`com.delanordsquares.package-releaser` by Delanord Squares. Editor only.

Shares code between Unity projects. Each package has its own private GitHub repository holding its source, with
versioned releases (a `.unitypackage` per version, and a `vX.Y.Z` tag a UPM git URL can point at).
`Tools > Delanord Squares > Package Releaser`.

## Concepts
- **Package**: a folder with a UPM `package.json` (name `com.delanordsquares.<name>`, version
  `MAJOR.MINOR.PATCH`, description, dependencies). By convention packages live in `Assets/Plugins/DelanordSquares/<Name>/`.
  **Rules for writing packages: `PACKAGE-GUIDELINES.md`** (next to this README). They keep every package usable as a
  `.unitypackage`, a git URL or a git submodule: own asmdefs, `package.json`, `DelanordSquares.*` namespaces,
  no writes into the package folder.
- **Namespaces** start with `DelanordSquares.`. A top-level namespace such as `Editor` hides `UnityEditor.Editor` in
  every project that imports the package.
- **Home project**: the project that holds a package's source. Listed per project in
  `ProjectSettings/DelanordSquaresPackages.json` (the **Home** toggle). Only home packages can be released; Install
  never overwrites one. Edit a package only in its home project: in other projects it is replaced on every update.
- **Package repositories**: one private repo per package, named after the package id
  (`owner/com.delanordsquares.icon-assigner`), with the package folder as its root, so it also works as a UPM git URL
  or a git submodule. Marked with the GitHub topic `delanord-unity-package`, which is how the Releaser finds them.
  Created by the first Push or Release. The home project keeps the source in its own folder; a working clone per
  package lives in `Library/DelanordSquares/Repos/` (`Tools > Delanord Squares > Open Package Clones Folder`).
- **Push vs Release**: **Push** commits the package folder to its repo and pushes it, with a message and no version
  change: use it for every fix. **Release** is the deliberate step: bump, changelog entry, push, tag `vX.Y.Z`, and a
  GitHub release with `com.delanordsquares.<name>-X.Y.Z.unitypackage` and its `package.json`.
- **Legacy shared repository** (`owner/repo`, set in the window, saved per machine; its owner is also the owner of
  the package repos): where releases went before 0.6 (tags `<name>/vX.Y.Z`). Still read for old releases, and every
  release is copied there so projects on Package Releaser 0.5 or older keep updating. Drop it once none are left.
- **Project data stays outside the package folder** (config assets, generated files): an update deletes the folder
  before importing, so files removed in a new version don't linger. GUIDs come back with the import, so references
  to the package's scripts and assets survive.

## Setup (once per machine)
1. Install the GitHub CLI and sign in (it holds the credentials; this tool stores no token):
   `winget install GitHub.cli`, then `gh auth login`. Restart Unity if gh was installed while it was open (or set
   the gh path; it is also looked for in Program Files).
2. Open the window and set **GitHub repository** (`owner/repo`: the owner of the package repos, and the legacy
   shared repo). git must be installed too; gh supplies its GitHub sign-in.

## Window
- Packages are found in `Assets/`, as **embedded** in `Packages/` (git submodules or local folders), and as **git URL**
  installs of the Package Manager (see below).
  Embedded packages are listed only: git versions them, so the Releaser never exports or overwrites them.
- **In this project**: every package with its version, home/installed badge and the latest version on GitHub.
  - Home packages: write a message and **Push** to send the source to the package's repo without a new version.
    Pick **Bump** (Patch/Minor/Major/None), write **Notes** (one change per line), **Release**.
    That bumps the version in `package.json`, adds the entry to `CHANGELOG.md`, exports, pushes the source, tags it
    `vX.Y.Z` and publishes the GitHub release.
    If publishing fails, the version and changelog are put back. **Export only** writes the `.unitypackage` to
    `Library/DelanordSquares/Packages/` without publishing.
  - Installed packages: **Update to X** when GitHub has a newer version.
- **On GitHub, not in this project**: pick a version and **Install**. Missing or too-old dependencies are installed first;
  Unity packages a package needs (`com.unity.*`) are added to `Packages/manifest.json` and resolved.
- Install and Update first delete copies of the package's files that sit elsewhere in the project (same GUID,
  e.g. scripts copied by hand before the package existed), so every file lands inside the package and its assembly.
- **New package**: creates `Assets/Plugins/DelanordSquares/<Name>/` with `package.json` (0.1.0), an Editor asmdef, README, CHANGELOG and an
  `Editor/` folder, marked as home.

## Code / Claude
Everything the window does is a static method on `DelanordSquares.Packages.PackageReleaser`, returning a
summary string and throwing with a readable message on errors. Claude calls them through the Unity CLI:

```bash
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Status();'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Push("icon-assigner", "Fix tint preview");'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Release("icon-assigner", "minor", "Add tint preview");'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Install("icon-assigner");'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.InstallGit("icon-assigner");'   # by git URL, latest tag
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Create("my-tool", "My Tool", "What it does");'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Export("icon-assigner");'
```

`UpdateAll()` updates every installed package that has a newer release.

**Agent skill**: `AGENT-SKILL.md` tells an AI agent how to package a system and release it through this API, and
links to `PACKAGE-GUIDELINES.md` for the rules. On import the Package Releaser copies it to
`.claude/skills/delanord-packages/SKILL.md` at the project root when the project has none, and refreshes a copy it
installed earlier whenever the package's text changes. Delete the "Installed by the Package Releaser" line in the copy
to keep your own edits. `Tools > Delanord Squares > Install Agent Skill` installs it again by hand.

## Files
- `PackageReleaser.cs`: the workflow (find, create, export, release, list, install/update with dependencies, status).
- `PackageManifest.cs`: reads `package.json` (and `package-info.json` of copies installed from the 0.x/1.0.0 releases), writes its version. `SemVer.cs`: versions and bumps.
- `PackageRepository.cs`: the per-package repositories: create, mirror the folder into a clone, commit, push, tag.
- `GitHubCli.cs`: finds and runs `gh` (and runs other programs, e.g. git). `PackageReleaserSettings.cs`: repository (EditorPrefs) and home packages.
- `PackageReleaserWindow.cs`: the UI Toolkit window.
- `AgentSkillInstaller.cs`: installs `AGENT-SKILL.md` as a Claude Code skill.

## Git URL installs
A package can also be installed by the Package Manager from its repo instead of as a `.unitypackage`: read-only, in
`Library/PackageCache`, nothing of it in `Assets/`. **Install (git URL)** on the GitHub card (or `InstallGit(name,
version)`) writes `"com.delanordsquares.<name>": "https://github.com/<owner>/com.delanordsquares.<name>.git#vX.Y.Z"`
into `Packages/manifest.json` and resolves.
- Pinned to a release tag, so only versions released on the package's own repo (0.6 and later) can be installed this way.
- **Switch to git URL** on an installed `.unitypackage` copy removes the copy and installs the git URL; GUIDs are the
  same, so references survive.
- Delanord dependencies are installed by git URL too (the Package Manager can't resolve them); `com.unity.*`
  dependencies are resolved by the Package Manager itself.
- Git installs show a **git URL** badge. Install, Update and Update all keep them on git: they change the `#vX.Y.Z`.
- To edit a package, edit it in its home project, never in `Library/PackageCache`.
- The repos are private: the Package Manager uses the machine's git, which needs GitHub access (Git for Windows'
  Credential Manager, or `gh auth setup-git`).

## Bootstrapping a new project
Download `package-releaser` from the repository's Releases page (or copy the `.unitypackage`) and import it once by
hand; after that, install everything else from the window.
