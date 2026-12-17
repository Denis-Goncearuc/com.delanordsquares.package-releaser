using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DelanordSquares.Packages
{
    /// <summary>One dependency: a package name and the lowest version it needs.</summary>
    [Serializable]
    public class PackageDependency
    {
        public string name;
        public string version;
    }

    /// <summary>
    /// A package's UPM manifest (package.json) at the root of its folder. The same file works for the
    /// .unitypackage releases, a git URL and a git submodule. Releases made before package.json existed
    /// (1.0.0 era) carry a package-info.json instead; it is still read so those copies can be updated.
    /// </summary>
    public class PackageManifest
    {
        public const string Prefix = "com.delanordsquares.";
        public const string FileName = "package.json";
        public const string LegacyFileName = "package-info.json";
        public const string ChangelogFileName = "CHANGELOG.md";

        public string name;
        public string displayName;
        public string version = "0.1.0";
        public string description;
        public string unity;
        public PackageDependency[] dependencies = Array.Empty<PackageDependency>();

        /// <summary>Folder in AssetDatabase form: "Assets/Plugins/DelanordSquares/IconAssigner" or "Packages/com.delanordsquares.x".</summary>
        public string FolderPath;

        /// <summary>The manifest file this was read from (package.json, or package-info.json for old copies).</summary>
        public string ManifestPath;

        /// <summary>For a package the Package Manager installed from a git URL: that URL with its #ref, else null.</summary>
        public string GitUrl;

        /// <summary>Installed by the Package Manager from a git URL (read-only, in Library/PackageCache).</summary>
        public bool IsGit => !string.IsNullOrEmpty(GitUrl);

        /// <summary>True for a package under Packages/ (git submodule or local folder): git owns it, not the Releaser.</summary>
        public bool IsEmbedded => FolderPath != null && FolderPath.StartsWith("Packages/") && !IsGit;

        public bool IsLegacy => ManifestPath != null && ManifestPath.EndsWith(LegacyFileName);

        /// <summary>The name without the company prefix: "icon-assigner". Used in release tags.</summary>
        public string ShortName => ToShortName(name);

        public string ChangelogPath => FolderPath + "/" + ChangelogFileName;
        public string Tag => TagFor(name, version);
        public string UnityPackageFileName => $"{name}-{version}.unitypackage";

        public static string ToShortName(string packageName) =>
            packageName != null && packageName.StartsWith(Prefix) ? packageName.Substring(Prefix.Length) : packageName;

        public static string ToFullName(string nameOrShort) =>
            nameOrShort != null && nameOrShort.StartsWith(Prefix) ? nameOrShort : Prefix + nameOrShort;

        public static string TagFor(string packageName, string version) => $"{ToShortName(packageName)}/v{version}";

        // READ ----------------------------------------------------------------------------------

        [Serializable]
        private class Fields
        {
            public string name;
            public string displayName;
            public string version;
            public string description;
            public string unity;
        }

        [Serializable]
        private class LegacyDependencies
        {
            public PackageDependency[] dependencies;
        }

        /// <summary>Reads package.json or package-info.json. folderPath defaults to the file's folder.</summary>
        public static PackageManifest Load(string manifestPath, string folderPath = null)
        {
            var json = File.ReadAllText(manifestPath);
            var fields = JsonUtility.FromJson<Fields>(json);
            var isLegacy = manifestPath.EndsWith(LegacyFileName);

            return new PackageManifest
            {
                name = fields.name,
                displayName = string.IsNullOrEmpty(fields.displayName) ? fields.name : fields.displayName,
                version = fields.version,
                description = fields.description,
                unity = fields.unity,
                dependencies = isLegacy
                    ? JsonUtility.FromJson<LegacyDependencies>(json).dependencies ?? Array.Empty<PackageDependency>()
                    : ParseDependencyObject(json),
                ManifestPath = manifestPath.Replace('\\', '/'),
                FolderPath = (folderPath ?? Path.GetDirectoryName(manifestPath))?.Replace('\\', '/')
            };
        }

        /// <summary>UPM writes dependencies as an object ("name": "version"), which JsonUtility can't read.</summary>
        private static PackageDependency[] ParseDependencyObject(string json)
        {
            var block = Regex.Match(json, "\"dependencies\"\\s*:\\s*\\{([^}]*)\\}");
            if (!block.Success) return Array.Empty<PackageDependency>();

            var list = new List<PackageDependency>();
            foreach (Match pair in Regex.Matches(block.Groups[1].Value, "\"([^\"]+)\"\\s*:\\s*\"([^\"]+)\""))
                list.Add(new PackageDependency { name = pair.Groups[1].Value, version = pair.Groups[2].Value });
            return list.ToArray();
        }

        // WRITE ---------------------------------------------------------------------------------

        /// <summary>Writes <see cref="version"/> into the manifest file, changing nothing else in it.</summary>
        public void SaveVersion()
        {
            var json = File.ReadAllText(ManifestPath);
            var pattern = new Regex("(\"version\"\\s*:\\s*\")[^\"]*(\")");
            if (!pattern.IsMatch(json)) throw new Exception($"{ManifestPath} has no \"version\" field.");
            File.WriteAllText(ManifestPath, pattern.Replace(json, "${1}" + version + "${2}", 1));
        }

        /// <summary>The package.json of a new package (UPM format).</summary>
        public static string NewPackageJson(string name, string displayName, string description, string unityVersion) =>
            "{\n" +
            $"    \"name\": \"{name}\",\n" +
            "    \"version\": \"0.1.0\",\n" +
            $"    \"displayName\": \"{Escape(displayName)}\",\n" +
            $"    \"description\": \"{Escape(description)}\",\n" +
            $"    \"unity\": \"{unityVersion}\",\n" +
            "    \"license\": \"MIT\",\n" +
            "    \"author\": {\n        \"name\": \"Delanord Squares\"\n    },\n" +
            "    \"dependencies\": {}\n" +
            "}\n";

        private static string Escape(string text) => (text ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
