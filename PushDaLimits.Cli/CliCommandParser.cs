using System.Globalization;
using PushDaLimits.Core.TestProfiles;

namespace PushDaLimits.Cli;

internal static class CliCommandParser
{
    private static readonly HashSet<string> ProjectAddOptions = new(
        ["--id", "--name", "--repo", "--exchange-dir", "--remote", "--allow-agent-action"],
        StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> ProfileAddValueOptions = new(
        ["--id", "--executable", "--working-directory", "--timeout-seconds", "--max-output-chars"],
        StringComparer.OrdinalIgnoreCase);
    private const string ProfileAddUsage = "project profile add <project-id> --id <profile-id> --executable <path-or-name> --working-directory <relative-path> --timeout-seconds <1-21600> [--max-output-chars <1024-1048576>] [--arg <value>] [--env <name>] [--allow-request] [--json]";

    public static CliParseResult Parse(IList<string> arguments)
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

        return arguments[1].ToUpperInvariant() switch
        {
            "LIST" => ParseProjectList(arguments),
            "SHOW" => ParseProjectShow(arguments),
            "ADD" => ParseProjectAdd(arguments),
            "REMOVE" => ParseProjectRemove(arguments),
            "STATUS" => ParseProjectStatus(arguments),
            "DISCOVER" => ParseProjectDiscover(arguments),
            "SYNC" => ParseProjectSync(arguments),
            "PROCESS-REQUESTS" => ParseProjectProcessRequests(arguments),
            "REQUEST-STATUS" => ParseProjectRequestStatus(arguments),
            "PROFILE" => ParseProjectProfile(arguments),
            "TEST" => ParseProjectTest(arguments),
            _ => CliParseResult.Failure($"Unknown project command '{arguments[1]}'.")
        };
    }

    private static CliParseResult ParseProjectList(IList<string> arguments)
    {
        if (arguments.Count == 2)
        {
            return CliParseResult.Success(new CliCommand(CliCommandKind.ProjectList));
        }

        return arguments.Count == 3 && Is(arguments[2], "--json")
            ? CliParseResult.Success(new CliCommand(CliCommandKind.ProjectList, Json: true))
            : CliParseResult.Failure("Usage: project list [--json]");
    }

    private static CliParseResult ParseProjectShow(IList<string> arguments) =>
        ParseProjectIdCommand(arguments, CliCommandKind.ProjectShow, "Usage: project show <id> [--json]");

