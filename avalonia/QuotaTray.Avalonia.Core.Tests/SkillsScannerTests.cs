using System.Text;
using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Read-only skill scanning, ported from src-tauri/src/skills.rs. Fixtures are
/// temp directories; text is synthetic.
/// </summary>
public class SkillsScannerTests
{
    private static TempDir NewHome()
    {
        var home = new TempDir();
        Directory.CreateDirectory(Path.Combine(home.Path, ".kimi-code", "skills"));
        return home;
    }

    private static void WriteSkill(string root, string id, string body)
    {
        string dir = Path.Combine(root, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "SKILL.md"), body, new UTF8Encoding(false));
    }

    [Fact]
    public void Frontmatter_name_description_and_quotes_are_parsed_with_fallbacks()
    {
        using TempDir home = NewHome();
        string kimi = Path.Combine(home.Path, ".kimi-code");
        string skills = Path.Combine(kimi, "skills");
        WriteSkill(skills, "a", "---\nname: Alpha\ndescription: \"Does things\"\n---\nbody");
        WriteSkill(skills, "b", "---\ndescription: 'Only desc'\n---\n");
        WriteSkill(skills, "c", "no frontmatter at all");
        Directory.CreateDirectory(Path.Combine(skills, "empty-no-skillmd"));
        File.WriteAllText(Path.Combine(skills, "stray-file.md"), "ignored");

        IReadOnlyList<SkillInfo> list = SkillsScanner.Scan(home.Path, kimi);

        Assert.Equal(3, list.Count);
        SkillInfo a = list.Single(s => s.Id == "a");
        Assert.Equal("Alpha", a.Name);
        Assert.Equal("Does things", a.Description);
        Assert.Equal("Kimi Code", a.Source);
        SkillInfo b = list.Single(s => s.Id == "b");
        Assert.Equal("b", b.Name);
        Assert.Equal("Only desc", b.Description);
        SkillInfo c = list.Single(s => s.Id == "c");
        Assert.Equal("c", c.Name);
        Assert.Equal(string.Empty, c.Description);
    }

    [Fact]
    public void Crlf_line_endings_parse_the_same()
    {
        using TempDir home = NewHome();
        string kimi = Path.Combine(home.Path, ".kimi-code");
        WriteSkill(Path.Combine(kimi, "skills"), "crlf",
            "---\r\nname: Windows Skill\r\ndescription: CRLF body\r\n---\r\nbody");

        IReadOnlyList<SkillInfo> list = SkillsScanner.Scan(home.Path, kimi);

        SkillInfo skill = Assert.Single(list);
        Assert.Equal("Windows Skill", skill.Name);
        Assert.Equal("CRLF body", skill.Description);
    }

    [Fact]
    public void Bom_before_the_fence_is_stripped_and_gbk_bytes_decode_lossily()
    {
        using TempDir home = NewHome();
        string kimi = Path.Combine(home.Path, ".kimi-code");
        string skills = Path.Combine(kimi, "skills");
        WriteSkill(skills, "bom", "\uFEFF---\nname: Bom\ndescription: x\n---\n");

        Directory.CreateDirectory(Path.Combine(skills, "gbk"));
        var bytes = new List<byte>();
        bytes.AddRange(Encoding.ASCII.GetBytes("---\nname: Gbk\ndescription: "));
        bytes.AddRange([0xD6, 0xD0, 0xCE, 0xC4]); // "中文" in GBK, not valid UTF-8
        bytes.AddRange(Encoding.ASCII.GetBytes("\n---\n"));
        File.WriteAllBytes(Path.Combine(skills, "gbk", "SKILL.md"), bytes.ToArray());

        IReadOnlyList<SkillInfo> list = SkillsScanner.Scan(home.Path, kimi);

        Assert.Equal(2, list.Count);
        Assert.Equal("Bom", list.Single(s => s.Id == "bom").Name);
        SkillInfo gbk = list.Single(s => s.Id == "gbk");
        Assert.Equal("Gbk", gbk.Name);
        Assert.Contains('\uFFFD', gbk.Description);
    }

    [Fact]
    public void All_three_roots_are_scanned_grouped_and_sorted()
    {
        using TempDir home = NewHome();
        string kimi = Path.Combine(home.Path, ".kimi-code");
        WriteSkill(Path.Combine(kimi, "skills"), "zeta", "---\nname: zeta\ndescription: kimi z\n---");
        WriteSkill(Path.Combine(kimi, "skills"), "beta", "---\nname: Beta\ndescription: kimi b\n---");
        WriteSkill(Path.Combine(home.Path, ".agents", "skills"), "alpha", "---\nname: alpha\ndescription: agent a\n---");
        string pluginSkills = Path.Combine(kimi, "plugins", "managed", "demo-plugin", "skills");
        WriteSkill(pluginSkills, "p1", "---\nname: Plugin One\ndescription: from plugin\n---");
        // A managed directory with no skills subdir contributes nothing.
        Directory.CreateDirectory(Path.Combine(kimi, "plugins", "managed", "empty-plugin"));

        IReadOnlyList<SkillInfo> list = SkillsScanner.Scan(home.Path, kimi);

        // Source groups in ordinal order: Agents, Kimi Code, Plugin: demo-plugin.
        Assert.Equal(
            ["Agents", "Kimi Code", "Kimi Code", "Plugin: demo-plugin"],
            list.Select(s => s.Source).ToArray());
        // Within a group: case-insensitive name order.
        Assert.Equal(["alpha", "Beta", "zeta"], list.Take(3).Select(s => s.Name).ToArray());
        Assert.Equal("from plugin", list[^1].Description);
    }

    [Fact]
    public void Kimi_home_override_env_is_honoured()
    {
        using TempDir home = NewHome();
        using TempDir external = new();
        WriteSkill(Path.Combine(external.Path, "skills"), "ext", "---\nname: External\ndescription: from override\n---");

        IReadOnlyList<SkillInfo> list = SkillsScanner.Scan(
            home.Path,
            kimiHomeDirectory: null,
            getEnvironmentVariable: name => name == SkillsScanner.KimiHomeEnvironmentVariable ? external.Path : null);

        SkillInfo skill = Assert.Single(list);
        Assert.Equal("External", skill.Name);
        Assert.Equal("Kimi Code", skill.Source);
    }

    [Fact]
    public void Missing_roots_or_missing_home_yield_an_empty_list()
    {
        using TempDir empty = new();

        Assert.Empty(SkillsScanner.Scan(empty.Path, Path.Combine(empty.Path, "nope")));
        Assert.Empty(SkillsScanner.Scan(
            homeDirectory: null,
            kimiHomeDirectory: null,
            getEnvironmentVariable: _ => null));
    }

    [Fact]
    public void Only_the_first_4kib_are_read_for_frontmatter()
    {
        using TempDir home = NewHome();
        string kimi = Path.Combine(home.Path, ".kimi-code");
        string skills = Path.Combine(kimi, "skills");
        // The fence opens immediately, then the description line pad pushes
        // name: beyond byte 4096 so the fallback id must win.
        var body = new StringBuilder("---\ndescription: " + new string('x', 4096) + "\nname: Late\n---\n");
        WriteSkill(skills, "late-id", body.ToString());

        IReadOnlyList<SkillInfo> list = SkillsScanner.Scan(home.Path, kimi);

        SkillInfo skill = Assert.Single(list);
        Assert.Equal("late-id", skill.Name);
        Assert.StartsWith("xxx", skill.Description);
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "qt-skills-test-" + Guid.NewGuid().ToString("N"));

        public TempDir() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception)
            {
                // Best-effort cleanup.
            }
        }
    }
}
