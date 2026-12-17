using System;

namespace DelanordSquares.Packages
{
    public enum VersionBump
    {
        None,
        Patch,
        Minor,
        Major
    }

    /// <summary>Minimal MAJOR.MINOR.PATCH version. Anything after a '-' or '+' is ignored.</summary>
    public readonly struct SemVer : IComparable<SemVer>
    {
        public readonly int Major;
        public readonly int Minor;
        public readonly int Patch;

        public SemVer(int major, int minor, int patch)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
        }

        public static bool TryParse(string text, out SemVer version)
        {
            version = default;
            if (string.IsNullOrWhiteSpace(text)) return false;

            text = text.Trim().TrimStart('v', 'V');
            var cut = text.IndexOfAny(new[] { '-', '+' });
            if (cut >= 0) text = text.Substring(0, cut);

            var parts = text.Split('.');
            if (parts.Length != 3) return false;
            if (!int.TryParse(parts[0], out var major) ||
                !int.TryParse(parts[1], out var minor) ||
                !int.TryParse(parts[2], out var patch)) return false;

            version = new SemVer(major, minor, patch);
            return true;
        }

        public static SemVer Parse(string text) =>
            TryParse(text, out var version) ? version : throw new FormatException($"'{text}' is not a MAJOR.MINOR.PATCH version.");

        public SemVer Bump(VersionBump bump) => bump switch
        {
            VersionBump.Major => new SemVer(Major + 1, 0, 0),
            VersionBump.Minor => new SemVer(Major, Minor + 1, 0),
            VersionBump.Patch => new SemVer(Major, Minor, Patch + 1),
            _ => this
        };

        public int CompareTo(SemVer other)
        {
            if (Major != other.Major) return Major.CompareTo(other.Major);
            if (Minor != other.Minor) return Minor.CompareTo(other.Minor);
            return Patch.CompareTo(other.Patch);
        }

        public static bool operator >(SemVer a, SemVer b) => a.CompareTo(b) > 0;
        public static bool operator <(SemVer a, SemVer b) => a.CompareTo(b) < 0;
        public static bool operator >=(SemVer a, SemVer b) => a.CompareTo(b) >= 0;
        public static bool operator <=(SemVer a, SemVer b) => a.CompareTo(b) <= 0;

        public override string ToString() => $"{Major}.{Minor}.{Patch}";
    }
}