    private static CliParseResult ParseProjectAdd(IList<string> arguments)
    {
        if (!TryReadOptions(arguments, allowJson: false, out var values, out _, out var error))
        {
            return CliParseResult.Failure(error);
        }

        var unknown = values.Keys.FirstOrDefault(option => !ProjectAddOptions.Contains(option));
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
            RemoteName: values.GetValueOrDefault("--remote"),
            AllowedAgentAction: values.GetValueOrDefault("--allow-agent-action")));
    }

    private static CliParseResult ParseProjectRemove(IList<string> arguments)
    {
        return arguments.Count == 3 && !string.IsNullOrWhiteSpace(arguments[2]) && !arguments[2].StartsWith("--", StringComparison.Ordinal)
            ? CliParseResult.Success(new CliCommand(CliCommandKind.ProjectRemove, Id: arguments[2]))
            : CliParseResult.Failure("Usage: project remove <id>");
    }

    private static CliParseResult ParseProjectStatus(IList<string> arguments) =>
        ParseProjectIdCommand(arguments, CliCommandKind.ProjectStatus, "Usage: project status <id> [--json]");

    private static CliParseResult ParseProjectSync(IList<string> arguments) =>
        ParseProjectIdCommand(arguments, CliCommandKind.ProjectSync, "Usage: project sync <id> [--json]");

    private static CliParseResult ParseProjectProcessRequests(IList<string> arguments) =>
        ParseProjectIdCommand(arguments, CliCommandKind.ProjectProcessRequests, "Usage: project process-requests <id> [--json]");

    private static CliParseResult ParseProjectRequestStatus(IList<string> arguments)
    {
        if (arguments.Count is not (4 or 5)
            || string.IsNullOrWhiteSpace(arguments[2])
            || arguments[2].StartsWith("--", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(arguments[3])
            || arguments[3].StartsWith("--", StringComparison.Ordinal))
        {
            return CliParseResult.Failure("Usage: project request-status <id> <request-id> [--json]");
        }

        var json = arguments.Count == 5;
        if (json && !Is(arguments[4], "--json"))
        {
            return CliParseResult.Failure("Usage: project request-status <id> <request-id> [--json]");
        }

        return CliParseResult.Success(new CliCommand(
            CliCommandKind.ProjectRequestStatus,
            Id: arguments[2],
            Json: json,
            RequestId: arguments[3]));
    }

    private static CliParseResult ParseProjectProfile(IList<string> arguments)
    {
        if (arguments.Count < 3)
        {
            return CliParseResult.Failure("Usage: project profile <add|list|remove> <project-id> [options]");
        }

        return arguments[2].ToUpperInvariant() switch
        {
            "LIST" => ParseProfileList(arguments),
            "REMOVE" => ParseProfileRemove(arguments),
            "ADD" => ParseProfileAdd(arguments),
            _ => CliParseResult.Failure($"Unknown project profile command '{arguments[2]}'.")
        };
    }

    private static CliParseResult ParseProfileList(IList<string> arguments)
    {
        if (arguments.Count is not (4 or 5)
            || string.IsNullOrWhiteSpace(arguments[3])
            || arguments[3].StartsWith("--", StringComparison.Ordinal))
        {
            return CliParseResult.Failure("Usage: project profile list <project-id> [--json]");
        }

        var json = arguments.Count == 5;
        return json && !Is(arguments[4], "--json")
            ? CliParseResult.Failure("Usage: project profile list <project-id> [--json]")
            : CliParseResult.Success(new CliCommand(CliCommandKind.ProjectProfileList, Id: arguments[3], Json: json));
    }

    private static CliParseResult ParseProfileRemove(IList<string> arguments)
    {
        if (arguments.Count is not (5 or 6)
            || string.IsNullOrWhiteSpace(arguments[3])
            || arguments[3].StartsWith("--", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(arguments[4])
            || arguments[4].StartsWith("--", StringComparison.Ordinal))
        {
            return CliParseResult.Failure("Usage: project profile remove <project-id> <profile-id> [--json]");
        }

        var json = arguments.Count == 6;
        return json && !Is(arguments[5], "--json")
            ? CliParseResult.Failure("Usage: project profile remove <project-id> <profile-id> [--json]")
            : CliParseResult.Success(new CliCommand(
                CliCommandKind.ProjectProfileRemove,
                Id: arguments[3],
                ProfileId: arguments[4],
                Json: json));
    }

    private static CliParseResult ParseProfileAdd(IList<string> arguments)
    {
        if (arguments.Count < 4 || string.IsNullOrWhiteSpace(arguments[3]) || arguments[3].StartsWith("--", StringComparison.Ordinal))
        {
            return CliParseResult.Failure(ProfileAddUsage);
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var profileArguments = new List<string>();
        var environmentVariables = new List<string>();
        var json = false;
        var allowRequest = false;
        for (var index = 4; index < arguments.Count; index++)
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

            if (Is(option, "--allow-request"))
            {
                if (allowRequest)
                {
                    return CliParseResult.Failure("Option '--allow-request' was supplied more than once.");
                }

                allowRequest = true;
                continue;
            }

            if (Is(option, "--arg") || Is(option, "--env"))
            {
                if (++index >= arguments.Count)
                {
                    return CliParseResult.Failure($"Option '{option}' requires a value.");
                }

                (Is(option, "--arg") ? profileArguments : environmentVariables).Add(arguments[index]);
                continue;
            }

            if (!ProfileAddValueOptions.Contains(option))
            {
                return CliParseResult.Failure($"Unknown project profile add option '{option}'.");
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

        foreach (var required in new[] { "--id", "--executable", "--working-directory", "--timeout-seconds" })
        {
            if (!values.TryGetValue(required, out var value) || string.IsNullOrWhiteSpace(value))
            {
                return CliParseResult.Failure($"Missing required option '{required}'. Usage: {ProfileAddUsage}");
            }
        }

        if (!int.TryParse(values["--timeout-seconds"], NumberStyles.None, CultureInfo.InvariantCulture, out var timeoutSeconds)
            || timeoutSeconds is < 1 or > TestProfileRegistration.MaximumTimeoutSeconds)
        {
            return CliParseResult.Failure($"Option '--timeout-seconds' must be between 1 and {TestProfileRegistration.MaximumTimeoutSeconds}.");
        }

        var maximumOutput = TestProfileRegistration.DefaultMaximumOutputCharacters;
        if (values.TryGetValue("--max-output-chars", out var maximumOutputText)
            && (!int.TryParse(maximumOutputText, NumberStyles.None, CultureInfo.InvariantCulture, out maximumOutput)
                || maximumOutput is < TestProfileRegistration.MinimumMaximumOutputCharacters or > TestProfileRegistration.MaximumMaximumOutputCharacters))
        {
            return CliParseResult.Failure(
                $"Option '--max-output-chars' must be between {TestProfileRegistration.MinimumMaximumOutputCharacters} and {TestProfileRegistration.MaximumMaximumOutputCharacters}.");
        }

        return CliParseResult.Success(new CliCommand(
            CliCommandKind.ProjectProfileAdd,
            Id: arguments[3],
            ProfileId: values["--id"],
            Executable: values["--executable"],
            WorkingDirectory: values["--working-directory"],
            TimeoutSeconds: timeoutSeconds,
            MaximumOutputCharacters: maximumOutput,
            ProfileArguments: profileArguments,
            AllowedEnvironmentVariables: environmentVariables,
            AllowAgentRequest: allowRequest,
            Json: json));
    }

    private static CliParseResult ParseProjectTest(IList<string> arguments)
    {
        if (arguments.Count is not (4 or 5)
            || string.IsNullOrWhiteSpace(arguments[2])
            || arguments[2].StartsWith("--", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(arguments[3])
            || arguments[3].StartsWith("--", StringComparison.Ordinal))
        {
            return CliParseResult.Failure("Usage: project test <project-id> <profile-id> [--json]");
        }

        var json = arguments.Count == 5;
        return json && !Is(arguments[4], "--json")
            ? CliParseResult.Failure("Usage: project test <project-id> <profile-id> [--json]")
            : CliParseResult.Success(new CliCommand(
                CliCommandKind.ProjectTest,
                Id: arguments[2],
                ProfileId: arguments[3],
                Json: json));
    }

    private static CliParseResult ParseProjectDiscover(IList<string> arguments)
    {
        if (!TryReadOptions(arguments, allowJson: true, out var values, out var json, out var error))
        {
            return CliParseResult.Failure(error);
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

    private static void Require(Dictionary<string, string> values, string option, List<string> missing)
    {
        if (!values.TryGetValue(option, out var value) || string.IsNullOrWhiteSpace(value))
        {
            missing.Add(option);
        }
    }

    private static CliParseResult ParseProjectIdCommand(
        IList<string> arguments,
        CliCommandKind kind,
        string usage)
    {
        if (arguments.Count is not (3 or 4)
            || string.IsNullOrWhiteSpace(arguments[2])
            || arguments[2].StartsWith("--", StringComparison.Ordinal))
        {
            return CliParseResult.Failure(usage);
        }

        var json = arguments.Count == 4;
        if (json && !Is(arguments[3], "--json"))
        {
            return CliParseResult.Failure(usage);
        }

        return CliParseResult.Success(new CliCommand(kind, Id: arguments[2], Json: json));
    }

    private static bool TryReadOptions(
        IList<string> arguments,
        bool allowJson,
        out Dictionary<string, string> values,
        out bool json,
        out string error)
    {
        values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        json = false;
        for (var index = 2; index < arguments.Count; index++)
        {
            var option = arguments[index];
            if (allowJson && Is(option, "--json"))
            {
                if (json)
                {
                    error = "Option '--json' was supplied more than once.";
                    return false;
                }

                json = true;
                continue;
            }

            if (!option.StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Expected an option name, found '{option}'.";
                return false;
            }

            if (index + 1 >= arguments.Count || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Option '{option}' requires a value.";
                return false;
            }

            if (!values.TryAdd(option, arguments[++index]))
            {
                error = $"Option '{option}' was supplied more than once.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private static bool IsHelp(string value) => Is(value, "--help") || Is(value, "-h") || Is(value, "help");

    private static bool Is(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
