# Delanord Squares package guidelines

Every package must work in **all three distribution modes without changing a file**. Today we ship `.unitypackage`
releases. Git URL and git submodule come later, and they must not force a migration that breaks projects.

| Mode | Where it lives | Editable | Versioned by | Works with any VCS |
|---|---|---|---|---|
| **.unitypackage** (now) | `Assets/Plugins/DelanordSquares/<Name>/` | Yes, but only edit in the home project | Package Releaser (GitHub Releases) | Yes |
| **Git URL** (UPM) | `Library/PackageCache/` (read-only), line in `Packages/manifest.json` | No | `#vX.Y.Z` in the manifest line | Yes (Unity runs git itself) |
| **Git submodule** | `Packages/<package-name>/` (embedded package) | Yes | Submodule commit | Git projects only (UVCS has Xlinks instead) |

The one invariant: **a package's assembly names, namespaces and GUIDs never change, whatever the mode.** Sasquatch
layouts, `[SerializeReference]` data and docked window layouts store type names with their assembly, and assets
reference scripts by GUID. When these stay fixed, switching a project from one mode to another is just remove + add.

## 1. Folder = repository root
Each package has its own repository (`owner/com.delanordsquares.<name>`) whose root is the package folder, unchanged:

```
<Name>/                                   e.g. ClaudeCodeWindow/
  package.json                            UPM manifest (see 3)
  README.md  CHANGELOG.md  LICENSE.md
  Editor/
    DelanordSquares.<Name>.Editor.asmdef  editor code
  Runtime/
    DelanordSquares.<Name>.asmdef         runtime code (only if there is any)
  Tests/Editor, Tests/Runtime             optional, own asmdefs
  Samples~/  Documentation~/              optional; folders ending in ~ are ignored by Unity everywhere
```

- Nothing outside the folder belongs to the package, and nothing inside it refers to files outside it.
- One package per folder; no nested packages.

## 2. Assembly definitions are required
UPM (git URL, submodule) only compiles scripts that belong to an asmdef. Give every package its asmdefs **from its
first release**, so the assembly name is the same in `Assets/Plugins/` and in `Packages/`.

- Names: `DelanordSquares.<Name>` (runtime) and `DelanordSquares.<Name>.Editor` (editor). Never rename them after a
  release.
- Editor asmdef: `includePlatforms: ["Editor"]`. Runtime code that touches `UnityEditor` does it inside
  `#if UNITY_EDITOR`.
- Keep `autoReferenced: true`, so game code sees the package without its own asmdef.
- Reference other assemblies **by name**, not GUID.
- Optional dependencies (an Asset Store asset that may be missing) go in a separate asmdef with `defineConstraints`,
  so the rest compiles without it.
- **Sasquatch layouts ship as data, not code.** Build the layout with a generator in the home project (game code,
  e.g. `Assets/Scripts/Editor/Layouts`), then move the layout asset into the package's `Sasquatch/` folder. Sasquatch
  finds layout assets anywhere and matches them by script GUID, so installing projects get the same Inspector, and
  projects without Sasquatch just ignore the file. Rebuilding updates the moved file in place.

## 3. Manifest: package.json
- Standard UPM fields: `name` (`com.delanordsquares.<lowercase-dashes>`), `version` (`MAJOR.MINOR.PATCH`),
  `displayName`, `description`, `unity` (lowest supported, e.g. `"6000.3"`), `author` `{ "name": "Delanord Squares" }`,
  `dependencies`.
- `dependencies` lists only UPM packages (`com.unity.*` and other `com.delanordsquares.*`), with the lowest version
  needed. UPM can't fetch git dependencies by itself: the Package Releaser installs Delanord Squares dependencies, and
  in git-URL mode each one also needs its own line in the project manifest. On Install, other dependencies
  (`com.unity.*`) are added to the project's `Packages/manifest.json`, or raised to the required version, and resolved.
- Dependencies on Asset Store assets (GC2, Sasquatch, Evo...) can't be declared there: list them in the README under
  **Requires**, and reference their assemblies from the asmdef.
- `package.json` is the only manifest: the Package Releaser reads it and writes only its `version`.
  (`package-info.json` existed in the first releases; the Releaser still reads it in old installed copies.)

## 4. Names
- Namespaces start with `DelanordSquares.` and name the package (`DelanordSquares.IconAssigner`). When a class has
  the package's name, shorten the namespace instead (`ClaudeCodeWindow` class → `DelanordSquares.ClaudeCode`). Never a top-level `Editor`, `Runtime` or other common word: a
  namespace `Editor` hides `UnityEditor.Editor` in every importing project. A namespace never has the same name as
  a class in it.
- Every type is in a namespace (no global types: they clash with the importing project's own classes).
- Menu items go under `Tools/Delanord Squares/...`.

## 5. Read-only safe
In git-URL mode the package folder is read-only and gets replaced on update. In `.unitypackage` mode it gets deleted
and re-imported on update.
- Never create or write files inside the package folder (configs, caches, generated icons). Project data goes under
  `Assets/` (e.g. `Assets/Settings/Editor/`). User/machine data goes in `EditorPrefs` or `UserSettings/`.
- Find the package's own files relative to a script (`AssetDatabase.GetAssetPath(MonoScript.From...)`) or with
  `UnityEditor.PackageManager.PackageInfo.FindForAssembly`. Never hardcode `Assets/Plugins/DelanordSquares/...`
  or `Packages/...`. Both prefixes have to work.
- `Resources/` folders work in both places, but prefer direct references.

## 6. GUIDs and switching modes
- Always keep `.meta` files with their assets; never regenerate them.
- A project never has two copies of one package (e.g. `Assets/Plugins/...` and `Packages/...`): duplicate GUIDs
  break references.
- Switching mode: remove the old copy (delete the folder, or the manifest line, or the submodule), then add the new
  one. References survive because GUIDs and assembly names are the same.

## 7. Versions and changes
- SemVer: PATCH = fixes, MINOR = new features (compatible), MAJOR = breaking (removed/renamed types, menus or
  serialized fields).
- Renaming a serialized field: `[FormerlySerializedAs]`. Moving or renaming a type that can be stored in data:
  `[MovedFrom]`, plus a MAJOR or at least a CHANGELOG warning.
- Every version gets a CHANGELOG entry (`## X.Y.Z - YYYY-MM-DD`, one change per line).
- Tags: `vX.Y.Z` in the package's own repository (what a UPM git URL points at); releases are also copied to the
  legacy shared repository as `<short-name>/vX.Y.Z` for projects on Package Releaser 0.5 or older.
- Fixes go to the package repository with **Push** (no version change). Release a version when it is worth one,
  not after every fix.
- Only edit a package in its home project. Elsewhere, update it.

## 8. Before releasing, check
- [ ] Compiles with no warnings from the package in a project that has nothing else of ours
- [ ] asmdef names and namespaces unchanged since the last release (or MAJOR bump)
- [ ] No writes into the package folder, no hardcoded package paths
- [ ] `package.json` dependencies list every Delanord Squares / Unity package the code uses
- [ ] README lists requirements, CHANGELOG has the entry
