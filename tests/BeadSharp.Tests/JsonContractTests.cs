using System.Text.Json;
using BeadSharp.Core;
using BeadSharp.Core.Json;
using BeadSharp.Core.Model;
using BeadSharp.Core.Rpc;
using BeadSharp.Core.Support;
using Xunit;

namespace BeadSharp.Tests;

public class JsonContractTests
{
    [Fact]
    public void Issue_json_uses_bd_field_names()
    {
        using var f = new Fixture();
        var created = f.Create("json shape", "bug", priority: 1);
        f.Service.AddLabels([created.Id], ["backend", "api"]);
        var issue = f.Service.RequireIssue(created.Id);

        var json = BeadJson.Serialize(issue);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(issue.Id, root.GetProperty("id").GetString());
        Assert.Equal("bug", root.GetProperty("issue_type").GetString());
        Assert.Equal(1, root.GetProperty("priority").GetInt32());
        Assert.False(root.GetProperty("is_blocked").GetBoolean());
        Assert.Equal(2, root.GetProperty("labels").GetArrayLength());
        Assert.True(root.TryGetProperty("created_at", out _));
        Assert.True(root.TryGetProperty("updated_at", out _));
        Assert.False(root.TryGetProperty("parent_id", out _));
    }

    [Fact]
    public void Nulls_are_omitted_from_issue_json()
    {
        using var f = new Fixture();
        var issue = f.Create("nulls");
        var json = BeadJson.Serialize(issue);

        Assert.DoesNotContain("closed_at", json);
        Assert.DoesNotContain("started_at", json);
        Assert.DoesNotContain("comments", json);
    }

    [Fact]
    public void Issue_roundtrips_through_json()
    {
        using var f = new Fixture();
        var issue = f.Create("roundtrip", "feature", priority: 3);
        f.Service.Update([issue.Id], new UpdateRequest { Description = "multi\nline", Due = "2026-06-01" });

        var loaded = f.Service.RequireIssue(issue.Id);
        var clone = BeadJson.Deserialize<Issue>(BeadJson.Serialize(loaded));

        Assert.NotNull(clone);
        Assert.Equal(loaded.Id, clone!.Id);
        Assert.Equal("multi\nline", clone.Description);
        Assert.Equal(loaded.DueAt, clone.DueAt);
    }

    [Fact]
    public void Export_jsonl_roundtrips_through_import()
    {
        using var f = new Fixture();
        var a = f.Create("first");
        var b = f.Create("second");
        f.Service.AddDependency(b.Id, a.Id);
        f.Service.AddLabels([a.Id], ["x"]);

        var jsonl = f.Service.ExportJsonl();
        Assert.Equal(2, jsonl.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);

        using var target = new Fixture("tst");
        var imported = target.Service.ImportJsonl(jsonl.Split('\n'));
        Assert.Equal(2, imported);

        var reimported = target.Service.RequireIssue(b.Id);
        Assert.Single(reimported.Dependencies);
        Assert.Equal(a.Id, reimported.Dependencies[0].DependsOnId);
        Assert.Equal(new[] { "x" }, target.Service.Labels(a.Id));
    }

    [Fact]
    public void Stats_counts_each_status()
    {
        using var f = new Fixture();
        var open = f.Create("open");
        var done = f.Create("done");
        var blocked = f.Create("blocked");
        f.Service.AddDependency(blocked.Id, open.Id);
        f.Service.Close([done.Id], "ok");

        var stats = f.Service.Stats().Summary;
        Assert.Equal(3, stats.TotalIssues);
        // The dependency-blocked issue keeps its stored "open" status, like bd.
        Assert.Equal(2, stats.OpenIssues);
        Assert.Equal(1, stats.ClosedIssues);
        Assert.Equal(1, stats.BlockedIssues);
        Assert.Equal(1, stats.ReadyIssues);
    }

    [Fact]
    public void CountGrouped_by_status_and_priority()
    {
        using var f = new Fixture();
        f.Create("p0", priority: 0);
        f.Create("p0b", priority: 0);
        f.Create("p2", priority: 2);

        var byStatus = f.Service.CountGrouped(new IssueQuery(), "status");
        Assert.Equal(3, byStatus.Count);
        Assert.Contains(byStatus.Groups!, g => g.Key == "open" && g.Count == 3);

        var byPriority = f.Service.CountGrouped(new IssueQuery(), "priority");
        Assert.Contains(byPriority.Groups!, g => g.Key == "0" && g.Count == 2);
    }

