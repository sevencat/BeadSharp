using BeadSharp.Core.Support;

namespace BeadSharp.Cli;

internal readonly record struct Flag(string Name, bool TakesValue);

/// <summary>Per-command flag table with long/short aliases.</summary>
internal sealed class FlagSet
{
    private readonly Dictionary<string, Flag> _map = new(StringComparer.Ordinal);

    public FlagSet Value(string name, params string[] aliases)
    {
        var flag = new Flag(name, true);
        _map["--" + name] = flag;
        foreach (var alias in aliases) _map[Normalize(alias)] = flag;
        return this;
    }

    public FlagSet Bool(string name, params string[] aliases)
    {
        var flag = new Flag(name, false);
        _map["--" + name] = flag;
        foreach (var alias in aliases) _map[Normalize(alias)] = flag;
        return this;
    }

    private static string Normalize(string alias) =>
        alias.StartsWith("--", StringComparison.Ordinal) || (alias.Length == 2 && alias[0] == '-')
            ? alias
            : alias.Length == 1 ? "-" + alias : "--" + alias;

    public bool TryResolve(string key, out Flag flag) => _map.TryGetValue(key, out flag);

    public static FlagSet Empty() => new();
}

internal sealed class Args
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _flags = new(StringComparer.Ordinal);

    public List<string> Positional { get; } = new();

    public List<string> Unknown { get; } = new();

    public bool Has(string name) => _flags.Contains(name) || _values.ContainsKey(name);

    public bool Flag(string name) => _flags.Contains(name);

    public string? Get(string name) => _values.TryGetValue(name, out var list) && list.Count > 0 ? list[^1] : null;

    public List<string> GetAll(string name) => _values.TryGetValue(name, out var list) ? list : new List<string>();

    public int? GetInt(string name)
    {
        var raw = Get(name);
        if (raw is null) return null;
        if (int.TryParse(raw, out var value)) return value;
        throw new BeadException($"flag --{name} expects a number, got '{raw}'", 2, "invalid");
    }

    public string? First => Positional.Count > 0 ? Positional[0] : null;

    private void AddValue(string name, string value)
    {
        if (!_values.TryGetValue(name, out var list))
        {
            list = new List<string>();
            _values[name] = list;
        }
        list.Add(value);
    }

    public static Args Parse(IReadOnlyList<string> tokens, FlagSet spec)
    {
        var result = new Args();
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];

            if (token == "--")
            {
                for (var j = i + 1; j < tokens.Count; j++) result.Positional.Add(tokens[j]);
                break;
            }

            if (token.StartsWith("--", StringComparison.Ordinal) && token.Length > 2)
            {
                var body = token[2..];
                string name;
                string? inline = null;
                var eq = body.IndexOf('=');
                if (eq >= 0)
                {
                    name = body[..eq];
                    inline = body[(eq + 1)..];
                }
                else
                {
                    name = body;
                }

                if (name is "help")
                {
                    result._flags.Add("help");
                    continue;
                }

                if (!spec.TryResolve("--" + name, out var flag))
                {
                    result.Unknown.Add("--" + name);
                    continue;
                }

                if (flag.TakesValue)
                {
                    var value = inline;
                    if (value is null && i + 1 < tokens.Count) value = tokens[++i];
                    if (value is null)
                        throw new BeadException($"flag --{name} requires a value", 2, "invalid");
                    result.AddValue(flag.Name, value);
                }
                else
                {
                    result._flags.Add(flag.Name);
                }
                continue;
            }

            if (token.Length > 1 && token[0] == '-' && token != "-")
            {
                var chars = token[1..];
                for (var ci = 0; ci < chars.Length; ci++)
                {
                    var ch = chars[ci];
                    if (ch == 'h')
                    {
                        result._flags.Add("help");
                        continue;
                    }

                    if (!spec.TryResolve("-" + ch, out var flag))
                    {
                        result.Unknown.Add("-" + ch);
                        break;
                    }

                    if (flag.TakesValue)
                    {
                        var rest = chars[(ci + 1)..];
                        string value;
                        if (rest.Length > 0) value = rest.StartsWith('=') ? rest[1..] : rest;
                        else if (i + 1 < tokens.Count) value = tokens[++i];
                        else throw new BeadException($"flag -{ch} requires a value", 2, "invalid");
                        result.AddValue(flag.Name, value);
                        break;
                    }

                    result._flags.Add(flag.Name);
                }
                continue;
            }

            result.Positional.Add(token);
        }

        return result;
    }
}

