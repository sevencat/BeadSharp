using BeadSharp.Core;
using BeadSharp.Core.Agents;
using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal static partial class Commands
{
    private static readonly FlagSet OnboardFlags = new FlagSet()
        .Bool("full")
        .Bool("json")
        .Bool("help", "h");

    /// <summary>Resolves the configured agent file relative to the workspace (falls back to AGENTS.md).</summary>
    private static (string Root, string AgentsFile) ResolveAgentsTarget(GlobalOptions options)
    {
        var workspace = Workspace.Find(options.Directory, options.DbPath);
        if (workspace is null)
        {
            var root = Path.GetFullPath(options.Directory ?? Directory.GetCurrentDirectory());
            return (root, AgentInstructions.DefaultFileName);
        }
        return (workspace.Root, workspace.AgentsFile);
    }

    private static int Onboard(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, OnboardFlags);
        if (args.Flag("help"))
        {
            Help.Onboard();
            return 0;
        }

        var (_, agentsFile) = ResolveAgentsTarget(options);
        var full = args.Flag("full");
        var content = AgentInstructions.Body(full);

        if (options.Json)
        {
            Out.Json(new AgentSnippetDto
            {
                File = agentsFile,
                Profile = full ? "full" : "minimal",
                Content = content
            });
            return 0;
        }

        Console.Write(content);
        return 0;
    }

    private static readonly FlagSet SetupFlags = new FlagSet()
        .Bool("list")
        .Bool("print")
        .Value("output", "o")
        .Bool("check")
        .Bool("remove")
        .Bool("full")
        .Value("agents-file")
        .Bool("help", "h");

    private static int Setup(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, SetupFlags);
        if (args.Flag("help"))
        {
            Help.Setup();
            return 0;
        }

        var (root, configuredAgentsFile) = ResolveAgentsTarget(options);
        var full = args.Flag("full");
        var recipe = args.First ?? "agents";
        var isRule = AgentInstructions.IsRuleRecipe(recipe);
        var body = isRule ? AgentInstructions.CodeBuddyBody(full) : AgentInstructions.Body(full);
        var printable = isRule
            ? AgentInstructions.RuleFrontMatter(AgentInstructions.CodeBuddyDescription) + body
            : body;

        if (args.Flag("list"))
        {
            var recipes = AgentInstructions.Recipes.Select(r => new AgentRecipeDto
            {
                Recipe = r.Recipe,
                Path = r.Path,
                Description = r.Description,
                Installed = AgentInstructions.Contains(Path.Combine(root, r.Path))
            }).ToList();

            if (options.Json)
            {
                Out.ArrayJson(recipes);
                return 0;
            }

            foreach (var entry in recipes)
            {
                var mark = entry.Installed ? "installed" : "         ";
                Console.WriteLine($"{entry.Recipe,-10} {mark} {entry.Path,-40} {entry.Description}");
            }
            return 0;
        }

        if (args.Flag("print"))
        {
            Console.Write(printable);
            return 0;
        }

        string target;
        if (args.Get("output") is { } custom) target = custom;
        else if (args.Get("agents-file") is { } agentsFile) target = AgentInstructions.NormalizeRelativePath(agentsFile);
        else if (recipe.Equals("agents", StringComparison.OrdinalIgnoreCase)) target = configuredAgentsFile;
        else target = AgentInstructions.PathForRecipe(recipe)
            ?? throw new BeadException(
                $"unknown recipe '{recipe}'. Known: {string.Join(", ", AgentInstructions.Recipes.Select(r => r.Recipe))}",
                2, "invalid");

        var path = Path.IsPathRooted(target)
            ? target
            : Path.Combine(root, target.Replace('/', Path.DirectorySeparatorChar));

        if (args.Flag("check"))
        {
            var installed = AgentInstructions.Contains(path);
            if (options.Json)
            {
                Out.Json(new AgentRecipeDto
                {
                    Recipe = recipe,
                    Path = path,
                    Description = installed ? "installed" : "missing",
                    Installed = installed
                });
                return installed ? 0 : 1;
            }
            Console.WriteLine(installed ? $"installed   {path}" : $"missing     {path}");
            return installed ? 0 : 1;
        }

        if (args.Flag("remove"))
        {
            var removed = isRule ? AgentInstructions.RemoveRule(path) : AgentInstructions.Remove(path);
            if (options.Json)
            {
                Out.Json(new AgentRecipeDto { Recipe = recipe, Path = path, Installed = false, Description = removed ? "removed" : "not installed" });
                return removed ? 0 : 1;
            }
            Console.WriteLine(removed
                ? $"Removed bds {(isRule ? "rule" : "instructions")} from {path}"
                : $"No bds {(isRule ? "rule" : "instructions")} in {path}");
            return removed ? 0 : 1;
        }

        if (options.ReadOnly) throw new BeadException("read-only mode: write operations are blocked", 1, "readonly");

        var result = isRule
            ? AgentInstructions.ApplyRule(path, body, AgentInstructions.CodeBuddyDescription)
            : AgentInstructions.Apply(path, body);
        if (options.Json)
        {
            Out.Json(new AgentRecipeDto
            {
                Recipe = recipe,
                Path = path,
                Installed = true,
                Description = result.ToString().ToLowerInvariant()
            });
            return 0;
        }

        Console.WriteLine(result switch
        {
            AgentInstructions.ApplyResult.Created => $"Created {path}",
            AgentInstructions.ApplyResult.Updated => $"Updated {path}",
            _ => $"Already up to date: {path}"
        });
        return 0;
    }

    private static readonly FlagSet CodeBuddyFlags = new FlagSet()
        .Value("path")
        .Bool("print")
        .Bool("check")
        .Bool("remove")
        .Bool("full")
        .Bool("json")
        .Bool("help", "h");

    /// <summary>
    /// Writes the CodeBuddy rule (`.codebuddy/rules/bds.mdc`) with a YAML frontmatter header,
    /// matching the hand-written rules under `.codebuddy/rules/`.
    /// </summary>
    private static int CodeBuddy(List<string> rest, GlobalOptions options)
    {
        var args = Args.Parse(rest, CodeBuddyFlags);
        if (args.Flag("help"))
        {
            Help.CodeBuddy();
            return 0;
        }

        var (root, _) = ResolveAgentsTarget(options);
        var recipe = AgentInstructions.CodeBuddyRecipe;
        var full = args.Flag("full");
        var body = AgentInstructions.CodeBuddyBody(full);

        if (args.Flag("print"))
        {
            Console.Write(AgentInstructions.RuleFrontMatter(AgentInstructions.CodeBuddyDescription) + body);
            return 0;
        }

        var target = args.Get("path") ?? AgentInstructions.CodeBuddyRulePath;
        var path = Path.IsPathRooted(target)
            ? target
            : Path.Combine(root, AgentInstructions.NormalizeRelativePath(target).Replace('/', Path.DirectorySeparatorChar));

        if (args.Flag("check"))
        {
            var installed = AgentInstructions.Contains(path);
            if (options.Json)
            {
                Out.Json(new AgentRecipeDto
                {
                    Recipe = recipe,
                    Path = path,
                    Description = installed ? "installed" : "missing",
                    Installed = installed
                });
                return installed ? 0 : 1;
            }
            Console.WriteLine(installed ? $"installed   {path}" : $"missing     {path}");
            return installed ? 0 : 1;
        }

        if (args.Flag("remove"))
        {
            var removed = AgentInstructions.RemoveRule(path);
            if (options.Json)
            {
                Out.Json(new AgentRecipeDto { Recipe = recipe, Path = path, Installed = false, Description = removed ? "removed" : "not installed" });
                return removed ? 0 : 1;
            }
            Console.WriteLine(removed ? $"Removed bds rule from {path}" : $"No bds rule in {path}");
            return removed ? 0 : 1;
        }

        if (options.ReadOnly) throw new BeadException("read-only mode: write operations are blocked", 1, "readonly");

        var result = AgentInstructions.ApplyRule(path, body, AgentInstructions.CodeBuddyDescription);
        if (options.Json)
        {
            Out.Json(new AgentRecipeDto
            {
                Recipe = recipe,
                Path = path,
                Installed = true,
                Description = result.ToString().ToLowerInvariant()
            });
            return 0;
        }

        Console.WriteLine(result switch
        {
            AgentInstructions.ApplyResult.Created => $"Created {path}",
            AgentInstructions.ApplyResult.Updated => $"Updated {path}",
            _ => $"Already up to date: {path}"
        });
        return 0;
    }
}
