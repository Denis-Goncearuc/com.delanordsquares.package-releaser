using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;

namespace DelanordSquares.Packages
{
    /// <summary>
    /// Runs the GitHub CLI (gh). gh does the sign-in, so this tool never stores a token.
    /// Install it once with: winget install GitHub.cli, then: gh auth login
    /// </summary>
    public static class GitHubCli
    {
        private const string ExecutablePrefKey = "DelanordSquares.PackageReleaser.GhPath";
        private const int DefaultTimeoutMs = 120_000;

        public readonly struct Result
        {
            public readonly int ExitCode;
            public readonly string Output;
            public readonly string Error;

            public Result(int exitCode, string output, string error)
            {
                ExitCode = exitCode;
                Output = output;
                Error = error;
            }

            public bool Success => ExitCode == 0;

            public Result ThrowIfFailed(string what)
            {
                if (!Success) throw new Exception($"{what} failed (exit {ExitCode}): {Error.Trim()} {Output.Trim()}".Trim());
                return this;
            }
        }

        /// <summary>Optional full path to gh.exe, for when gh isn't on the PATH Unity was started with.</summary>
        public static string ExecutableOverride
        {
            get => EditorPrefs.GetString(ExecutablePrefKey, "");
            set => EditorPrefs.SetString(ExecutablePrefKey, value ?? "");
        }

        /// <summary>The gh executable to run, or null when it can't be found.</summary>
        public static string Executable
        {
            get
            {
                if (!string.IsNullOrEmpty(ExecutableOverride) && File.Exists(ExecutableOverride)) return ExecutableOverride;

                var exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? "gh.exe" : "gh";

                // Unity keeps the PATH it was started with, so gh installed later is found here instead.
                var candidates = (Environment.GetEnvironmentVariable("PATH") ?? "")
                    .Split(Path.PathSeparator)
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .Select(p => Path.Combine(p.Trim(), exe))
                    .Concat(new[]
                    {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", exe),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "GitHub CLI", exe),
                        "/opt/homebrew/bin/gh",
                        "/usr/local/bin/gh"
                    });

                return candidates.FirstOrDefault(File.Exists);
            }
        }

        public static bool IsInstalled => Executable != null;

        /// <summary>True when gh is installed and signed in to github.com.</summary>
        public static bool IsSignedIn(out string message)
        {
            if (!IsInstalled)
            {
                message = "GitHub CLI not found. Install it (winget install GitHub.cli), then run: gh auth login";
                return false;
            }

            var result = Run(new[] { "auth", "status", "--hostname", "github.com" }, 30_000);
            message = result.Success ? "gh signed in" : "gh is not signed in. Run in a terminal: gh auth login";
            return result.Success;
        }

        public static Result Run(string[] args, int timeoutMs = DefaultTimeoutMs)
        {
            var exe = Executable ?? throw new Exception("GitHub CLI (gh) not found. Install it: winget install GitHub.cli, then run: gh auth login");
            return Execute(exe, args, timeoutMs, null, info =>
            {
                info.EnvironmentVariables["GH_PROMPT_DISABLED"] = "1";
                info.EnvironmentVariables["NO_COLOR"] = "1";
                info.EnvironmentVariables["GH_NO_UPDATE_NOTIFIER"] = "1";
            });
        }

        /// <summary>Runs a command-line program without a window and returns its exit code and output.</summary>
        public static Result Execute(string exe, string[] args, int timeoutMs, string workingDirectory, Action<ProcessStartInfo> configure = null)
        {
            var info = new ProcessStartInfo(exe, string.Join(" ", args.Select(Quote)))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = workingDirectory ?? Directory.GetCurrentDirectory()
            };
            configure?.Invoke(info);

            using var process = Process.Start(info) ?? throw new Exception($"Could not start {Path.GetFileName(exe)}.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(); } catch { /* already gone */ }
                throw new TimeoutException($"{Path.GetFileName(exe)} {string.Join(" ", args)} did not finish in {timeoutMs / 1000}s.");
            }

            process.WaitForExit();
            return new Result(process.ExitCode, output.Result, error.Result);
        }

        private static string Quote(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return "\"\"";
            if (arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;

            // Windows argv rules: backslashes before a quote are doubled, quotes are escaped.
            var sb = new StringBuilder("\"");
            var slashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { sb.Append('\\', slashes * 2 + 1).Append('"'); slashes = 0; continue; }
                sb.Append('\\', slashes).Append(c);
                slashes = 0;
            }
            sb.Append('\\', slashes * 2).Append('"');
            return sb.ToString();
        }
    }
}
