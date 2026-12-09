using BeadSharp.Core.Agents;
using BeadSharp.Core.Support;
using Xunit;

namespace BeadSharp.Tests;

public class AgentInstructionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bds-agents-" + Guid.NewGuid().ToString("N")[..8]);

    public AgentInstructionsTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Apply_creates_the_file_with_a_marker_block()
    {
        var path = Path.Combine(_root, "AGENTS.md");

        var result = AgentInstructions.Apply(path, AgentInstructions.Snippet());

        Assert.Equal(AgentInstructions.ApplyResult.Created, result);
        var text = File.ReadAllText(path);
        Assert.StartsWith(AgentInstructions.BeginMarker, text);
        Assert.EndsWith(AgentInstructions.EndMarker + "\n", text);
        Assert.True(AgentInstructions.Contains(path));
    }

    [Fact]
    public void Apply_is_idempotent()
    {
        var path = Path.Combine(_root, "AGENTS.md");
        var body = AgentInstructions.Snippet();

        AgentInstructions.Apply(path, body);
        var result = AgentInstructions.Apply(path, body);

        Assert.Equal(AgentInstructions.ApplyResult.Unchanged, result);
    }

    [Fact]
    public void Apply_preserves_hand_written_content_around_the_block()
    {
        var path = Path.Combine(_root, "AGENTS.md");
        File.WriteAllText(path, "# My project\n\nKeep this line.\n");

        AgentInstructions.Apply(path, AgentInstructions.Snippet());
        var withBlock = File.ReadAllText(path);
        Assert.StartsWith("# My project", withBlock);
        Assert.Contains("Keep this line.", withBlock);
        Assert.Contains(AgentInstructions.BeginMarker, withBlock);

        AgentInstructions.Apply(path, AgentInstructions.Full());
        var replaced = File.ReadAllText(path);
        Assert.StartsWith("# My project", replaced);
        Assert.Contains("Keep this line.", replaced);
        Assert.Equal(1, Split(replaced, AgentInstructions.BeginMarker));
        Assert.Contains("| `bds create", replaced);
    }

    [Fact]
    public void Remove_strips_the_block_and_keeps_user_text()
    {
        var path = Path.Combine(_root, "AGENTS.md");
        File.WriteAllText(path, "# My project\n");
        AgentInstructions.Apply(path, AgentInstructions.Snippet());

        Assert.True(AgentInstructions.Remove(path));
        Assert.Equal("# My project\n", File.ReadAllText(path).TrimEnd() + "\n");
        Assert.False(AgentInstructions.Contains(path));
    }

    [Fact]
    public void Remove_deletes_a_file_that_only_held_the_block()
    {
        var path = Path.Combine(_root, "AGENTS.md");
        AgentInstructions.Apply(path, AgentInstructions.Snippet());

        Assert.True(AgentInstructions.Remove(path));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Remove_reports_false_when_nothing_is_managed()
    {
        var path = Path.Combine(_root, "AGENTS.md");
        File.WriteAllText(path, "# untouched\n");

        Assert.False(AgentInstructions.Remove(path));
        Assert.Equal("# untouched\n", File.ReadAllText(path));
    }

    [Fact]
    public void Snippet_points_at_ready_prime_and_sync()
    {
        var text = AgentInstructions.Snippet();

        Assert.Contains("`bds ready`", text);
        Assert.Contains("`bds prime`", text);
        Assert.Contains("`bds sync --flush-only`", text);
        Assert.Contains(".bdsharp/", text);
        Assert.Contains("快捷执行指令", text);
        Assert.Contains("## Git 约定（只暂存，不提交）", text);
        Assert.Contains("`git add`", text);
        Assert.Contains("## 非交互式命令", text);
        Assert.Contains("上下文消耗预警", text);
        Assert.Contains("发现隐藏依赖", text);
        Assert.Contains("--type discovered-from", text);
        Assert.Contains("远程模式", text);
        Assert.Contains("没有 `bdsharp.db`", text);
        Assert.DoesNotContain(".beads/", text);
    }

    [Fact]
    public void Full_profile_covers_the_command_reference()
    {
        var text = AgentInstructions.Full();

        Assert.Contains("### 依赖（Dependencies）", text);
        Assert.Contains("bds dep add <被阻塞ID> <阻塞ID>", text);
        Assert.Contains("`0` 紧急（最高）", text);
        Assert.Contains("## Git 约定（只暂存，不提交）", text);
        Assert.Contains("## 每个任务的收尾清单", text);
        Assert.Contains(AgentInstructions.EndMarker, text);
    }

    [Fact]
    public void Recipes_are_unique_and_include_agents_md()
    {
        var paths = AgentInstructions.Recipes.Select(r => r.Path).ToList();
        Assert.Equal(paths.Count, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("AGENTS.md", AgentInstructions.PathForRecipe("agents"));
        Assert.NotNull(AgentInstructions.PathForRecipe("Agents"));
        Assert.Null(AgentInstructions.PathForRecipe("nope"));
    }

    [Fact]
    public void NormalizeRelativePath_rejects_paths_outside_the_workspace()
    {
        Assert.Equal("AGENTS.md", AgentInstructions.NormalizeRelativePath(""));
        Assert.Equal("docs/AGENTS.md", AgentInstructions.NormalizeRelativePath("docs\\AGENTS.md"));

        Assert.Throws<BeadException>(() => AgentInstructions.NormalizeRelativePath("../AGENTS.md"));
        Assert.Throws<BeadException>(() => AgentInstructions.NormalizeRelativePath("C:\\AGENTS.md"));
    }

    private static int Split(string text, string token) =>
        text.Split(token, StringSplitOptions.None).Length - 1;
}
