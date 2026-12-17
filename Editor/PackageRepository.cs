using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DelanordSquares.Packages
{
    /// <summary>
    /// Each package has its own private GitHub repository, named after the package id (owner/com.delanordsquares.x),
    /// whose root is the package folder: what a Package Manager git URL needs. The source goes there only on
    /// Release, as one commit per version, uploaded through the GitHub API by gh (no git, no local clones).
    /// </summary>
    public static class PackageRepository
    {
        /// <summary>GitHub topic that marks package repositories, so the Releaser can list them.</summary>
        public const string Topic = "delanord-unity-package";

        private const string Branch = "main";
        private const string WorkFolder = "Library/DelanordSquares/Packages";

        /// <summary>"owner/com.delanordsquares.x".</summary>
        public static string For(string packageName) =>
            PackageReleaserSettings.Owner + "/" + PackageManifest.ToFullName(packageName);

        public static string GitUrl(string packageName) => $"https://github.com/{For(packageName)}.git";

        /// <summary>
        /// Makes the repository's main branch exactly the package folder, as one commit, and returns its SHA.
        /// Only new or changed files are uploaded; files no longer in the folder are dropped.
        /// </summary>
        public static string Upload(PackageManifest manifest, string message, string branch = Branch)
        {
            Ensure(manifest);
            var repo = For(manifest.name);

            var head = Api($"repos/{repo}/git/ref/heads/{branch}", ".object.sha").Trim();
            var headTree = Api($"repos/{repo}/git/commits/{head}", ".tree.sha").Trim();
            var existing = Api($"repos/{repo}/git/trees/{headTree}?recursive=1",
                    ".tree[] | select(.type == \"blob\") | .path + \"\\t\" + .sha")
                .Split('\n').Select(l => l.Trim().Split('\t')).Where(p => p.Length == 2)
                .ToDictionary(p => p[0], p => p[1]);

            var source = Path.GetFullPath(manifest.FolderPath);
            var entries = new List<string>();
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                var path = file.Substring(source.Length + 1).Replace('\\', '/');
                var bytes = File.ReadAllBytes(file);
                var sha = BlobSha(bytes);
                if (!existing.TryGetValue(path, out var remoteSha) || remoteSha != sha)
                    sha = Post($"repos/{repo}/git/blobs",
                        "{\"encoding\":\"base64\",\"content\":\"" + Convert.ToBase64String(bytes) + "\"}", ".sha").Trim();
                entries.Add($"{{\"path\":{Json(path)},\"mode\":\"100644\",\"type\":\"blob\",\"sha\":\"{sha}\"}}");
            }

            var tree = Post($"repos/{repo}/git/trees", "{\"tree\":[" + string.Join(",", entries) + "]}", ".sha").Trim();
            if (tree == headTree) return head; // the repository already has exactly this source

            var commit = Post($"repos/{repo}/git/commits",
                $"{{\"message\":{Json(message)},\"tree\":\"{tree}\",\"parents\":[\"{head}\"]}}", ".sha").Trim();
            Post($"repos/{repo}/git/refs/heads/{branch}", $"{{\"sha\":\"{commit}\"}}", ".object.sha", "PATCH");
            return commit;
        }

        /// <summary>Creates the private repository (with a README, so main exists) when it doesn't exist yet.</summary>
        public static void Ensure(PackageManifest manifest)
        {
            var repo = For(manifest.name);
            if (GitHubCli.Run(new[] { "repo", "view", repo, "--json", "name" }, 60_000).Success) return;

            GitHubCli.Run(new[]
            {
                "repo", "create", repo, "--private", "--add-readme",
                "--description", $"{manifest.displayName}: {manifest.description}".Trim(' ', ':')
            }, 60_000).ThrowIfFailed($"Creating repository {repo}");
            GitHubCli.Run(new[] { "repo", "edit", repo, "--add-topic", Topic }, 60_000).ThrowIfFailed($"Tagging {repo} with {Topic}");
        }

        // GITHUB API ----------------------------------------------------------------------------

        private static string Api(string path, string jq) =>
            GitHubCli.Run(new[] { "api", path, "--jq", jq }, 120_000).ThrowIfFailed("GitHub API " + path).Output;

        private static string Post(string path, string body, string jq, string method = "POST")
        {
            Directory.CreateDirectory(WorkFolder);
            var file = Path.GetFullPath(WorkFolder + "/api-body.json");
            File.WriteAllText(file, body);
            try
            {
                return GitHubCli.Run(new[] { "api", "-X", method, path, "--input", file, "--jq", jq }, 300_000)
                    .ThrowIfFailed("GitHub API " + path).Output;
            }
            finally { File.Delete(file); }
        }

        /// <summary>The SHA git gives a file's content, to skip uploading files the repository already has.</summary>
        private static string BlobSha(byte[] content)
        {
            using var sha1 = SHA1.Create();
            var header = Encoding.ASCII.GetBytes($"blob {content.Length}\0");
            sha1.TransformBlock(header, 0, header.Length, null, 0);
            sha1.TransformFinalBlock(content, 0, content.Length);
            return string.Concat(sha1.Hash.Select(b => b.ToString("x2")));
        }

        private static string Json(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
