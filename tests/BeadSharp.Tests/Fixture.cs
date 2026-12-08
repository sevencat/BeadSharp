using BeadSharp.Core;
using BeadSharp.Core.Model;
using BeadSharp.Core.Storage;
using BeadSharp.Core.Storage.Sqlite;

namespace BeadSharp.Tests;

/// <summary>Temp workspace + service for a single test.</summary>
public sealed class Fixture : IDisposable
{
    public Fixture(string prefix = "tst")
    {
        Root = Path.Combine(Path.GetTempPath(), "beadsharp-test-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Root);
        Workspace = Workspace.Create(Root, prefix);
        Store = new SqliteStore(Workspace.DatabasePath);
        Store.EnsureSchema();
        Service = new BeadService(Store, Workspace, "tester");
    }

    public string Root { get; }

    public Workspace Workspace { get; }

    public IStore Store { get; }

    public BeadService Service { get; }

    public Issue Create(string title, string? type = null, int? priority = null, string? parent = null) =>
        Service.Create(new CreateRequest { Title = title, Type = type, Priority = priority, Parent = parent });

    public void Dispose()
    {
        Store.Dispose();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