    [Fact]
    public void StoreRpc_missing_values_become_null_not_an_undefined_element()
    {
        using var f = new Fixture();

        // A fresh project has no "prefix" meta yet; the RPC result must be serializable as null.
        var meta = StoreRpc.Dispatch(f.Store, "meta.get", BeadJson.ToElement(new IdArg { Id = "definitely-missing" }));
        Assert.Null(meta);

        var issue = StoreRpc.Dispatch(f.Store, "issue.get", BeadJson.ToElement(new IdArg { Id = "missing-issue" }));
        Assert.Null(issue);

        var response = new RpcResponse { Ok = true, Result = meta };
        var json = BeadJson.Serialize(response);
        Assert.Contains("\"ok\":true", json);
    }

    [Fact]
    public void Config_listing_masks_the_remote_password()
    {
        using var f = new Fixture();
        f.Workspace.UserName = "alice";
        f.Workspace.Password = "s3cret";
        f.Workspace.ServerUrl = "http://127.0.0.1:8787";
        f.Workspace.SaveConnectionSettings();

        var listed = f.Service.ListConfig();
        Assert.Equal("alice", listed["user"]);
        Assert.Equal(BeadService.MaskedPassword, listed["password"]);
        Assert.Equal("s3cret", f.Service.GetConfig("password"));

        var removed = f.Service.RemoveConfig("password");
        Assert.True(removed);
        Assert.Null(f.Service.GetConfig("password"));
    }

    [Fact]
    public void StoreRpc_dispatch_matches_the_client_contract()
    {
        using var f = new Fixture();
        var issue = f.Create("rpc");

        var fetched = StoreRpc.Dispatch(f.Store, "issue.get", BeadJson.ToElement(new IdArg { Id = issue.Id }));
        Assert.NotNull(fetched);
        var decoded = BeadJson.FromElement<Issue>(fetched!.Value);
        Assert.Equal(issue.Id, decoded!.Id);

        var queryArgs = BeadJson.ToElement(new IssueQuery { All = true, Limit = 0 });
        var list = StoreRpc.Dispatch(f.Store, "issue.query", queryArgs);
        var issues = BeadJson.FromElement<List<Issue>>(list!.Value);
        Assert.Single(issues!);

        var count = StoreRpc.Dispatch(f.Store, "issue.count", queryArgs);
        Assert.Equal(1, count!.Value.GetInt32());
    }

    [Fact]
    public void Date_expressions_parse_relative_and_absolute_forms()
    {
        var now = new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(now.AddHours(6), BeadTime.ParseExpression("+6h", now));
        Assert.Equal(now.AddDays(14), BeadTime.ParseExpression("+2w", now));
        Assert.Equal("2026-02-01T00:00:00.000Z", BeadTime.Format(BeadTime.ParseExpression("2026-02-01", now)));
    }

    [Fact]
    public void Event_journal_is_append_only_and_sequential()
    {
        using var f = new Fixture();
        var issue = f.Create("events");
        f.Service.Update([issue.Id], new UpdateRequest { Priority = 1 });
        f.Service.Close([issue.Id], null);

        var events = f.Service.Events(0, 0);
        Assert.True(events.Count >= 3);
        Assert.Equal(events.OrderBy(e => e.Seq).Select(e => e.Seq), events.Select(e => e.Seq));
        Assert.Contains(events, e => e.Kind == "create");
        Assert.Contains(events, e => e.Kind == "close");

        var tail = f.Service.Events(events[^1].Seq, 10);
        Assert.Empty(tail);
        Assert.True(f.Service.EventHead() > events[^1].Seq);
    }

    [Fact]
    public void History_records_revisions_newest_first()
    {
        using var f = new Fixture();
        var issue = f.Create("history");
        f.Service.Update([issue.Id], new UpdateRequest { Priority = 0 });
        f.Service.Close([issue.Id], "done");

        var history = f.Service.History(issue.Id, 10);
        Assert.True(history.Count >= 2);
        Assert.Equal("closed", history[0].Issue!.Status);
        Assert.Equal("open", history[^1].Issue!.Status);
    }
}
