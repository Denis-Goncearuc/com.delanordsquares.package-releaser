using System.IO;
using UnityEditor;
using UnityEngine;

namespace DelanordSquares.Packages
{
    /// <summary>
    /// Installs the package's AGENT-SKILL.md as a Claude Code skill (.claude/skills/delanord-packages/SKILL.md at the
    /// project root), so AI agents in any project with the Package Releaser know how to make and release packages.
    /// On import it installs the skill when the project has none, and replaces a copy it installed earlier when the
    /// package has a different text. A copy without the "Installed by the Package Releaser" line is the user's and is
    /// never replaced automatically.
    /// </summary>
    [InitializeOnLoad]
    public static class AgentSkillInstaller
    {
        public const string SkillPath = ".claude/skills/delanord-packages/SKILL.md";
        private const string Marker = "Installed by the Package Releaser";
        private const string SessionKey = "DelanordSquares.PackageReleaser.SkillChecked";

        static AgentSkillInstaller()
        {
            if (SessionState.GetBool(SessionKey, false)) return;
            EditorApplication.delayCall += InstallIfNeeded;
        }

        /// <summary>AGENT-SKILL.md in the package folder, found from this script's location.</summary>
        public static string SourcePath
        {
            get
            {
                var guids = AssetDatabase.FindAssets(nameof(AgentSkillInstaller) + " t:MonoScript");
                foreach (var guid in guids)
                {
                    var script = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileNameWithoutExtension(script) != nameof(AgentSkillInstaller)) continue;
                    // <root>/Editor/AgentSkillInstaller.cs
                    return Path.GetDirectoryName(Path.GetDirectoryName(script))!.Replace('\\', '/') + "/AGENT-SKILL.md";
                }
                return null;
            }
        }

        [MenuItem("Tools/Delanord Squares/Install Agent Skill")]
        private static void InstallFromMenu()
        {
            if (File.Exists(SkillPath) && !File.ReadAllText(SkillPath).Contains(Marker) &&
                !EditorUtility.DisplayDialog("Install Agent Skill",
                    $"{SkillPath} has your own edits. Replace it with the package's version?", "Replace", "Cancel"))
                return;
            Debug.Log("[PackageReleaser] " + Install());
        }

        /// <summary>Copies AGENT-SKILL.md to <see cref="SkillPath"/>. Returns what it did.</summary>
        public static string Install()
        {
            var source = SourcePath;
            if (source == null || !File.Exists(source)) return "AGENT-SKILL.md not found in the Package Releaser folder.";
            Directory.CreateDirectory(Path.GetDirectoryName(SkillPath)!);
            File.WriteAllText(SkillPath, File.ReadAllText(source));
            return $"Installed the agent skill to {SkillPath}.";
        }

        private static void InstallIfNeeded()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += InstallIfNeeded; // still importing: try again later
                return;
            }

            SessionState.SetBool(SessionKey, true);
            var source = SourcePath;
            if (source == null || !File.Exists(source)) return;

            if (File.Exists(SkillPath))
            {
                var installed = File.ReadAllText(SkillPath);
                if (!installed.Contains(Marker) || installed == File.ReadAllText(source)) return;
            }

            Debug.Log("[PackageReleaser] " + Install());
        }
    }
}
