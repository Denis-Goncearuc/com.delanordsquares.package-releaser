---
name: delanord-packages
description: Delanord Squares shared Unity packages (Package Releaser). Use when the user wants to share code between projects, turn an existing system into a shared package, create a new shared package, release a new version of one (bump, changelog, GitHub release), install or update packages from GitHub, check package versions, or mentions Package Releaser, package.json, Assets/Plugins/DelanordSquares or com.delanordsquares.*.
---

<!-- Installed by the Package Releaser from its AGENT-SKILL.md and replaced when the package updates. Delete this line to keep your own edits. -->

# Delanord Squares packages

Shared code lives in `Assets/Plugins/DelanordSquares/<Name>/` folders with a UPM `package.json` and their own
asmdefs, released as versioned `.unitypackage` files on GitHub Releases. Full description: the Package Releaser's
`README.md`. Rules every package must follow: the Package Releaser's `PACKAGE-GUIDELINES.md` (read it before writing
or changing package code). Both sit in the Package Releaser folder (find it with `**/PackageReleaser/package.json`).

## Always go through the Package Releaser API
Don't hand-edit versions, tags or changelogs and don't run `gh release` yourself: call the same static methods the
window (`Tools > Delanord Squares > Package Releaser`) uses, through the Unity CLI from a POSIX shell (Bash), with the
Editor open and `unity status` = ready:

```bash
P=DelanordSquares.Packages.PackageReleaser
unity command eval "return $P.Status();"                                   # local + remote versions
unity command eval "return $P.Create(\"my-tool\", \"My Tool\", \"What it does\");"
unity command eval "return $P.Export(\"my-tool\");"                        # local .unitypackage, no publish
unity command eval "return $P.Push(\"my-tool\", \"Fix X\");"                # commit + push the source, no new version
unity command eval "return $P.Release(\"my-tool\", \"patch\", \"Fix X\nAdd Y\");"   # none|patch|minor|major
unity command eval "return $P.Install(\"my-tool\");"                       # latest; or Install(name, \"1.2.0\")
unity command eval "return $P.InstallGit(\"my-tool\");"                    # by git URL in Packages/manifest.json (read-only)
unity command eval "return $P.UpdateAll();"                                # every installed package with a newer release
```

Eval times out after 5 s on the main thread but keeps running: if it reports a timeout, wait for `unity status` =
ready and check the result (Status(), files, GitHub) before retrying. Never retry a Release blindly. For long
scripts use `unity command eval_file --file <path.cs>`.

## Turning an existing system into a package
1. Agree with the user on the package's name, what goes in, and what stays game code. A package never depends on
   game code: cut those references first (interfaces, events, settings passed in).
2. `Create(...)` makes `Assets/Plugins/DelanordSquares/<Name>/` with `package.json`, README, CHANGELOG and an Editor
   asmdef. Add a runtime asmdef if there is runtime code.
3. Move the scripts in with `AssetDatabase.MoveAsset` (keeps GUIDs and references), never by copying files.
4. Fix what the move breaks: namespaces (`DelanordSquares.<Name>`), asmdef references by name, Sasquatch layouts and
   `[SerializeReference]` data that store the old assembly name.
5. Move project data (config assets, generated files) out of the package folder, and create it on import instead
   (see the guidelines).
6. `Export(...)` and check it compiles with nothing else of ours. Ask before the first `Release(...)`.

## Rules
- Each package has its own private repo, `owner/com.delanordsquares.<name>`, holding its source. Fixes go there with
  **Push** (commit + push, no version change). **Release** only when the user asks for a new version: versions should
  not grow with every fix.
- A package installed by git URL lives read-only in `Library/PackageCache`: never edit it there. Install/UpdateAll
  keep it on git; only versions released on its own repo (tag `vX.Y.Z`) can be installed by git URL.
- Pushing, releasing and installing go to / come from GitHub: ask the user before Push, Release, Install, InstallGit and UpdateAll
  (state the package and the message, or the version bump and notes). Status, Export and reading are fine without
  asking.
- Package names: `com.delanordsquares.<lowercase-dashes>`, author "Delanord Squares".
- Package code uses only Unity and other Delanord Squares packages (declared in `dependencies`), never game code.
- Every package must also work as a git URL and git submodule later (own asmdefs, `package.json`, no writes into the
  package folder, no hardcoded package paths). Packages live in `Assets/Plugins/DelanordSquares/<Name>/`; that folder
  is ours, editing it is allowed (unlike other Plugins).
- Changing a package's assembly (asmdefs, moving in/out of `Plugins/`) changes stored type names: rebuild Sasquatch
  layouts for its types and check `[SerializeReference]` data (`asm:` in YAML) before saving scenes or assets.
- Namespaces start with `DelanordSquares.` (e.g. `DelanordSquares.ClaudeCode`). Never a top-level `Editor`, `Runtime`
  or similar: a namespace named `Editor` hides `UnityEditor.Editor` in every project that imports the package
  ("'Editor' is a namespace but is used like a type"). Don't name a namespace like a class inside it.
- Project data (config assets, generated files) goes outside the package folder: updates replace the folder.
- Only release from the package's home project (`ProjectSettings/DelanordSquaresPackages.json`); in other projects,
  change nothing inside an installed package's folder: update it instead.
- Write release notes as one change per line, in plain words.
- Needs `gh` installed and signed in (`winget install GitHub.cli`, `gh auth login`; the user does the sign-in) and the
  Unity CLI (`unity`) talking to the open Editor.
