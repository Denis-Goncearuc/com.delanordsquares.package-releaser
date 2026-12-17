# Changelog

## 0.5.0 - 2026-12-16

- Ships AGENT-SKILL.md: instructions for AI agents to package a system and release it through the Package Releaser
- On import, installs it as a Claude Code skill (.claude/skills/delanord-packages/SKILL.md) when the project has none, and refreshes a copy it installed earlier
- Tools > Delanord Squares > Install Agent Skill installs it by hand

## 0.4.0 - 2026-12-16

- Update all: one button (and PackageReleaser.UpdateAll) updates every installed package that has a newer release
- The Package Releaser updates itself last
- Script icon for the Package Releaser window (shows with Icon Assigner 1.3.0 installed)

## 0.3.0 - 2026-12-16

- Install and Update delete copies of the package files that sit elsewhere in the project, so every file lands inside the package and its assembly.

## 0.2.0 - 2026-12-16

- Own assembly: DelanordSquares.PackageReleaser.Editor; namespace DelanordSquares.Packages.
- Reads package.json (UPM format) and writes only its version; still reads package-info.json of old installed copies.
- New packages get package.json and an Editor asmdef.
- Lists embedded packages in Packages/ (git submodules) and leaves them to git.
- A release without a bump no longer adds a second CHANGELOG entry.
- PACKAGE-GUIDELINES.md: rules for packages that work as .unitypackage, git URL and git submodule.

## 0.1.0 - 2026-12-16

- First release.
