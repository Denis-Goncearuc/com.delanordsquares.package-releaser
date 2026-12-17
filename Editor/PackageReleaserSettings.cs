using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DelanordSquares.Packages
{
    /// <summary>
    /// Two kinds of settings:
    /// - Repository (machine-wide, EditorPrefs): "owner/repo". Its owner is where the per-package repositories live
    ///   (owner/com.delanordsquares.x). The repo itself is the legacy shared releases repository: still read for
    ///   older releases, and still published to so projects on Package Releaser 0.5 or older keep updating.
    /// - Home packages (per project, ProjectSettings/DelanordSquaresPackages.json): packages whose source lives
    ///   in this project. Only home packages can be released, and Install never overwrites them.
    /// </summary>
    public static class PackageReleaserSettings
    {
        private const string RepositoryPrefKey = "DelanordSquares.PackageReleaser.Repository";
        private const string ProjectFile = "ProjectSettings/DelanordSquaresPackages.json";

        /// <summary>The default folder new packages are created in.</summary>
        public const string PackagesRoot = "Assets/Plugins/DelanordSquares";

        [Serializable]
        private class ProjectData
        {
            public List<string> homePackages = new List<string>();
        }

        private static ProjectData _project;

        /// <summary>"owner/repo", e.g. "my-account/delanord-unity-packages".</summary>
        public static string Repository
        {
            get => EditorPrefs.GetString(RepositoryPrefKey, "");
            set => EditorPrefs.SetString(RepositoryPrefKey, (value ?? "").Trim());
        }

        public static bool HasRepository => Repository.Contains("/");

        /// <summary>GitHub account or organisation that owns the package repositories.</summary>
        public static string Owner => HasRepository ? Repository.Substring(0, Repository.IndexOf('/')) : "";

        public static IReadOnlyList<string> HomePackages => Project.homePackages;

        public static bool IsHome(string packageName) => Project.homePackages.Contains(PackageManifest.ToFullName(packageName));

        public static void SetHome(string packageName, bool isHome)
        {
            var name = PackageManifest.ToFullName(packageName);
            var list = Project.homePackages;
            if (isHome == list.Contains(name)) return;

            if (isHome) list.Add(name);
            else list.Remove(name);

            list.Sort(StringComparer.Ordinal);
            File.WriteAllText(ProjectFile, JsonUtility.ToJson(_project, true) + "\n");
        }

        private static ProjectData Project
        {
            get
            {
                if (_project != null) return _project;
                _project = File.Exists(ProjectFile)
                    ? JsonUtility.FromJson<ProjectData>(File.ReadAllText(ProjectFile)) ?? new ProjectData()
                    : new ProjectData();
                _project.homePackages ??= new List<string>();
                return _project;
            }
        }
    }
}
