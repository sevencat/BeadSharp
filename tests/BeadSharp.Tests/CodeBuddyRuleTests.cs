using BeadSharp.Core.Agents;
using Xunit;

namespace BeadSharp.Tests;

public class CodeBuddyRuleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bds-rule-" + Guid.NewGuid().ToString("N")[..8]);

    public CodeBuddyRuleTests() => Directory.CreateDirectory(_root);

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

    private string RulePath => Path.Combine(_root, ".codebuddy", "rules", "bds.mdc");

    [Fact]
    public void Rule_path_and_recipe_are_exposed()
    {
        Assert.Equal(".codebuddy/rules/bds.mdc", AgentInstructions.PathForRecipe("codebuddy"));
        Assert.Equal(".codebuddy/rules/bds.mdc", AgentInstructions.PathForRecipe("CodeBuddy"));
        Assert.True(AgentInstructions.IsRuleRecipe("codebuddy"));
        Assert.False(AgentInstructions.IsRuleRecipe("agents"));
        Assert.Contains(AgentInstructions.Recipes, r => r.Recipe == "codebuddy");
    }

    [Fact]
    public void ApplyRule_writes_frontmatter_then_the_managed_block()
    {
        var result = AgentInstructions.ApplyRule(RulePath, AgentInstructions.CodeBuddyBody(), AgentInstructions.CodeBuddyDescription);

        Assert.Equal(AgentInstructions.ApplyResult.Created, result);
        var text = File.ReadAllText(RulePath);
        Assert.StartsWith("---\n", text);
        Assert.Contains("alwaysApply: true", text);
        Assert.Contains("enabled: true", text);
        Assert.Contains("updatedAt: ", text);
        Assert.Contains("provider: ", text);
        Assert.Contains(AgentInstructions.CodeBuddyDescription, text);

        var markerIndex = text.IndexOf(AgentInstructions.BeginMarker, StringComparison.Ordinal);
        var closingIndex = text.IndexOf("\n---", StringComparison.Ordinal);
        Assert.True(closingIndex > 0 && closingIndex < markerIndex, "the block must follow the frontmatter");
        Assert.EndsWith(AgentInstructions.EndMarker + "\n", text);
    }

    [Fact]
    public void ApplyRule_is_idempotent_and_does_not_touch_the_timestamp()
    {
        var body = AgentInstructions.CodeBuddyBody();
        AgentInstructions.ApplyRule(RulePath, body, AgentInstructions.CodeBuddyDescription);
        var first = File.ReadAllText(RulePath);

        var second = AgentInstructions.ApplyRule(RulePath, body, AgentInstructions.CodeBuddyDescription);

        Assert.Equal(AgentInstructions.ApplyResult.Unchanged, second);
        Assert.Equal(first, File.ReadAllText(RulePath));
    }

    [Fact]
    public void ApplyRule_restamps_updatedAt_when_the_body_changes()
    {
        AgentInstructions.ApplyRule(RulePath, AgentInstructions.CodeBuddyBody(), AgentInstructions.CodeBuddyDescription);
        var before = ReadUpdatedAt(File.ReadAllText(RulePath));

        Thread.Sleep(15);
        var result = AgentInstructions.ApplyRule(RulePath, AgentInstructions.CodeBuddyBody(full: true), AgentInstructions.CodeBuddyDescription);

        Assert.Equal(AgentInstructions.ApplyResult.Updated, result);
        var text = File.ReadAllText(RulePath);
        Assert.NotEqual(before, ReadUpdatedAt(text));
        Assert.Contains("详细命令参考", text);
        Assert.Equal(1, Count(text, AgentInstructions.BeginMarker));
    }

    [Fact]
    public void ApplyRule_keeps_user_content_after_the_block()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(RulePath)!);
        File.WriteAllText(RulePath, AgentInstructions.RuleFrontMatter(AgentInstructions.CodeBuddyDescription) +
                                    AgentInstructions.CodeBuddyBody() + "\n## 团队约定\n\n不要动这一行。\n");

        AgentInstructions.ApplyRule(RulePath, AgentInstructions.CodeBuddyBody(full: true), AgentInstructions.CodeBuddyDescription);

        var text = File.ReadAllText(RulePath);
        Assert.Contains("不要动这一行。", text);
        Assert.Contains("详细命令参考", text);
        Assert.Equal(1, Count(text, AgentInstructions.BeginMarker));
    }

    [Fact]
    public void RemoveRule_deletes_a_file_that_only_held_frontmatter_and_block()
    {
        AgentInstructions.ApplyRule(RulePath, AgentInstructions.CodeBuddyBody(), AgentInstructions.CodeBuddyDescription);

        Assert.True(AgentInstructions.RemoveRule(RulePath));
        Assert.False(File.Exists(RulePath));
    }

    [Fact]
    public void RemoveRule_keeps_a_file_with_user_content()
    {
        AgentInstructions.ApplyRule(RulePath, AgentInstructions.CodeBuddyBody(), AgentInstructions.CodeBuddyDescription);
        File.AppendAllText(RulePath, "\n## 团队约定\n");

        Assert.True(AgentInstructions.RemoveRule(RulePath));
        var text = File.ReadAllText(RulePath);
        Assert.Contains("## 团队约定", text);
        Assert.DoesNotContain(AgentInstructions.BeginMarker, text);
        Assert.False(AgentInstructions.Contains(RulePath));
    }

    [Fact]
    public void RemoveRule_reports_false_when_no_block_is_present()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(RulePath)!);
        File.WriteAllText(RulePath, "# hand written\n");

        Assert.False(AgentInstructions.RemoveRule(RulePath));
        Assert.Equal("# hand written\n", File.ReadAllText(RulePath));
    }

    [Fact]
    public void IsOnlyFrontMatter_only_matches_a_bare_header()
    {
        Assert.True(AgentInstructions.IsOnlyFrontMatter("---\nalwaysApply: true\n---\n"));
        Assert.False(AgentInstructions.IsOnlyFrontMatter("---\nalwaysApply: true\n---\nbody\n"));
        Assert.False(AgentInstructions.IsOnlyFrontMatter("# title\n"));
    }

    [Fact]
    public void CodeBuddy_body_describes_bds_and_the_bdsharp_directory()
    {
        var text = AgentInstructions.CodeBuddyBody();

        Assert.Contains("bds ready", text);
        Assert.Contains("`bds`", text);
        Assert.Contains(".bdsharp/issues.jsonl", text);
        Assert.Contains("bds sync --flush-only", text);
        Assert.Contains("没有 `bdsharp.db`", text);
        Assert.Contains(AgentInstructions.EndMarker, text);
    }

    private static string ReadUpdatedAt(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("updatedAt:", StringComparison.Ordinal)) return line.Trim();
        }
        return "";
    }

    private static int Count(string text, string token) => text.Split(token, StringSplitOptions.None).Length - 1;
}
