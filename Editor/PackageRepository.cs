using System;
using System.IO;
using System.Linq;
using UnityEditor;

namespace DelanordSquares.Packages
{
    /// <summary>
    /// Each package has its own GitHub repository, named after the package id (owner/com.delanordsquares.x), whose
    /// root is the package folder: the layout UPM git URLs and git submodules need. The home project keeps the
    /// source in its own folder (Assets/Plugins/DelanordSquares/...); <see cref="Push"/> mirrors that folder into a
    /// working clone in Library/DelanordSquares/Repos and commits and pushes it, without touching the version.
    /// </summary>
    public static class PackageRepository
    {
        /// <summary>GitHub topic that marks package repositories, so the Releaser can list them.</summary>
        public const string Topic = "delanord-unity-package";

        private const string ClonesFolder = "Library/DelanordSquares/Repos";
        private const string Branch = "main";

        /// <summary>"owner/com.delanordsquares.x".</summary>
        public static string For(string packageName) =>
            PackageReleaserSettings.Owner + "/" + PackageManifest.ToFullName(packageName);

        public static string GitUrl(string packageName) => $"https://github.com/{For(packageName)}.git";

        /// <summary>
        /// Commits the package folder to its repository and pushes it, creating the repository the first time.
        /// No version bump, no changelog entry, no release: for the many small fixes between releases.
        /// </summary>
        public static string Push(PackageManifest manifest, string message)
        {
            if (string.IsNullOrWhiteSpace(message)) throw new Exception("Write a commit message (what changed).");
            Ensure(manifest);

            var clone = PrepareClone(manifest.name);
            Mirror(manifest.FolderPath, clone);

            Git(clone, "add", "-A").ThrowIfFailed("git add");
            if (string.IsNullOrWhiteSpace(Git(clone, "status", "--porcelain").Output))
                return $"{manifest.name}: nothing to push, {For(manifest.name)} already has this source.";

            Git(clone, "commit", "-q", "-m", message.Trim()).ThrowIfFailed("git commit");
            Git(clone, 300_000, "push", "-q", "origin", "HEAD:" + Branch).ThrowIfFailed($"Pushing to {For(manifest.name)}");
            var commit = Git(clone, "rev-parse", "--short", "HEAD").Output.Trim();
            return $"Pushed {manifest.name} ({commit}) to {For(manifest.name)}";
        }

        /// <summary>Tags the pushed source as vX.Y.Z (the ref a UPM git URL points at) and pushes the tag.</summary>
        public static void Tag(PackageManifest manifest, string version)
        {
            var clone = PrepareClone(manifest.name);
            var tag = "v" + version;
            Git(clone, "tag", "-f", tag).ThrowIfFailed($"git tag {tag}");
            Git(clone, 120_000, "push", "-q", "-f", "origin", "refs/tags/" + tag).ThrowIfFailed($"Pushing tag {tag}");
        }

        /// <summary>Creates the private repository (marked with <see cref="Topic"/>) when it doesn't exist yet.</summary>
        public static void Ensure(PackageManifest manifest)
        {
            var repo = For(manifest.name);
            if (GitHubCli.Run(new[] { "repo", "view", repo, "--json", "name" }, 60_000).Success) return;

            GitHubCli.Run(new[]
            {
                "repo", "create", repo, "--private",
                "--description", $"{manifest.displayName}: {manifest.description}".Trim(' ', ':')
            }, 60_000).ThrowIfFailed($"Creating repository {repo}");
            GitHubCli.Run(new[] { "repo", "edit", repo, "--add-topic", Topic }, 60_000).ThrowIfFailed($"Tagging {repo} with {Topic}");
        }

        // CLONE ---------------------------------------------------------------------------------

        /// <summary>A working clone in Library, on the latest pushed commit (or empty for a new repository).</summary>
        private static string PrepareClone(string packageName)
        {
            var clone = Path.GetFullPath(Path.Combine(ClonesFolder, PackageManifest.ToFullName(packageName)));
            if (!Directory.Exists(Path.Combine(clone, ".git")))
            {
                Directory.CreateDirectory(clone);
                Git(clone, "init", "-q").ThrowIfFailed("git init");
                Git(clone, "remote", "add", "origin", GitUrl(packageName)).ThrowIfFailed("git remote add");
            }

            Git(clone, 300_000, "fetch", "-q", "--tags", "origin").ThrowIfFailed($"Fetching {For(packageName)}");
            if (Git(clone, "rev-parse", "--verify", "-q", "origin/" + Branch).Success)
                Git(clone, "checkout", "-q", "-B", Branch, "origin/" + Branch).ThrowIfFailed("git checkout");
            else
                Git(clone, "checkout", "-q", "--orphan", Branch); // new repository: first commit starts here
            return clone;
        }

        /// <summary>Makes the clone's files exactly the package folder's (everything but .git).</summary>
        private static void Mirror(string packageFolder, string clone)
        {
            foreach (var dir in Directory.GetDirectories(clone).Where(d => Path.GetFileName(d) != ".git"))
                Directory.Delete(dir, true);
            foreach (var file in Directory.GetFiles(clone))
                File.Delete(file);

            var source = Path.GetFullPath(packageFolder);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(clone, file.Substring(source.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, true);
            }
        }

        // GIT -----------------------------------------------------------------------------------

        private static GitHubCli.Result Git(string workingDirectory, params string[] args) => Git(workingDirectory, 120_000, args);

        private static GitHubCli.Result Git(string workingDirectory, int timeoutMs, params string[] args)
        {
            // gh supplies the GitHub credentials, so this works wherever gh is signed in.
            var gh = GitHubCli.Executable?.Replace('\\', '/');
            var withAuth = gh == null
                ? args
                : new[] { "-c", "credential.https://github.com.helper=", "-c", $"credential.https://github.com.helper=!'{gh}' auth git-credential" }
                    .Concat(args).ToArray();
            return GitHubCli.Execute(GitExecutable, withAuth, timeoutMs, workingDirectory, info =>
            {
                info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
                info.EnvironmentVariables["GH_PROMPT_DISABLED"] = "1";
            });
        }

        private static string GitExecutable
        {
            get
            {
                var exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? "git.exe" : "git";
                return (Environment.GetEnvironmentVariable("PATH") ?? "")
                    .Split(Path.PathSeparator)
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .Select(p => Path.Combine(p.Trim(), exe))
                    .Concat(new[]
                    {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", exe),
                        "/usr/bin/git",
                        "/opt/homebrew/bin/git"
                    })
                    .FirstOrDefault(File.Exists)
                    ?? throw new Exception("git not found. Install Git for Windows: winget install Git.Git");
            }
        }

        /// <summary>For the window: whether git is available.</summary>
        public static bool GitInstalled
        {
            get
            {
                try { return GitExecutable != null; }
                catch { return false; }
            }
        }

        [MenuItem("Tools/Delanord Squares/Open Package Clones Folder")]
        private static void OpenClones()
        {
            Directory.CreateDirectory(ClonesFolder);
            EditorUtility.RevealInFinder(ClonesFolder);
        }
    }
}
