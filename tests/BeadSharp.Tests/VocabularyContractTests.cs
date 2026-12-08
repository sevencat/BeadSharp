using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using Xunit;

namespace BeadSharp.Tests;

/// <summary>
/// <c>statuses --json</c> and <c>types --json</c> must keep bd's object shape. Dashboards decide
/// "is this done?" from <c>category</c>; bare strings make closed work render as open.
/// </summary>
public class VocabularyContractTests
{
    [Theory]
    [InlineData("open", "active")]
    [InlineData("in_progress", "wip")]
    [InlineData("blocked", "wip")]
    [InlineData("deferred", "frozen")]
    [InlineData("closed", "done")]
    public void Built_in_statuses_carry_bds_category(string name, string category)
    {
        Assert.Equal(category, Statuses.CategoryOf(name));
        Assert.Contains(name, Statuses.BuiltIn);
    }

    [Fact]
    public void Every_built_in_status_has_a_description_and_an_icon()
    {
        foreach (var status in Statuses.BuiltIn)
        {
            Assert.False(string.IsNullOrWhiteSpace(Statuses.DescriptionOf(status)));
            Assert.False(string.IsNullOrWhiteSpace(Statuses.IconOf(status)));
        }
    }

    [Fact]
    public void Serialized_statuses_are_objects_not_strings()
    {
        var dto = new StatusesDto
        {
            BuiltIn = Statuses.BuiltIn.Select(name => new StatusDefDto
            {
                Name = name,
                Category = Statuses.CategoryOf(name),
                Description = Statuses.DescriptionOf(name),
                Icon = Statuses.IconOf(name)
            }).ToList()
        };

        var json = BeadJson.Serialize(dto);

        Assert.Contains("\"schema_version\":1", json);
        Assert.Contains("\"built_in_statuses\":[{", json);
        Assert.Contains("\"name\":\"closed\"", json);
        Assert.Contains("\"category\":\"done\"", json);
        Assert.Contains("\"icon\":", json);
        Assert.DoesNotContain("\"built_in_statuses\":[\"", json);
    }

    [Fact]
    public void Serialized_types_are_objects_with_descriptions()
    {
        var dto = new TypesDto
        {
            Core = IssueTypes.Core.Select(name => new TypeDefDto
            {
                Name = name,
                Description = IssueTypes.DescriptionOf(name)
            }).ToList()
        };

        var json = BeadJson.Serialize(dto);

        Assert.Contains("\"core_types\":[{", json);
        Assert.Contains("\"name\":\"epic\"", json);
        Assert.Contains("Large body of work spanning multiple issues", json);
        Assert.DoesNotContain("\"core_types\":[\"", json);
    }

    [Fact]
    public void Unknown_statuses_default_to_active_not_done()
    {
        Assert.Equal("active", Statuses.CategoryOf("triage"));
        Assert.Equal("active", Statuses.CategoryOf(null));
    }
}
