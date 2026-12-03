using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PushDaLimits.Core.AgentExchange;

public static class AgentStateReportSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    static AgentStateReportSerializer()
    {
        JsonOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    }

    public static string ToJson(AgentStateReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, JsonOptions) + "\n";
    }

    public static string ToMarkdown(AgentStateReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var branch = report.IsDetachedHead ? "(detached HEAD)" : report.Branch ?? "(unknown)";
        var head = report.HeadSha ?? "(no commits)";
        var workingTree = report.IsDirty
            ? FormatDirtyState(report)
            : "clean";
        var ancestry = FormatAncestry(report);
        var upstreamState = JsonNamingPolicy.CamelCase.ConvertName(report.UpstreamState.ToString());
        var warnings = report.Warnings.Count == 0
            ? "None"
            : string.Join("; ", report.Warnings.Select(EscapeInlineCode));
        var builder = new StringBuilder(512);
        AppendLine(builder, $"# PushDaLimits state: `{EscapeInlineCode(report.ProjectId)}`");
        AppendLine(builder, string.Empty);
        AppendLine(builder, $"- Generated (UTC): `{report.GeneratedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)}`");
        AppendLine(builder, $"- Branch: `{EscapeInlineCode(branch)}`");
        AppendLine(builder, $"- HEAD: `{EscapeInlineCode(head)}`");
        AppendLine(builder, $"- Working tree: {workingTree}");
        AppendLine(builder, $"- Upstream comparison: `{upstreamState}` ({ancestry})");
        AppendLine(builder, $"- Remote freshness: `{report.DataFreshness}`");
        AppendLine(builder, $"- Change list truncated: `{(report.ChangesTruncated ? "yes" : "no")}`");
        AppendLine(builder, $"- Warnings: {warnings}");
        return builder.ToString();
    }

    private static string FormatDirtyState(AgentStateReport report)
    {
        if (report.TotalChangeCount is not int total)
        {
            return "dirty (aggregate counts unavailable)";
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"dirty ({total} changes; staged {Count(report.TotalStagedCount)}, unstaged {Count(report.TotalUnstagedCount)}, untracked {Count(report.TotalUntrackedCount)}, conflicts {Count(report.TotalConflictCount)})");
    }

    private static string FormatAncestry(AgentStateReport report) =>
        report.Ahead.HasValue && report.Behind.HasValue
            ? string.Create(CultureInfo.InvariantCulture, $"ahead {report.Ahead.Value}, behind {report.Behind.Value}")
            : "counts unavailable";

    private static string Count(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "unknown";

    private static void AppendLine(StringBuilder builder, string value) => builder.Append(value).Append('\n');

    private static string EscapeInlineCode(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character == '`')
            {
                builder.Append("&#96;");
            }
            else
            {
                builder.Append(char.IsControl(character) ? ' ' : character);
            }
        }

        return builder.ToString();
    }
}
