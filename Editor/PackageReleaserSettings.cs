using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DelanordSquares.Packages
{
    /// <summary>
    /// Two kinds of settings:
    /// - Owner (machine-wide, EditorPrefs): the GitHub account that owns the package repositories
    ///   (owner/com.delanordsquares.x).
    /// - Home packages (per project, ProjectSettings/DelanordSquaresPackages.json): packages whose source lives
    ///   in this project. Only home packages can be released, and Install never overwrites them.
    /// </summary>
    public static class PackageReleaserSettings
    {
        private const string OwnerPrefKey = "DelanordSquares.PackageReleaser.Owner";
        // Package Releaser 0.5 and older stored "owner/repo" here; read once for the owner, left for those versions.
        private const string OldRepositoryPrefKey = "DelanordSquares.PackageReleaser.Repository";
        private const string ProjectFile = "ProjectSettings/DelanordSquaresPackages.json";

        /// <summary>The default folder new packages are created in.</summary>
        public const string PackagesRoot = "Assets/Plugins/DelanordSquares";

        [Serializable]
        private class ProjectData
        {
            public List<string> homePackages = new List<string>();
        }

        private static ProjectData _project;

        /// <summary>GitHub account (user or organisation) that owns the package repositories.</summary>
        public static string Owner
        {
            get
            {
                var owner = EditorPrefs.GetString(OwnerPrefKey, "");
                if (owner.Length > 0) return owner;
                var old = EditorPrefs.GetString(OldRepositoryPrefKey, "");
                return old.Contains("/") ? old.Substring(0, old.IndexOf('/')) : "";
            }
            set
            {
                var owner = (value ?? "").Trim();
                if (owner.Contains("/")) owner = owner.Substring(0, owner.IndexOf('/'));
                EditorPrefs.SetString(OwnerPrefKey, owner);
            }
        }

        public static bool HasOwner => Owner.Length > 0;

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
