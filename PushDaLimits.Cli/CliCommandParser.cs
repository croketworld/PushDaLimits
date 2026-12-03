using System.Globalization;

namespace PushDaLimits.Cli;

public sealed class CliCommandParser
{
    public CliParseResult Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (arguments.Count == 0)
        {
            return CliParseResult.Success(new CliCommand(CliCommandKind.Menu));
        }

        if (arguments.Count == 1 && IsHelp(arguments[0]))
        {
            return CliParseResult.Success(new CliCommand(CliCommandKind.Help));
        }

        if (Is(arguments[0], "menu"))
        {
            return arguments.Count == 1
                ? CliParseResult.Success(new CliCommand(CliCommandKind.Menu))
                : CliParseResult.Failure("The menu command does not accept arguments.");
        }

        if (Is(arguments[0], "config"))
        {
            return arguments.Count == 2 && Is(arguments[1], "init")
                ? CliParseResult.Success(new CliCommand(CliCommandKind.ConfigurationInitialize))
                : CliParseResult.Failure("Usage: config init");
        }

        if (!Is(arguments[0], "project") || arguments.Count < 2)
        {
            return CliParseResult.Failure("Unknown command. Run PushDaLimits --help to see available commands.");
        }

        return arguments[1].ToLowerInvariant() switch
        {
            "list" => ParseProjectList(arguments),
            "show" => ParseProjectShow(arguments),
            "add" => ParseProjectAdd(arguments),
            "remove" => ParseProjectRemove(arguments),
            "status" => ParseProjectStatus(arguments),
            "discover" => ParseProjectDiscover(arguments),
            _ => CliParseResult.Failure($"Unknown project command '{arguments[1]}'.")
        };
    }

    private static CliParseResult ParseProjectList(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 2)
        {
            return CliParseResult.Success(new CliCommand(CliCommandKind.ProjectList));
        }

        return arguments.Count == 3 && Is(arguments[2], "--json")
            ? CliParseResult.Success(new CliCommand(CliCommandKind.ProjectList, Json: true))
            : CliParseResult.Failure("Usage: project list [--json]");
    }

    private static CliParseResult ParseProjectShow(IReadOnlyList<string> arguments)
    {
        if (arguments.Count is 3 or 4 && !string.IsNullOrWhiteSpace(arguments[2]) && !arguments[2].StartsWith("--", StringComparison.Ordinal))
        {
            if (arguments.Count == 3)
            {
                return CliParseResult.Success(new CliCommand(CliCommandKind.ProjectShow, Id: arguments[2]));
            }

            if (Is(arguments[3], "--json"))
            {
                return CliParseResult.Success(new CliCommand(CliCommandKind.ProjectShow, Id: arguments[2], Json: true));
            }
        }

        return CliParseResult.Failure("Usage: project show <id> [--json]");
    }

    private static CliParseResult ParseProjectAdd(IReadOnlyList<string> arguments)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 2; index < arguments.Count; index++)
        {
            var option = arguments[index];
            if (!option.StartsWith("--", StringComparison.Ordinal))
            {
                return CliParseResult.Failure($"Expected an option name, found '{option}'.");
            }

            if (index + 1 >= arguments.Count || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return CliParseResult.Failure($"Option '{option}' requires a value.");
            }

            if (!values.TryAdd(option, arguments[++index]))
            {
                return CliParseResult.Failure($"Option '{option}' was supplied more than once.");
            }
        }

        var allowedOptions = new HashSet<string>(["--id", "--name", "--repo", "--exchange-dir", "--remote"], StringComparer.OrdinalIgnoreCase);
        var unknown = values.Keys.FirstOrDefault(option => !allowedOptions.Contains(option));
        if (unknown is not null)
        {
            return CliParseResult.Failure($"Unknown project add option '{unknown}'.");
        }

        var missing = new List<string>();
        Require(values, "--id", missing);
        Require(values, "--name", missing);
        Require(values, "--repo", missing);
        Require(values, "--exchange-dir", missing);
        if (missing.Count > 0)
        {
            return CliParseResult.Failure($"Missing required project add options: {string.Join(", ", missing)}.");
        }

        return CliParseResult.Success(new CliCommand(
            CliCommandKind.ProjectAdd,
            Id: values["--id"],
            Name: values["--name"],
            RepositoryPath: values["--repo"],
            ExchangeDirectory: values["--exchange-dir"],
            RemoteName: values.GetValueOrDefault("--remote")));
    }

    private static CliParseResult ParseProjectRemove(IReadOnlyList<string> arguments)
    {
        return arguments.Count == 3 && !string.IsNullOrWhiteSpace(arguments[2]) && !arguments[2].StartsWith("--", StringComparison.Ordinal)
            ? CliParseResult.Success(new CliCommand(CliCommandKind.ProjectRemove, Id: arguments[2]))
            : CliParseResult.Failure("Usage: project remove <id>");
    }

    private static CliParseResult ParseProjectStatus(IReadOnlyList<string> arguments)
    {
        if (arguments.Count is 3 or 4
            && !string.IsNullOrWhiteSpace(arguments[2])
            && !arguments[2].StartsWith("--", StringComparison.Ordinal))
        {
            if (arguments.Count == 3)
            {
                return CliParseResult.Success(new CliCommand(CliCommandKind.ProjectStatus, Id: arguments[2]));
            }

            if (Is(arguments[3], "--json"))
            {
                return CliParseResult.Success(new CliCommand(CliCommandKind.ProjectStatus, Id: arguments[2], Json: true));
            }
        }

        return CliParseResult.Failure("Usage: project status <id> [--json]");
    }

    private static CliParseResult ParseProjectDiscover(IReadOnlyList<string> arguments)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var json = false;
        for (var index = 2; index < arguments.Count; index++)
        {
            var option = arguments[index];
            if (Is(option, "--json"))
            {
                if (json)
                {
                    return CliParseResult.Failure("Option '--json' was supplied more than once.");
                }

                json = true;
                continue;
            }

            if (!option.StartsWith("--", StringComparison.Ordinal))
            {
                return CliParseResult.Failure($"Expected an option name, found '{option}'.");
            }

            if (index + 1 >= arguments.Count || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return CliParseResult.Failure($"Option '{option}' requires a value.");
            }

            if (!values.TryAdd(option, arguments[++index]))
            {
                return CliParseResult.Failure($"Option '{option}' was supplied more than once.");
            }
        }

        var unknown = values.Keys.FirstOrDefault(option =>
            !string.Equals(option, "--root", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(option, "--max-depth", StringComparison.OrdinalIgnoreCase));
        if (unknown is not null)
        {
            return CliParseResult.Failure($"Unknown project discover option '{unknown}'.");
        }

        if (!values.TryGetValue("--root", out var root) || string.IsNullOrWhiteSpace(root))
        {
            return CliParseResult.Failure("Usage: project discover --root <path> [--max-depth <0-20>] [--json]");
        }

        var maxDepth = 3;
        if (values.TryGetValue("--max-depth", out var depthValue)
            && (!int.TryParse(depthValue, NumberStyles.None, CultureInfo.InvariantCulture, out maxDepth)
                || maxDepth is < 0 or > 20))
        {
            return CliParseResult.Failure("Option '--max-depth' must be a whole number between 0 and 20.");
        }

        return CliParseResult.Success(new CliCommand(
            CliCommandKind.ProjectDiscover,
            RepositoryPath: root,
            Json: json,
            MaxDepth: maxDepth));
    }

    private static void Require(IDictionary<string, string> values, string option, ICollection<string> missing)
    {
        if (!values.TryGetValue(option, out var value) || string.IsNullOrWhiteSpace(value))
        {
            missing.Add(option);
        }
    }

    private static bool IsHelp(string value) => Is(value, "--help") || Is(value, "-h") || Is(value, "help");

    private static bool Is(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
