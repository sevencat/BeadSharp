using BeadSharp.Core.Model;
using BeadSharp.Core.Support;
using Xunit;

namespace BeadSharp.Tests;

public class IssueLifecycleTests
{
    [Fact]
    public void Create_assigns_prefixed_id_and_defaults()
    {
        using var f = new Fixture();
        var issue = f.Create("first issue");

        Assert.StartsWith("tst-", issue.Id);
        Assert.Equal("open", issue.Status);
        Assert.Equal(2, issue.Priority);
        Assert.Equal("task", issue.IssueType);
        Assert.Equal("tester", issue.CreatedBy);
        Assert.False(string.IsNullOrWhiteSpace(issue.CreatedAt));
    }

    [Fact]
    public void Create_honors_explicit_id_and_rejects_duplicates()
    {
        using var f = new Fixture();
        var issue = f.Service.Create(new CreateRequest { Title = "pinned id", Id = "tst-fixed" });
        Assert.Equal("tst-fixed", issue.Id);

        var error = Assert.Throws<BeadException>(() =>
            f.Service.Create(new CreateRequest { Title = "duplicate", Id = "tst-fixed" }));
        Assert.Equal("conflict", error.Code);
    }

    [Fact]
    public void Close_sets_closed_at_and_reason_then_reopen_clears_them()
    {
        using var f = new Fixture();
        var issue = f.Create("close me");

        var closed = f.Service.Close([issue.Id], "done").Single();
        Assert.Equal("closed", closed.Status);
        Assert.False(string.IsNullOrEmpty(closed.ClosedAt));
        Assert.Equal("done", closed.CloseReason);

        var reopened = f.Service.Reopen([issue.Id], null).Single();
        Assert.Equal("open", reopened.Status);
        Assert.Null(reopened.ClosedAt);
        Assert.Equal("", reopened.CloseReason);
    }

    [Fact]
    public void Update_claim_sets_assignee_and_in_progress()
    {
        using var f = new Fixture();
        var issue = f.Create("claim me");

        var claimed = f.Service.Update([issue.Id], new UpdateRequest { Claim = true }).Single();
        Assert.Equal("tester", claimed.Assignee);
        Assert.Equal("in_progress", claimed.Status);

        var released = f.Service.Update([issue.Id], new UpdateRequest { Unclaim = true }).Single();
        Assert.Equal("", released.Assignee);
        Assert.Equal("open", released.Status);
    }

    [Fact]
    public void Update_appends_notes_without_clobbering()
    {
        using var f = new Fixture();
        var issue = f.Create("notes");

        f.Service.Update([issue.Id], new UpdateRequest { AppendNotes = "first" });
        var updated = f.Service.Update([issue.Id], new UpdateRequest { AppendNotes = "second" }).Single();

        Assert.Equal("first\nsecond", updated.Notes);
    }

    [Fact]
    public void Child_issue_uses_parent_scoped_id_and_inherits_labels()
    {
        using var f = new Fixture();
        var parent = f.Create("epic", "epic");
        f.Service.AddLabels([parent.Id], ["backend"]);

        var child = f.Service.Create(new CreateRequest { Title = "child", Parent = parent.Id });
        Assert.Equal(parent.Id + ".1", child.Id);
        Assert.Equal(new[] { "backend" }, child.Labels);

        var sibling = f.Service.Create(new CreateRequest { Title = "child 2", Parent = parent.Id, NoInheritLabels = true });
        Assert.Equal(parent.Id + ".2", sibling.Id);
        Assert.Empty(sibling.Labels);
    }

    [Fact]
    public void Defer_sets_until_and_undefer_restores_open()
    {
        using var f = new Fixture();
        var issue = f.Create("later");

        var deferred = f.Service.Defer(issue.Id, "+6h", null);
        Assert.Equal("deferred", deferred.Status);
        Assert.NotNull(deferred.DeferUntil);

        var restored = f.Service.Undefer(issue.Id);
        Assert.Equal("open", restored.Status);
        Assert.Null(restored.DeferUntil);
    }

    [Fact]
    public void Delete_removes_issue_dependencies_and_labels()
    {
        using var f = new Fixture();
        var a = f.Create("a");
        var b = f.Create("b");
        f.Service.AddDependency(b.Id, a.Id);
        f.Service.AddLabels([b.Id], ["x"]);

        f.Service.Delete([a.Id]);

        Assert.Throws<BeadException>(() => f.Service.RequireIssue(a.Id));
        Assert.Empty(f.Store.QueryDependencies(issueId: b.Id));
    }
}