internal sealed class GlobalOptions
{
    public bool Json { get; set; }
    public bool Quiet { get; set; }
    public bool Verbose { get; set; }
    public bool ReadOnly { get; set; }
    public bool ShowVersion { get; set; }
    public bool Help { get; set; }
    public string? DbPath { get; set; }
    public string? Directory { get; set; }
    public string? Actor { get; set; }
    public string? Server { get; set; }
    public string? Project { get; set; }
    public string? User { get; set; }
    public string? Password { get; set; }

    /// <summary>Removes global flags from <paramref name="tokens"/> in place.</summary>
    public static GlobalOptions Extract(List<string> tokens)
    {
        var options = new GlobalOptions();
        var remaining = new List<string>(tokens.Count);

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];

            string? Inline(string prefix) =>
                token.StartsWith(prefix + "=", StringComparison.Ordinal) ? token[(prefix.Length + 1)..] : null;

            switch (token)
            {
                case "--json":
                    options.Json = true;
                    continue;
                case "-q":
                case "--quiet":
                    options.Quiet = true;
                    continue;
                case "-v":
                case "--verbose":
                    options.Verbose = true;
                    continue;
                case "--readonly":
                    options.ReadOnly = true;
                    continue;
                case "--no-color":
                case "--global":
                case "--sandbox":
                case "--no-pager":
                case "--ignore-schema-skew":
                case "--cpu-profile":
                case "--require-approval":
                case "--no-daemon":
                    continue;
                case "-V":
                case "--version":
                    options.ShowVersion = true;
                    continue;
                case "-h":
                case "--help":
                    options.Help = true;
                    remaining.Add(token);
                    continue;
                case "--db":
                case "--database":
                case "--actor":
                case "--directory":
                case "-C":
                case "--server":
                case "--project":
                case "--user":
                case "--password":
                case "--dolt-auto-commit":
                case "--mem-profile":
                    var value = i + 1 < tokens.Count ? tokens[++i] : null;
                    Apply(options, token, value);
                    continue;
            }

            if (Inline("--db") is { } db) { options.DbPath = db; continue; }
            if (Inline("--database") is { } database) { options.DbPath = database; continue; }
            if (Inline("--actor") is { } actor) { options.Actor = actor; continue; }
            if (Inline("--directory") is { } directory) { options.Directory = directory; continue; }
            if (Inline("--server") is { } server) { options.Server = server; continue; }
            if (Inline("--project") is { } project) { options.Project = project; continue; }
            if (Inline("--user") is { } user) { options.User = user; continue; }
            if (Inline("--password") is { } password) { options.Password = password; continue; }
            if (Inline("--dolt-auto-commit") is not null) continue;
            if (Inline("--mem-profile") is not null) continue;

            remaining.Add(token);
        }

        tokens.Clear();
        tokens.AddRange(remaining);
        return options;
    }

    private static void Apply(GlobalOptions options, string flag, string? value)
    {
        switch (flag)
        {
            case "--db":
            case "--database":
                options.DbPath = value;
                break;
            case "--actor":
                options.Actor = value;
                break;
            case "--directory":
            case "-C":
                options.Directory = value;
                break;
            case "--server":
                options.Server = value;
                break;
            case "--project":
                options.Project = value;
                break;
            case "--user":
                options.User = value;
                break;
            case "--password":
                options.Password = value;
                break;
        }
    }
}
