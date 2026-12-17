# Package Releaser

`com.delanordsquares.package-releaser` by Delanord Squares. Editor only.

Shares code between Unity projects. Each package has its own private GitHub repository; every release puts the
package's source there and publishes a `.unitypackage`. Another project installs a release in one of two ways:
**.unitypackage** or **git URL**. `Tools > Delanord Squares > Package Releaser`.

## How it works
- **Package**: a folder with a UPM `package.json` (name `com.delanordsquares.<name>`, version
  `MAJOR.MINOR.PATCH`, description, dependencies), in `Assets/Plugins/DelanordSquares/<Name>/`.
  **Rules for writing packages: `PACKAGE-GUIDELINES.md`** (next to this README).
- **Home project**: the project that holds a package's source (the **Home** toggle, saved in
  `ProjectSettings/DelanordSquaresPackages.json`). Edit and release a package only there; your game repo versions the
  source as usual. Install never overwrites a home package.
- **Package repository**: `<account>/com.delanordsquares.<name>`, created private on the first release (make it public
  on GitHub when it is ready to share: then installing it needs no GitHub account), marked with
  the GitHub topic `delanord-unity-package` (that is how the Releaser finds it). Its root is the package folder.
- **Release** (home project): bump the version, write notes. The Releaser updates `package.json` and `CHANGELOG.md`,
  exports the `.unitypackage`, uploads the package folder to the repository as one commit (through the GitHub API;
  no git and no local clone needed), and creates the GitHub release `vX.Y.Z` on that commit with the `.unitypackage`
  and `package.json` attached. If something fails, the version and changelog are put back. One release = one commit.

## Installing in another project: two methods
On a package under **On GitHub, not in this project**, pick the version and the method, then **Install**
(code: `Install(name, version, "unitypackage" | "git")`).

| | **.unitypackage** | **git URL** |
|---|---|---|
| What happens | The release's `.unitypackage` is imported | `"com.delanordsquares.<name>": "https://github.com/<account>/com.delanordsquares.<name>.git#vX.Y.Z"` is added to `Packages/manifest.json`; the Package Manager installs it |
| Where it lives | `Assets/Plugins/DelanordSquares/<Name>/` | `Library/PackageCache` (read-only) |
| Needs | gh signed in, to install or update; nothing after that | git on the machine. Private repo: GitHub access on every machine that opens the project (Git for Windows' Credential Manager or `gh auth setup-git`). Public repo: nothing else |

- **Update** / **Update all** keep each package's method: the `.unitypackage` copy is replaced (folder deleted first,
  GUIDs come back so references survive), the git URL's `#vX.Y.Z` is moved.
- To change method, remove the package first (delete the folder, or Remove in the Package Manager), then install it the
  other way. GUIDs are the same either way.
- Dependencies on other Delanord packages are installed first with the same method; `com.unity.*` dependencies are
  added to `Packages/manifest.json` (or, for git installs, resolved by the Package Manager).
- A `.unitypackage` install first deletes copies of the package's files that sit elsewhere in the project (same GUID,
  e.g. scripts copied by hand), so every file lands inside the package and its assembly.
- Never edit an installed package: it is replaced on every update.

## Setup (once per machine)
1. Install the GitHub CLI and sign in (it holds the credentials; this tool stores no token):
   `winget install GitHub.cli`, then `gh auth login`. Restart Unity if gh was installed while it was open.
2. Open the window and set **GitHub account** (the owner of the package repositories).

## Window
- **In this project**: every package with its version, a badge (home, installed, git URL, or embedded = a folder or git
  submodule in `Packages/`, left to git) and the latest version on GitHub.
  - Home packages: **Bump** (Patch/Minor/Major/None), **Notes** (one change per line), **Release**. **Export only**
    writes the `.unitypackage` to `Library/DelanordSquares/Packages/` without publishing.
  - Installed packages: **Update to X** when GitHub has a newer version. **Update all** updates every one.
- **On GitHub, not in this project**: version, method, **Install**.
- **New package**: creates `Assets/Plugins/DelanordSquares/<Name>/` with `package.json` (0.1.0), an Editor asmdef,
  README, CHANGELOG and an `Editor/` folder, marked as home.

## Code / Claude
Everything the window does is a static method on `DelanordSquares.Packages.PackageReleaser`, returning a
summary string and throwing with a readable message on errors. Claude calls them through the Unity CLI:

```bash
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Status();'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Release("icon-assigner", "minor", "Add tint preview");'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Install("icon-assigner");'                 # .unitypackage, latest
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Install("icon-assigner", null, "git");'    # git URL, latest
unity command eval 'return DelanordSquares.Packages.PackageReleaser.UpdateAll();'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Create("my-tool", "My Tool", "What it does");'
unity command eval 'return DelanordSquares.Packages.PackageReleaser.Export("icon-assigner");'
```

**Agent skill**: `AGENT-SKILL.md` tells an AI agent how to package a system and release it through this API, and
links to `PACKAGE-GUIDELINES.md` for the rules. On import the Package Releaser copies it to
`.claude/skills/delanord-packages/SKILL.md` at the project root when the project has none, and refreshes a copy it
installed earlier whenever the package's text changes. Delete the "Installed by the Package Releaser" line in the copy
to keep your own edits. `Tools > Delanord Squares > Install Agent Skill` installs it again by hand.

## Files
- `PackageReleaser.cs`: the workflow (find, create, export, release, list, install/update with dependencies, status).
- `PackageRepository.cs`: the package repositories: create, upload the source as one commit through the GitHub API.
- `PackageManifest.cs`: reads `package.json` (and `package-info.json` of very old copies), writes its version. `SemVer.cs`: versions and bumps.
- `GitHubCli.cs`: finds and runs `gh`. `PackageReleaserSettings.cs`: GitHub account (EditorPrefs) and home packages.
- `PackageReleaserWindow.cs`: the UI Toolkit window.
- `AgentSkillInstaller.cs`: installs `AGENT-SKILL.md` as a Claude Code skill.

## Bootstrapping a new project
Either add `"com.delanordsquares.package-releaser": "https://github.com/<account>/com.delanordsquares.package-releaser.git#vX.Y.Z"`
to `Packages/manifest.json`, or download its `.unitypackage` from that repository's Releases page and import it.
After that, install everything else from the window.
