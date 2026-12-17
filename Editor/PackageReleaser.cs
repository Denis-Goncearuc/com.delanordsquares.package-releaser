using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DelanordSquares.Packages
{
    /// <summary>A package version published as a GitHub release (tag "vX.Y.Z") on the package's own repository.</summary>
    public class RemoteRelease
    {
        public string PackageName;
        public string Version;
        public string Tag;
        public string PublishedAt;
        /// <summary>"owner/com.delanordsquares.x", the package's repository.</summary>
        public string Repository;
        public SemVer SemVer => SemVer.Parse(Version);
    }

    /// <summary>
    /// The whole Package Releaser workflow as static methods, so the window and Claude (through
    /// `unity command eval`) do exactly the same thing. Methods that change something return a
    /// one-line summary and throw with a readable message when something is wrong.
    ///
    /// Packages are folders with a package.json (UPM format, see PACKAGE-GUIDELINES.md). Each package has its own
    /// GitHub repository (<see cref="PackageRepository"/>). <see cref="Release"/> bumps the version, uploads the source
    /// as one commit, and creates a GitHub release tagged vX.Y.Z with the .unitypackage and package.json attached.
    /// <see cref="Install"/> brings a release into another project in one of two ways: importing the .unitypackage,
    /// or adding the repository's git URL (#vX.Y.Z) to Packages/manifest.json. Embedded packages in Packages/
    /// (git submodules) are listed but left to git.
    /// </summary>
    public static class PackageReleaser
    {
        private const string WorkFolder = "Library/DelanordSquares/Packages";

        [Serializable]
        private class ReleaseJson
        {
            public string tagName;
            public string publishedAt;
        }

        [Serializable]
        private class ReleaseJsonList
        {
            public ReleaseJson[] items;
        }

        // LOCAL ---------------------------------------------------------------------------------

        /// <summary>
        /// Every Delanord Squares package in the project, sorted by name: folders under Assets/ with a package.json
        /// (or, for copies installed from old releases, a package-info.json), plus embedded packages in Packages/
        /// (git submodules or local folders).
        /// </summary>
        public static List<PackageManifest> FindLocal()
        {
            var found = new Dictionary<string, PackageManifest>();

            void Add(string manifestPath, string folderPath = null)
            {
                PackageManifest manifest;
                try { manifest = PackageManifest.Load(manifestPath, folderPath); }
                catch (Exception e) { Debug.LogWarning($"[PackageReleaser] Can't read {manifestPath}: {e.Message}"); return; }

                if (string.IsNullOrEmpty(manifest.name) || !manifest.name.StartsWith(PackageManifest.Prefix)) return;
                // package.json wins over a leftover package-info.json in the same package.
                if (found.TryGetValue(manifest.name, out var other) && !other.IsLegacy) return;
                found[manifest.name] = manifest;
            }

            foreach (var file in new[] { PackageManifest.LegacyFileName, PackageManifest.FileName })
                foreach (var path in Directory.GetFiles("Assets", file, SearchOption.AllDirectories))
                    Add(path.Replace('\\', '/'));

            // Embedded packages: AssetDatabase sees them as Packages/<package name>, whatever the folder is called.
            if (Directory.Exists("Packages"))
                foreach (var dir in Directory.GetDirectories("Packages"))
                {
                    var path = Path.Combine(dir, PackageManifest.FileName).Replace('\\', '/');
                    if (!File.Exists(path)) continue;
                    var name = PackageManifest.Load(path).name;
                    Add(path, "Packages/" + name);
                }

            // Git URL installs: the Package Manager keeps them read-only in Library/PackageCache.
            foreach (var info in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
            {
                if (info.source != UnityEditor.PackageManager.PackageSource.Git || !info.name.StartsWith(PackageManifest.Prefix)) continue;
                var path = Path.Combine(info.resolvedPath, PackageManifest.FileName).Replace('\\', '/');
                if (!File.Exists(path)) continue;
                found.Remove(info.name); // the Package Manager's copy is the one Unity compiles
                Add(path, "Packages/" + info.name);
                if (found.TryGetValue(info.name, out var git))
                    git.GitUrl = info.packageId.Substring(info.packageId.IndexOf('@') + 1);
            }

            return found.Values.OrderBy(m => m.name, StringComparer.Ordinal).ToList();
        }

        /// <summary>The local package with this name ("icon-assigner" or "com.delanordsquares.icon-assigner"), or null.</summary>
        public static PackageManifest FindLocal(string nameOrShort)
        {
            var name = PackageManifest.ToFullName(nameOrShort);
            return FindLocal().FirstOrDefault(m => m.name == name);
        }

        private static PackageManifest GetLocal(string nameOrShort) =>
            FindLocal(nameOrShort) ?? throw new Exception($"No package '{PackageManifest.ToFullName(nameOrShort)}' in this project.");

        /// <summary>
        /// Creates the skeleton of a new home package (see PACKAGE-GUIDELINES.md): Assets/Plugins/DelanordSquares/&lt;Folder&gt;/
        /// with package.json (0.1.0), README.md, CHANGELOG.md and Editor/ with its asmdef
        /// DelanordSquares.&lt;Folder&gt;.Editor (namespace DelanordSquares.&lt;Folder&gt;).
        /// </summary>
        public static string Create(string shortName, string displayName, string description, string folderName = null)
        {
            shortName = PackageManifest.ToShortName((shortName ?? "").Trim().ToLowerInvariant());
            if (string.IsNullOrEmpty(shortName) || shortName.Any(c => !(char.IsLetterOrDigit(c) || c == '-')))
                throw new Exception("Package name must use only lowercase letters, digits and '-', e.g. 'icon-assigner'.");

            var name = PackageManifest.ToFullName(shortName);
            if (FindLocal(name) != null) throw new Exception($"{name} already exists in this project.");

            displayName = string.IsNullOrWhiteSpace(displayName) ? ToPascal(shortName) : displayName.Trim();
            folderName = string.IsNullOrWhiteSpace(folderName) ? ToPascal(shortName) : folderName.Trim();
            var folder = PackageReleaserSettings.PackagesRoot + "/" + folderName;
            if (Directory.Exists(folder)) throw new Exception($"{folder} already exists.");

            Directory.CreateDirectory(folder + "/Editor");
            var unity = Application.unityVersion.Split('.');
            File.WriteAllText(folder + "/" + PackageManifest.FileName,
                PackageManifest.NewPackageJson(name, displayName, description, unity[0] + "." + unity[1]));

            var assembly = $"DelanordSquares.{folderName}.Editor";
            File.WriteAllText($"{folder}/Editor/{assembly}.asmdef",
                "{\n" +
                $"    \"name\": \"{assembly}\",\n" +
                $"    \"rootNamespace\": \"DelanordSquares.{folderName}\",\n" +
                "    \"references\": [],\n" +
                "    \"includePlatforms\": [\n        \"Editor\"\n    ],\n" +
                "    \"excludePlatforms\": [],\n" +
                "    \"allowUnsafeCode\": false,\n" +
                "    \"overrideReferences\": false,\n" +
                "    \"precompiledReferences\": [],\n" +
                "    \"autoReferenced\": true,\n" +
                "    \"defineConstraints\": [],\n" +
                "    \"versionDefines\": [],\n" +
                "    \"noEngineReferences\": false\n" +
                "}\n");

            File.WriteAllText(folder + "/README.md",
                $"# {displayName}\n\n`{name}` by Delanord Squares.\n\n{description}\n\n## Requires\n\n- Unity {unity[0]}.{unity[1]}+\n");
            File.WriteAllText(folder + "/" + PackageManifest.ChangelogFileName, "# Changelog\n");
            // New packages use the same license as the Package Releaser's own LICENSE.md.
            var license = Path.Combine(Path.GetDirectoryName(AgentSkillInstaller.SourcePath ?? "") ?? "", "LICENSE.md");
            if (File.Exists(license)) File.Copy(license, folder + "/LICENSE.md", true);
            PackageReleaserSettings.SetHome(name, true);
            AssetDatabase.Refresh();
            return $"Created {name} 0.1.0 in {folder}";
        }

        /// <summary>
        /// Exports the package folder to Library/DelanordSquares/Packages/&lt;name&gt;-&lt;version&gt;.unitypackage
        /// without publishing it. Returns the file path.
        /// </summary>
        public static string Export(string nameOrShort)
        {
            var manifest = GetLocal(nameOrShort);
            if (manifest.IsEmbedded)
                throw new Exception($"{manifest.name} is an embedded package ({manifest.FolderPath}): git versions it, not .unitypackage releases.");
            Directory.CreateDirectory(WorkFolder);
            var file = WorkFolder + "/" + manifest.UnityPackageFileName;
            AssetDatabase.SaveAssets();
            AssetDatabase.ExportPackage(manifest.FolderPath, file, ExportPackageOptions.Recurse);
            if (!File.Exists(file)) throw new Exception($"Export of {manifest.FolderPath} produced no file.");
            return file;
        }

        // RELEASE -------------------------------------------------------------------------------

        /// <summary>
        /// Bumps the version, adds a CHANGELOG entry, exports, uploads the source to the package's repository as one
        /// commit and publishes a GitHub release tagged vX.Y.Z on that commit (the ref a git URL install points at).
        /// bump: "patch", "minor", "major" or "none" (release the version already in package.json).
        /// Only home packages can be released. If publishing fails, the version and CHANGELOG are restored.
        /// </summary>
        public static string Release(string nameOrShort, string bump, string notes)
        {
            if (!Enum.TryParse(bump, true, out VersionBump versionBump))
                throw new Exception($"Bump must be none, patch, minor or major (got '{bump}').");
            return Release(nameOrShort, versionBump, notes);
        }

        public static string Release(string nameOrShort, VersionBump bump, string notes)
        {
            var manifest = GetLocal(nameOrShort);
            if (!PackageReleaserSettings.IsHome(manifest.name))
                throw new Exception($"{manifest.name} is an installed copy here, not its home project. Release it from the project where its source lives.");
            if (manifest.IsLegacy)
                throw new Exception($"{manifest.name} still uses {PackageManifest.LegacyFileName}. Give it a {PackageManifest.FileName} first (see PACKAGE-GUIDELINES.md).");
            RequireGitHub();

            var newVersion = SemVer.Parse(manifest.version).Bump(bump).ToString();
            var tag = "v" + newVersion;
            if (ListRemote().Any(r => r.PackageName == manifest.name && r.Version == newVersion))
                throw new Exception($"{manifest.name} {newVersion} is already released. Pick a bump (patch, minor or major).");

            if (string.IsNullOrWhiteSpace(notes)) notes = "No notes.";

            var oldManifest = File.ReadAllText(manifest.ManifestPath);
            var oldChangelog = File.Exists(manifest.ChangelogPath) ? File.ReadAllText(manifest.ChangelogPath) : null;

            try
            {
                manifest.version = newVersion;
                manifest.SaveVersion();
                // With no bump the changelog may already describe this version: keep that entry, don't add a second.
                var existing = ExistingChangelogEntry(oldChangelog, newVersion);
                var entry = existing ?? ChangelogEntry(newVersion, notes);
                if (existing == null) File.WriteAllText(manifest.ChangelogPath, InsertChangelogEntry(oldChangelog, entry));
                AssetDatabase.Refresh();

                var file = Export(manifest.name);
                var notesFile = WorkFolder + "/release-notes.md";
                File.WriteAllText(notesFile, entry);

                var repo = PackageRepository.For(manifest.name);
                var commit = PackageRepository.Upload(manifest, $"{manifest.displayName} {newVersion}");
                GitHubCli.Run(new[]
                {
                    "release", "create", tag,
                    file, manifest.ManifestPath,
                    "--repo", repo,
                    "--target", commit,
                    "--title", $"{manifest.displayName} {newVersion}",
                    "--notes-file", notesFile
                }, 300_000).ThrowIfFailed($"Publishing {tag} on {repo}");

                return $"Released {manifest.name} {newVersion} on {repo} ({tag}, commit {commit.Substring(0, 7)})";
            }
            catch
            {
                File.WriteAllText(manifest.ManifestPath, oldManifest);
                if (oldChangelog != null) File.WriteAllText(manifest.ChangelogPath, oldChangelog);
                AssetDatabase.Refresh();
                throw;
            }
        }

        private static string ChangelogEntry(string version, string notes)
        {
            var lines = notes.Replace("\r", "").Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .Select(l => l.StartsWith("-") || l.StartsWith("*") ? l : "- " + l);
            return $"## {version} - {DateTime.Now:yyyy-MM-dd}\n\n{string.Join("\n", lines)}\n";
        }

        /// <summary>The "## version" section of the changelog (heading to the next "## "), or null if there is none.</summary>
        private static string ExistingChangelogEntry(string changelog, string version)
        {
            if (string.IsNullOrEmpty(changelog)) return null;
            changelog = changelog.Replace("\r\n", "\n");
            var start = changelog.StartsWith($"## {version} ") || changelog.StartsWith($"## {version}\n")
                ? 0
                : Math.Max(changelog.IndexOf($"\n## {version} ", StringComparison.Ordinal), changelog.IndexOf($"\n## {version}\n", StringComparison.Ordinal));
            if (start < 0) return null;
            if (start > 0) start++;

            var end = changelog.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
            return (end < 0 ? changelog.Substring(start) : changelog.Substring(start, end + 1 - start)).TrimEnd('\n') + "\n";
        }

        private static string InsertChangelogEntry(string changelog, string entry)
        {
            if (string.IsNullOrWhiteSpace(changelog)) return "# Changelog\n\n" + entry;
            changelog = changelog.Replace("\r\n", "\n");
            var firstEntry = changelog.IndexOf("\n## ", StringComparison.Ordinal);
            return firstEntry < 0
                ? changelog.TrimEnd('\n') + "\n\n" + entry
                : changelog.Substring(0, firstEntry + 1) + entry + "\n" + changelog.Substring(firstEntry + 1);
        }

        // REMOTE --------------------------------------------------------------------------------

        /// <summary>
        /// Every package release, newest version first per package, from the package repositories (found by their
        /// GitHub topic).
        /// </summary>
        public static List<RemoteRelease> ListRemote()
        {
            RequireGitHub();
            var releases = new List<RemoteRelease>();

            var repos = GitHubCli.Run(new[]
            {
                "repo", "list", PackageReleaserSettings.Owner, "--topic", PackageRepository.Topic,
                "--limit", "200", "--json", "name", "--jq", ".[].name"
            }, 60_000).ThrowIfFailed("Listing package repositories").Output;

            foreach (var repoName in repos.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith(PackageManifest.Prefix)))
            {
                foreach (var item in ReleasesOf(PackageReleaserSettings.Owner + "/" + repoName))
                {
                    var version = item.tagName?.TrimStart('v') ?? "";
                    if (!item.tagName!.StartsWith("v") || !SemVer.TryParse(version, out _)) continue;
                    releases.Add(new RemoteRelease
                    {
                        PackageName = repoName, Version = version, Tag = item.tagName, PublishedAt = item.publishedAt,
                        Repository = PackageReleaserSettings.Owner + "/" + repoName
                    });
                }
            }

            return releases
                .OrderBy(r => r.PackageName, StringComparer.Ordinal)
                .ThenByDescending(r => r.SemVer)
                .ToList();
        }

        private static ReleaseJson[] ReleasesOf(string repo)
        {
            var result = GitHubCli.Run(new[] { "release", "list", "--repo", repo, "--limit", "1000", "--json", "tagName,publishedAt" });
            if (!result.Success)
            {
                // A repository that doesn't exist yet simply has no releases.
                if ((result.Error + result.Output).Contains("Could not resolve to a Repository")) return Array.Empty<ReleaseJson>();
                result.ThrowIfFailed($"Listing releases of {repo}");
            }

            var json = string.IsNullOrWhiteSpace(result.Output) ? "[]" : result.Output;
            return JsonUtility.FromJson<ReleaseJsonList>("{\"items\":" + json + "}").items ?? Array.Empty<ReleaseJson>();
        }

        /// <summary>
        /// Installs or updates a package from GitHub (version null = latest), and first any of its Delanord
        /// dependencies that are missing or older than required. Two methods:
        /// - "unitypackage": imports the release's .unitypackage into Assets/Plugins/DelanordSquares/.
        /// - "git": adds https://github.com/owner/com.delanordsquares.x.git#vX.Y.Z to Packages/manifest.json and the
        ///   Package Manager installs it (read-only, Library/PackageCache).
        /// method null = keep how it is installed; "unitypackage" for a new install. An installed package keeps its
        /// method: remove it first to change. Never overwrites a home package.
        /// </summary>
        public static string Install(string nameOrShort, string version = null, string method = null)
        {
            RequireGitHub();
            var name = PackageManifest.ToFullName(nameOrShort);
            var local = FindLocal(name);
            var git = method switch
            {
                null or "" => local != null && local.IsGit,
                "git" => true,
                "unitypackage" => false,
                _ => throw new Exception($"Method must be \"unitypackage\" or \"git\" (got '{method}').")
            };
            if (local != null && !local.IsEmbedded && !PackageReleaserSettings.IsHome(name) && local.IsGit != git)
                throw new Exception(local.IsGit
                    ? $"{name} is installed by git URL. To use the .unitypackage instead, remove it in the Package Manager first."
                    : $"{name} is installed from a .unitypackage ({local.FolderPath}). To use the git URL instead, delete that folder first.");

            var log = new List<string>();
            if (git) InstallGitRecursive(name, version, ListRemote(), new HashSet<string>(), log);
            else InstallRecursive(name, version, ListRemote(), new HashSet<string>(), log);
            if (log.Any(l => l.StartsWith(RegistryLogPrefix))) UnityEditor.PackageManager.Client.Resolve();
            AssetDatabase.Refresh();
            return string.Join("\n", log);
        }

        private const string ProjectManifestPath = "Packages/manifest.json";
        private const string RegistryLogPrefix = "Package Manager: ";

        /// <summary>
        /// Makes sure a non-Delanord dependency is in Packages/manifest.json at the required version or newer.
        /// Edits only that entry; the Package Manager installs it on the next resolve.
        /// </summary>
        private static void EnsureRegistryDependency(PackageDependency dependency, List<string> log, string manifestPath = ProjectManifestPath)
        {
            string text = File.ReadAllText(manifestPath);
            var entry = new System.Text.RegularExpressions.Regex(
                "\"" + System.Text.RegularExpressions.Regex.Escape(dependency.name) + "\"\\s*:\\s*\"([^\"]*)\"");
            var match = entry.Match(text);

            if (match.Success)
            {
                string current = match.Groups[1].Value;
                bool older = SemVer.TryParse(current, out var have) && SemVer.TryParse(dependency.version, out var need) && have < need;
                if (!older) return; // same, newer, or not a plain version (git URL, file:, ...): leave it
                log.Add($"{RegistryLogPrefix}{dependency.name} {current} -> {dependency.version}");
            }
            else log.Add($"{RegistryLogPrefix}added {dependency.name} {dependency.version}");
            SetManifestEntry(dependency.name, dependency.version, manifestPath);
        }

        /// <summary>Sets one entry of Packages/manifest.json's dependencies (replacing or adding it), leaving the rest as written.</summary>
        private static void SetManifestEntry(string packageName, string value, string manifestPath = ProjectManifestPath)
        {
            string text = File.ReadAllText(manifestPath);
            var match = new System.Text.RegularExpressions.Regex(
                "\"" + System.Text.RegularExpressions.Regex.Escape(packageName) + "\"\\s*:\\s*\"([^\"]*)\"").Match(text);
            if (match.Success)
            {
                text = text.Substring(0, match.Groups[1].Index) + value + text.Substring(match.Groups[1].Index + match.Groups[1].Length);
            }
            else
            {
                var deps = new System.Text.RegularExpressions.Regex("\"dependencies\"\\s*:\\s*\\{").Match(text);
                if (!deps.Success) throw new Exception($"Can't find \"dependencies\" in {manifestPath}.");
                int at = deps.Index + deps.Length;
                bool empty = text.Substring(at).TrimStart().StartsWith("}");
                text = text.Substring(0, at) + $"\n    \"{packageName}\": \"{value}\"" + (empty ? "\n  " : ",") + text.Substring(at);
            }
            File.WriteAllText(manifestPath, text);
        }

        // GIT URL INSTALLS ----------------------------------------------------------------------

        private static void InstallGitRecursive(string name, string version, List<RemoteRelease> remote, HashSet<string> visiting, List<string> log)
        {
            if (!visiting.Add(name)) return;

            var repo = PackageRepository.For(name);
            var versions = remote.Where(r => r.PackageName == name).ToList();
            if (versions.Count == 0) throw new Exception($"{name} has no releases on {repo}.");
            var release = version == null
                ? versions[0]
                : versions.FirstOrDefault(r => r.Version == version)
                  ?? throw new Exception($"{name} {version} is not tagged on {repo} (tags there: {string.Join(", ", versions.Select(v => v.Tag))}).");

            var local = FindLocal(name);
            if (local != null && PackageReleaserSettings.IsHome(name) && !local.IsGit)
                throw new Exception($"{name} is a home package in this project (its source lives here). It can't also be installed from git.");
            if (local != null && !local.IsGit && !local.IsEmbedded)
                throw new Exception($"{name} is installed from a .unitypackage ({local.FolderPath}); a git URL package can only use it if it is installed by git URL too. Delete that folder first.");
            if (local != null && local.IsEmbedded)
                throw new Exception($"{name} is an embedded package ({local.FolderPath}), managed by git. Update it there.");
            if (local != null && local.IsGit && local.version == release.Version)
            {
                log.Add($"{name} {release.Version} already installed from git");
                return;
            }

            foreach (var dependency in RemoteManifest(repo, release.Tag).dependencies)
            {
                if (!dependency.name.StartsWith(PackageManifest.Prefix)) continue; // the Package Manager resolves registry packages itself
                var installed = FindLocal(dependency.name);
                if (installed != null && installed.IsGit && SemVer.Parse(installed.version) >= SemVer.Parse(dependency.version)) continue;
                InstallGitRecursive(dependency.name, null, remote, visiting, log);
            }

            var url = PackageRepository.GitUrl(name) + "#" + release.Tag;
            SetManifestEntry(name, url);
            log.Add(RegistryLogPrefix + (local == null
                ? $"installed {name} {release.Version} from {url}"
                : $"updated {name} {local.version} -> {release.Version} ({url})"));
        }

        /// <summary>The package.json in a package repository at a tag.</summary>
        private static PackageManifest RemoteManifest(string repo, string tag)
        {
            var json = GitHubCli.Run(new[]
            {
                "api", $"repos/{repo}/contents/{PackageManifest.FileName}?ref={tag}", "-H", "Accept: application/vnd.github.raw"
            }, 60_000).ThrowIfFailed($"Reading {PackageManifest.FileName} of {repo} at {tag}").Output;
            Directory.CreateDirectory(WorkFolder);
            var file = WorkFolder + "/remote-package.json";
            File.WriteAllText(file, json);
            return PackageManifest.Load(file);
        }

        /// <summary>
        /// Unity imports a file whose GUID is already in the project at that file's current path, not
        /// the package's. Hand-made copies of package scripts (same GUIDs, other folder) would then stay
        /// outside the package and its assembly. Delete them first, so the import puts every file in place.
        /// </summary>
        private static void RemoveStrayCopies(string unityPackagePath, List<string> log)
        {
            foreach (var entry in ReadUnityPackagePaths(unityPackagePath))
            {
                string current = AssetDatabase.GUIDToAssetPath(entry.Key);
                if (string.IsNullOrEmpty(current) || current == entry.Value) continue;
                if (!File.Exists(current)) continue; // folders are harmless: only files land in the wrong place
                AssetDatabase.DeleteAsset(current);
                log.Add($"Removed stray copy {current} (belongs at {entry.Value})");
            }
        }

        /// <summary>GUID -> asset path of every entry in a .unitypackage (a gzipped tar of guid/pathname files).</summary>
        private static Dictionary<string, string> ReadUnityPackagePaths(string unityPackagePath)
        {
            var result = new Dictionary<string, string>();
            using var gzip = new System.IO.Compression.GZipStream(File.OpenRead(unityPackagePath), System.IO.Compression.CompressionMode.Decompress);
            var header = new byte[512];
            while (ReadBlock(gzip, header, 512))
            {
                string entryName = TarString(header, 0, 100);
                if (entryName.Length == 0) break; // end of archive
                string prefix = TarString(header, 345, 155);
                if (prefix.Length > 0) entryName = prefix + "/" + entryName;
                string octal = TarString(header, 124, 12).Trim();
                long size = octal.Length > 0 ? Convert.ToInt64(octal, 8) : 0;

                var data = new byte[(size + 511) / 512 * 512];
                if (!ReadBlock(gzip, data, data.Length)) break;

                entryName = entryName.Replace('\\', '/');
                if (entryName.StartsWith("./")) entryName = entryName.Substring(2);
                var parts = entryName.Split('/');
                if (parts.Length == 2 && parts[1] == "pathname")
                {
                    string path = Encoding.UTF8.GetString(data, 0, (int)size).Split('\n')[0].Trim();
                    if (path.Length > 0) result[parts[0]] = path;
                }
            }
            return result;
        }

        private static bool ReadBlock(Stream stream, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buffer, read, count - read);
                if (n <= 0) return false;
                read += n;
            }
            return true;
        }

        private static string TarString(byte[] header, int offset, int length)
        {
            int end = Array.IndexOf(header, (byte)0, offset, length);
            return Encoding.ASCII.GetString(header, offset, (end < 0 ? offset + length : end) - offset);
        }

        private static void InstallRecursive(string name, string version, List<RemoteRelease> remote, HashSet<string> visiting, List<string> log)
        {
            if (!visiting.Add(name)) return;

            var versions = remote.Where(r => r.PackageName == name).ToList();
            if (versions.Count == 0) throw new Exception($"{name} has no releases on {PackageRepository.For(name)}.");

            var release = version == null
                ? versions[0]
                : versions.FirstOrDefault(r => r.Version == version) ?? throw new Exception($"{name} {version} is not released.");

            var local = FindLocal(name);
            if (local != null && local.IsGit)
            {
                // Installed from a git URL: update it the same way.
                visiting.Remove(name);
                InstallGitRecursive(name, version, remote, visiting, log);
                return;
            }
            if (local != null && PackageReleaserSettings.IsHome(name))
                throw new Exception($"{name} is a home package in this project (its source lives here). Install won't overwrite it.");
            if (local != null && local.IsEmbedded)
                throw new Exception($"{name} is an embedded package ({local.FolderPath}), managed by git. Update it there.");
            if (local != null && local.version == release.Version)
            {
                log.Add($"{name} {release.Version} already installed");
                return;
            }

            var folder = Download(release, out var manifestPath);
            var manifest = PackageManifest.Load(manifestPath);

            foreach (var dependency in manifest.dependencies)
            {
                if (!dependency.name.StartsWith(PackageManifest.Prefix))
                {
                    EnsureRegistryDependency(dependency, log);
                    continue;
                }
                var installed = FindLocal(dependency.name);
                if (installed != null && SemVer.Parse(installed.version) >= SemVer.Parse(dependency.version)) continue;
                if (installed != null && PackageReleaserSettings.IsHome(dependency.name))
                    throw new Exception($"{name} needs {dependency.name} {dependency.version}, but this project's home copy is {installed.version}.");
                InstallRecursive(dependency.name, null, remote, visiting, log);
            }

            // Importing never deletes files, so remove the old version first or files dropped in
            // the new version would stay. GUIDs come back with the import, so references survive.
            if (local != null) AssetDatabase.DeleteAsset(local.FolderPath);

            string packageFile = folder + "/" + PackageManifest.ToFullName(name) + "-" + release.Version + ".unitypackage";
            RemoveStrayCopies(packageFile, log);
            AssetDatabase.ImportPackage(packageFile, false);
            log.Add(local == null
                ? $"Installed {name} {release.Version}"
                : $"Updated {name} {local.version} -> {release.Version}");
        }

        /// <summary>Downloads a release's files; manifestPath is its package.json (package-info.json for old releases).</summary>
        private static string Download(RemoteRelease release, out string manifestPath)
        {
            var folder = WorkFolder + "/Downloads/" + release.PackageName + "_" + release.Version;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);

            GitHubCli.Run(new[]
            {
                "release", "download", release.Tag, "--repo", release.Repository,
                "--dir", folder, "--clobber"
            }, 300_000).ThrowIfFailed($"Downloading {release.Tag}");

            manifestPath = new[] { folder + "/" + PackageManifest.FileName }.FirstOrDefault(File.Exists)
                ?? throw new Exception($"{release.Tag} has no {PackageManifest.FileName} attached; it wasn't made by the Package Releaser.");
            return folder;
        }

        // STATUS --------------------------------------------------------------------------------

        /// <summary>A plain-text table of local and remote packages: name, local version, home/installed, latest.</summary>
        /// <summary>
        /// Installed packages with a newer release on GitHub: not home, not embedded. The Package Releaser itself comes
        /// last, so its own update replaces its code only after the others are done.
        /// </summary>
        public static List<(PackageManifest local, RemoteRelease latest)> Outdated(List<RemoteRelease> remote)
        {
            var result = new List<(PackageManifest, RemoteRelease)>();
            foreach (var m in FindLocal())
            {
                if (m.IsEmbedded || PackageReleaserSettings.IsHome(m.name)) continue;
                var latest = remote.FirstOrDefault(r => r.PackageName == m.name);
                if (latest == null || !SemVer.TryParse(m.version, out var localVersion) || !(latest.SemVer > localVersion)) continue;
                result.Add((m, latest));
            }
            return result.OrderBy(x => x.Item1.name == PackageManifest.ToFullName("package-releaser") ? 1 : 0).ToList();
        }

        /// <summary>Updates every outdated installed package (see <see cref="Outdated"/>) to its latest release.</summary>
        public static string UpdateAll()
        {
            RequireGitHub();
            var remote = ListRemote();
            var outdated = Outdated(remote);
            if (outdated.Count == 0) return "Every installed package is up to date.";

            var log = new List<string>();
            var visiting = new HashSet<string>();
            foreach (var (local, latest) in outdated)
            {
                try { InstallRecursive(local.name, latest.Version, remote, visiting, log); }
                catch (Exception e) { log.Add($"{local.name}: {e.Message}"); }
            }

            if (log.Any(l => l.StartsWith(RegistryLogPrefix))) UnityEditor.PackageManager.Client.Resolve();
            AssetDatabase.Refresh();
            return string.Join("\n", log);
        }

        public static string Status(bool includeRemote = true)
        {
            var local = FindLocal();
            var remote = new List<RemoteRelease>();
            string remoteError = null;

            if (includeRemote)
            {
                try { remote = ListRemote(); }
                catch (Exception e) { remoteError = e.Message; }
            }

            var names = local.Select(m => m.name).Concat(remote.Select(r => r.PackageName)).Distinct().OrderBy(n => n, StringComparer.Ordinal);
            var sb = new StringBuilder();
            sb.AppendLine($"GitHub account: {(PackageReleaserSettings.HasOwner ? PackageReleaserSettings.Owner : "(not set)")}");
            if (remoteError != null) sb.AppendLine("Remote: " + remoteError);

            foreach (var name in names)
            {
                var m = local.FirstOrDefault(x => x.name == name);
                var latest = remote.FirstOrDefault(r => r.PackageName == name);
                var role = m == null ? "not installed" : m.IsGit ? "git URL" : m.IsEmbedded ? "embedded" : PackageReleaserSettings.IsHome(name) ? "home" : "installed";
                sb.AppendLine($"{name}  local={m?.version ?? "-"}  {role}  latest={latest?.Version ?? "-"}  {m?.FolderPath}");
            }

            return sb.ToString();
        }

        // HELPERS -------------------------------------------------------------------------------

        private static void RequireGitHub()
        {
            if (!PackageReleaserSettings.HasOwner)
                throw new Exception("Set the GitHub account first in Tools > Delanord Squares > Package Releaser.");
            if (!GitHubCli.IsInstalled)
                throw new Exception("GitHub CLI (gh) not found. Install it: winget install GitHub.cli, then run: gh auth login");
        }

        private static string ToPascal(string shortName) =>
            string.Concat(shortName.Split('-').Where(p => p.Length > 0).Select(p => char.ToUpperInvariant(p[0]) + p.Substring(1)));
    }
}
