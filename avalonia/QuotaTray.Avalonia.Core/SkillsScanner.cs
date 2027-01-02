using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace QuotaTray.Avalonia.Core;

/// <summary>One read-only skill row (mirrors src-tauri/src/skills.rs::SkillInfo).</summary>
public sealed record SkillInfo(string Id, string Name, string Description, string Source);

/// <summary>
/// Read-only Kimi Code skill scanner, a port of src-tauri/src/skills.rs: scan
/// &lt;dir&gt;/&lt;id&gt;/SKILL.md in three roots and parse the first 4 KiB of
/// YAML frontmatter for name/description. No writes, no watchers, no polling;
/// the caller caches the list. User-supplied text is plain data.
/// </summary>
public static class SkillsScanner
{
    public const string KimiHomeEnvironmentVariable = "KIMI_CODE_HOME";
    public const int FrontmatterLimit = 4096;

    public static IReadOnlyList<SkillInfo> Scan(
        string? homeDirectory = null,
        string? kimiHomeDirectory = null,
        Func<string, string?>? getEnvironmentVariable = null)
    {
        Func<string, string?> lookup = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
        string? home = homeDirectory ?? ResolveHome(lookup);
        if (string.IsNullOrEmpty(home))
        {
            return Array.Empty<SkillInfo>();
        }

        string kimi = kimiHomeDirectory ?? ResolveKimiHome(home, lookup);
        var output = new List<SkillInfo>();
        Collect(Path.Combine(kimi, "skills"), "Kimi Code", output);
        Collect(Path.Combine(home, ".agents", "skills"), "Agents", output);

        // Managed plugins: <kimi>/plugins/managed/<plugin>/skills/<id>/
        string plugins = Path.Combine(kimi, "plugins", "managed");
        try
        {
            if (Directory.Exists(plugins))
            {
                foreach (string pluginDir in Directory.EnumerateDirectories(plugins))
                {
                    string pluginName = Path.GetFileName(pluginDir);
                    if (string.IsNullOrEmpty(pluginName))
                    {
                        continue;
                    }

                    Collect(Path.Combine(pluginDir, "skills"), "Plugin: " + pluginName, output);
                }
            }
        }
        catch (Exception)
        {
            // An unreadable plugins directory contributes nothing.
        }

        return output
            .OrderBy(skill => skill.Source, StringComparer.Ordinal)
            .ThenBy(skill => skill.Name.ToLowerInvariant(), StringComparer.Ordinal)
            .ToList();
    }

    private static void Collect(string directory, string source, List<SkillInfo> output)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            foreach (string path in Directory.EnumerateDirectories(directory))
            {
                string id = Path.GetFileName(path);
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                string skillMd = Path.Combine(path, "SKILL.md");
                if (!File.Exists(skillMd))
                {
                    continue;
                }

                (string? name, string? description) = ParseFrontmatter(skillMd);
                output.Add(new SkillInfo(
                    id,
                    name ?? id,
                    description ?? string.Empty,
                    source));
            }
        }
        catch (Exception)
        {
            // A missing or unreadable root contributes nothing, like read_dir().
        }
    }

    /// <summary>
    /// Parse name/description from the YAML frontmatter. Only the first 4 KiB
    /// are read; lossy UTF-8 tolerates a cut multi-byte char and GBK bytes, and
    /// a BOM before the fence is stripped. Deliberately a line parser, not a
    /// YAML crate: same known limits as the Rust original.
    /// </summary>
    internal static (string? Name, string? Description) ParseFrontmatter(string path)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[FrontmatterLimit];
            int read = 0;
            while (read < buffer.Length)
            {
                int chunk = stream.Read(buffer, read, buffer.Length - read);
                if (chunk <= 0)
                {
                    break;
                }

                read += chunk;
            }

            string head = Encoding.UTF8.GetString(buffer, 0, read);
            string[] lines = head.Split('\n');
            if (lines.Length == 0)
            {
                return (null, null);
            }

            string first = lines[0].Trim().TrimStart('\uFEFF');
            if (first != "---")
            {
                return (null, null);
            }

            string? name = null;
            string? description = null;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r').TrimEnd();
                if (line.Trim() == "---")
                {
                    break;
                }

                int colon = line.IndexOf(':');
                if (colon < 0)
                {
                    continue;
                }

                string key = line[..colon].Trim();
                string value = line[(colon + 1)..].Trim().Trim('"').Trim('\'');
                if (key == "name" && name is null)
                {
                    name = value;
                }
                else if (key == "description" && description is null)
                {
                    description = value;
                }
            }

            return (name, description);
        }
        catch (Exception)
        {
            return (null, null);
        }
    }

    private static string? ResolveHome(Func<string, string?> lookup)
    {
        string? profile = lookup("USERPROFILE");
        if (!string.IsNullOrEmpty(profile))
        {
            return profile;
        }

        string? drive = lookup("HOMEDRIVE");
        string? path = lookup("HOMEPATH");
        if (!string.IsNullOrEmpty(drive) && !string.IsNullOrEmpty(path))
        {
            return drive + path;
        }

        return null;
    }

    private static string ResolveKimiHome(string home, Func<string, string?> lookup)
    {
        string? overridePath = lookup(KimiHomeEnvironmentVariable);
        if (!string.IsNullOrEmpty(overridePath))
        {
            return overridePath;
        }

        return Path.Combine(home, ".kimi-code");
    }
}
