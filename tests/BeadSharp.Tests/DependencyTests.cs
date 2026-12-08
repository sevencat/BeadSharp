using BeadSharp.Core.Model;
using BeadSharp.Core.Support;
using Xunit;

namespace BeadSharp.Tests;

public class DependencyTests
{
    [Fact]
    public void Blocked_issue_is_not_ready_until_blocker_closes()
    {
        using var f = new Fixture();
        var blocker = f.Create("blocker", priority: 1);
        var blocked = f.Create("blocked", priority: 0);

        f.Service.AddDependency(blocked.Id, blocker.Id);

        var ready = f.Service.Ready();
        Assert.Single(ready);
        Assert.Equal(blocker.Id, ready[0].Id);

        var listed = f.Service.Blocked();
        Assert.Single(listed);
        Assert.Equal(blocked.Id, listed[0].Id);
        Assert.True(listed[0].IsBlocked);

        f.Service.Close([blocker.Id], "done");

        var readyAfter = f.Service.Ready();
        Assert.Single(readyAfter);
        Assert.Equal(blocked.Id, readyAfter[0].Id);
        Assert.Empty(f.Service.Blocked());
    }

    [Fact]
    public void Ready_sorts_by_priority_then_creation()
    {
        using var f = new Fixture();
        var low = f.Create("low", priority: 3);
        var high = f.Create("high", priority: 0);
        var mid = f.Create("mid", priority: 1);

        var ready = f.Service.Ready();
        Assert.Equal(new[] { high.Id, mid.Id, low.Id }, ready.Select(i => i.Id));
    }

    [Fact]
    public void Non_blocking_dependency_types_do_not_block_readiness()
    {
        using var f = new Fixture();
        var a = f.Create("a");
        var b = f.Create("b");

        f.Service.AddDependency(b.Id, a.Id, DepTypes.Related);
        f.Service.AddDependency(b.Id, a.Id, DepTypes.DiscoveredFrom);

        Assert.Contains(f.Service.Ready(), i => i.Id == b.Id);
    }

    [Fact]
    public void Cycle_is_rejected()
    {
        using var f = new Fixture();
        var a = f.Create("a");
        var b = f.Create("b");

        f.Service.AddDependency(b.Id, a.Id);

        var error = Assert.Throws<BeadException>(() => f.Service.AddDependency(a.Id, b.Id));
        Assert.Equal("cycle", error.Code);
    }

    [Fact]
    public void FindCycles_returns_empty_for_a_diamond()
    {
        using var f = new Fixture();
        var root = f.Create("root");
        var left = f.Create("left");
        var right = f.Create("right");
        var leaf = f.Create("leaf");

        f.Service.AddDependency(left.Id, root.Id);
        f.Service.AddDependency(right.Id, root.Id);
        f.Service.AddDependency(leaf.Id, left.Id);
        f.Service.AddDependency(leaf.Id, right.Id);

        Assert.Empty(f.Service.FindCycles());
    }

    [Fact]
    public void Dep_remove_deletes_only_the_requested_edge()
    {
        using var f = new Fixture();
        var a = f.Create("a");
        var b = f.Create("b");
        f.Service.AddDependency(b.Id, a.Id, DepTypes.Blocks);
        f.Service.AddDependency(b.Id, a.Id, DepTypes.Related);

        var removed = f.Service.RemoveDependency(b.Id, a.Id, DepTypes.Blocks);

        Assert.Equal(1, removed);
        var remaining = f.Store.QueryDependencies(issueId: b.Id);
        Assert.Single(remaining);
        Assert.Equal(DepTypes.Related, remaining[0].Type);
    }

    [Fact]
    public void Dependency_on_missing_issue_is_rejected()
    {
        using var f = new Fixture();
        var a = f.Create("a");
        Assert.Throws<BeadException>(() => f.Service.AddDependency(a.Id, "tst-nope"));
    }

    [Fact]
    public void Self_dependency_is_rejected()
    {
        using var f = new Fixture();
        var a = f.Create("a");
        var error = Assert.Throws<BeadException>(() => f.Service.AddDependency(a.Id, a.Id));
        Assert.Equal("invalid", error.Code);
    }
}
