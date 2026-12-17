using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DelanordSquares.Packages
{
    /// <summary>UI over <see cref="PackageReleaser"/>: release home packages, install and update the others.</summary>
    public class PackageReleaserWindow : EditorWindow
    {
        private List<PackageManifest> _local = new List<PackageManifest>();
        private List<RemoteRelease> _remote = new List<RemoteRelease>();
        private string _remoteStatus = "Not loaded yet.";

        private ScrollView _content;
        private Label _ghLabel;

        [MenuItem("Tools/Delanord Squares/Package Releaser")]
        public static void Open()
        {
            var window = GetWindow<PackageReleaserWindow>();
            window.titleContent = new GUIContent("Package Releaser");
            window.minSize = new Vector2(460, 320);
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.paddingLeft = root.style.paddingRight = 6;
            root.style.paddingTop = 6;

            var repoRow = Row();
            var repoField = new TextField("GitHub repository") { value = PackageReleaserSettings.Repository, isDelayed = true, tooltip = "owner/repo. Each package gets its own repository under this owner (owner/com.delanordsquares.x); this repo is the legacy shared one, still published to for projects on Package Releaser 0.5 or older." };
            repoField.style.flexGrow = 1;
            repoField.RegisterValueChangedCallback(e =>
            {
                PackageReleaserSettings.Repository = e.newValue;
                RefreshAll();
            });
            repoRow.Add(repoField);
            repoRow.Add(new Button(RefreshAll) { text = "Refresh" });
            root.Add(repoRow);

            _ghLabel = new Label();
            _ghLabel.style.marginLeft = 3;
            _ghLabel.style.marginBottom = 4;
            _ghLabel.style.whiteSpace = WhiteSpace.Normal;
            root.Add(_ghLabel);

            _content = new ScrollView();
            _content.style.flexGrow = 1;
            root.Add(_content);

            RefreshAll();
        }

        private void RefreshAll()
        {
            _local = PackageReleaser.FindLocal();
            _remote = new List<RemoteRelease>();

            if (!PackageReleaserSettings.HasRepository)
            {
                _remoteStatus = "Set the repository (owner/repo) to release and install packages.";
            }
            else if (!GitHubCli.IsSignedIn(out var ghMessage))
            {
                _remoteStatus = ghMessage;
            }
            else
            {
                try
                {
                    _remote = PackageReleaser.ListRemote();
                    _remoteStatus = $"gh signed in. {_remote.Count} release(s) on {PackageReleaserSettings.Repository}.";
                }
                catch (Exception e)
                {
                    _remoteStatus = e.Message;
                }
            }

            Rebuild();
        }

        private void Rebuild()
        {
            if (_content == null) return;
            _ghLabel.text = _remoteStatus;
            _content.Clear();

            _content.Add(Header("In this project"));
            var outdated = PackageReleaser.Outdated(_remote);
            if (outdated.Count > 0)
                _content.Add(new Button(() => Run("Updating all", PackageReleaser.UpdateAll))
                {
                    text = $"Update all ({outdated.Count})",
                    tooltip = string.Join("\n", outdated.Select(o => $"{o.local.displayName} {o.local.version} -> {o.latest.Version}")),
                });
            if (_local.Count == 0) _content.Add(Note("No Delanord Squares package (package.json) found in Assets/ or Packages/."));
            foreach (var manifest in _local) _content.Add(LocalCard(manifest));

            var notInstalled = _remote.Select(r => r.PackageName).Distinct()
                .Where(n => _local.All(m => m.name != n)).ToList();
            _content.Add(Header("On GitHub, not in this project"));
            if (notInstalled.Count == 0) _content.Add(Note("Nothing else to install."));
            foreach (var name in notInstalled) _content.Add(RemoteCard(name));

            _content.Add(CreateSection());
        }

        // CARDS ---------------------------------------------------------------------------------

        private VisualElement LocalCard(PackageManifest manifest)
        {
            var card = Card();
            var isHome = PackageReleaserSettings.IsHome(manifest.name);
            var latest = _remote.FirstOrDefault(r => r.PackageName == manifest.name
                && (!manifest.IsGit || r.Repository == PackageRepository.For(manifest.name)));
            var hasGitRelease = _remote.Any(r => r.PackageName == manifest.name && r.Repository == PackageRepository.For(manifest.name));

            var title = Row();
            title.Add(Bold($"{manifest.displayName}  {manifest.version}"));
            title.Add(manifest.IsGit ? Badge("git URL", new Color(0.45f, 0.3f, 0.5f))
                : manifest.IsEmbedded
                ? Badge("embedded", new Color(0.5f, 0.4f, 0.2f))
                : Badge(isHome ? "home" : "installed", isHome ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.3f, 0.35f, 0.5f)));
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            title.Add(spacer);
            var homeToggle = new Toggle("Home") { value = isHome, tooltip = "Home = this project holds the source. Only home packages can be released; Install never overwrites them." };
            homeToggle.RegisterValueChangedCallback(e =>
            {
                PackageReleaserSettings.SetHome(manifest.name, e.newValue);
                Rebuild();
            });
            title.Add(homeToggle);
            card.Add(title);

            card.Add(Note($"{manifest.name}  ·  {manifest.FolderPath}  ·  latest on GitHub: {latest?.Version ?? "none"}"));
            if (!string.IsNullOrEmpty(manifest.description)) card.Add(Note(manifest.description));
            if (manifest.dependencies.Length > 0)
                card.Add(Note("Needs: " + string.Join(", ", manifest.dependencies.Select(d => $"{PackageManifest.ToShortName(d.name)} ≥ {d.version}"))));

            if (manifest.IsGit)
            {
                card.Add(Note($"Installed by the Package Manager from {manifest.GitUrl} (read-only)."));
                if (latest != null && SemVer.TryParse(manifest.version, out var gitVersion) && latest.SemVer > gitVersion)
                    card.Add(new Button(() => Run("Updating", () => PackageReleaser.Install(manifest.name, latest.Version)))
                        { text = $"Update to {latest.Version}" });
            }
            else if (manifest.IsEmbedded)
            {
                card.Add(Note("Embedded package (git submodule or local folder): version it with git."));
            }
            else if (isHome)
            {
                card.Add(Note($"Source: github.com/{PackageRepository.For(manifest.name)}"));
                var pushRow = Row();
                var message = new TextField { tooltip = "Commit message: what changed. Push sends the source to the package's repository without changing the version." };
                message.style.flexGrow = 1;
                pushRow.Add(message);
                pushRow.Add(new Button(() => Run("Pushing", () => PackageReleaser.Push(manifest.name, message.value))) { text = "Push" });
                card.Add(pushRow);

                var bump = new EnumField("Bump", VersionBump.Patch);
                var notes = new TextField("Notes") { multiline = true, tooltip = "One change per line. Goes into CHANGELOG.md and the GitHub release." };
                notes.style.minHeight = 38;
                card.Add(bump);
                card.Add(notes);

                var buttons = Row();
                buttons.Add(new Button(() => Run("Releasing", () =>
                    PackageReleaser.Release(manifest.name, (VersionBump)bump.value, notes.value))) { text = "Release" });
                buttons.Add(new Button(() => Run("Exporting", () =>
                {
                    var file = PackageReleaser.Export(manifest.name);
                    EditorUtility.RevealInFinder(file);
                    return "Exported " + file;
                })) { text = "Export only" });
                card.Add(buttons);
            }
            else
            {
                var row = Row();
                if (latest != null && SemVer.TryParse(manifest.version, out var localVersion) && latest.SemVer > localVersion)
                    row.Add(new Button(() => Run("Updating", () => PackageReleaser.Install(manifest.name, latest.Version)))
                        { text = $"Update to {latest.Version}" });
                if (hasGitRelease)
                    row.Add(new Button(() => Run("Switching", () => PackageReleaser.InstallGit(manifest.name)))
                    {
                        text = "Switch to git URL",
                        tooltip = $"Remove this copy and let the Package Manager install {PackageRepository.GitUrl(manifest.name)} at its latest tag instead."
                    });
                if (row.childCount > 0) card.Add(row);
            }

            return card;
        }

        private VisualElement RemoteCard(string packageName)
        {
            var card = Card();
            var versions = _remote.Where(r => r.PackageName == packageName).Select(r => r.Version).ToList();

            var row = Row();
            row.Add(Bold(packageName));
            var popup = new PopupField<string>(versions, 0);
            popup.style.minWidth = 80;
            row.Add(popup);
            row.Add(new Button(() => Run("Installing", () => PackageReleaser.Install(packageName, popup.value)))
                { text = "Install", tooltip = "Import the .unitypackage into Assets/Plugins/DelanordSquares." });
            var gitButton = new Button(() => Run("Installing", () => PackageReleaser.InstallGit(packageName, popup.value)))
            {
                text = "Install (git URL)",
                tooltip = $"Let the Package Manager install {PackageRepository.GitUrl(packageName)}#v<version> (read-only, in Library/PackageCache). Needs a version tagged on the package's own repository."
            };
            void UpdateGitButton() => gitButton.SetEnabled(_remote.Any(r => r.PackageName == packageName && r.Version == popup.value
                && r.Repository == PackageRepository.For(packageName)));
            popup.RegisterValueChangedCallback(_ => UpdateGitButton());
            UpdateGitButton();
            row.Add(gitButton);
            card.Add(row);
            return card;
        }

        private VisualElement CreateSection()
        {
            var foldout = new Foldout { text = "New package", value = false };
            foldout.style.marginTop = 8;

            var shortName = new TextField("Name") { tooltip = "lowercase-with-dashes; becomes com.delanordsquares.<name>" };
            var displayName = new TextField("Display name");
            var description = new TextField("Description");
            foldout.Add(shortName);
            foldout.Add(displayName);
            foldout.Add(description);
            foldout.Add(new Button(() => Run("Creating", () =>
                PackageReleaser.Create(shortName.value, displayName.value, description.value))) { text = "Create in " + PackageReleaserSettings.PackagesRoot });
            return foldout;
        }

        // HELPERS -------------------------------------------------------------------------------

        private void Run(string title, Func<string> action)
        {
            try
            {
                EditorUtility.DisplayProgressBar("Package Releaser", title + "…", 0.5f);
                var result = action();
                Debug.Log("[PackageReleaser] " + result);
                EditorUtility.ClearProgressBar();
                EditorUtility.DisplayDialog("Package Releaser", result, "OK");
            }
            catch (Exception e)
            {
                EditorUtility.ClearProgressBar();
                Debug.LogError("[PackageReleaser] " + e.Message);
                EditorUtility.DisplayDialog("Package Releaser", e.Message, "OK");
            }

            RefreshAll();
        }

        private static VisualElement Row()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            return row;
        }

        private static VisualElement Card()
        {
            var card = new VisualElement();
            card.style.marginBottom = 6;
            card.style.paddingLeft = card.style.paddingRight = 6;
            card.style.paddingTop = card.style.paddingBottom = 4;
            card.style.backgroundColor = new Color(0, 0, 0, 0.12f);
            card.style.borderTopLeftRadius = card.style.borderTopRightRadius =
                card.style.borderBottomLeftRadius = card.style.borderBottomRightRadius = 4;
            return card;
        }

        private static Label Header(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.fontSize = 13;
            label.style.marginTop = 6;
            label.style.marginBottom = 4;
            return label;
        }

        private static Label Bold(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginRight = 6;
            return label;
        }

        private static Label Note(string text)
        {
            var label = new Label(text);
            label.style.opacity = 0.75f;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginLeft = 3;
            return label;
        }

        private static Label Badge(string text, Color color)
        {
            var label = new Label(text);
            label.style.backgroundColor = color;
            label.style.color = Color.white;
            label.style.fontSize = 10;
            label.style.paddingLeft = label.style.paddingRight = 4;
            label.style.borderTopLeftRadius = label.style.borderTopRightRadius =
                label.style.borderBottomLeftRadius = label.style.borderBottomRightRadius = 3;
            return label;
        }
    }
}
