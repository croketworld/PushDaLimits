using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PushDaLimits.Core.TestProfiles;

public static class TestRunReportSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public static string ToJson(TestRunRecord result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result, JsonOptions) + "\n";
    }

    public static string ToMarkdown(TestRunRecord result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var builder = new StringBuilder(512 + result.StandardOutput.Length + result.StandardError.Length);
        builder.Append("# Test profile result\n\n")
            .Append("- Project: `").Append(EscapeInline(result.ProjectId)).Append("`\n")
            .Append("- Profile: `").Append(EscapeInline(result.ProfileId)).Append("`\n")
            .Append("- Run ID: `").Append(EscapeInline(result.RunId)).Append("`\n")
            .Append("- Outcome: `").Append(JsonNamingPolicy.CamelCase.ConvertName(result.Outcome.ToString())).Append("`\n")
            .Append("- Tested HEAD: `").Append(EscapeInline(result.TestedHeadSha)).Append("`\n")
            .Append("- Current HEAD: `").Append(EscapeInline(result.CurrentHeadSha ?? "(unavailable)")).Append("`\n")
            .Append("- Stale: `").Append(result.IsStale ? "true" : "false").Append("`\n")
            .Append("- Started (UTC): `").Append(FormatTimestamp(result.StartedAtUtc)).Append("`\n")
            .Append("- Completed (UTC): `").Append(FormatTimestamp(result.CompletedAtUtc)).Append("`\n")
            .Append("- Duration (ms): `").Append(result.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)).Append("`\n")
            .Append("- Exit code: `").Append(result.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "(none)").Append("`\n")
            .Append("- Output truncated: `").Append(result.OutputTruncated ? "true" : "false").Append("`\n");

        if (result.ErrorCode is not null)
        {
            builder.Append("- Error: `").Append(EscapeInline(result.ErrorCode)).Append("` — ")
                .Append(EscapeInline(result.ErrorMessage ?? string.Empty)).Append('\n');
        }

        AppendCodeBlock(builder, "Standard output", result.StandardOutput);
        AppendCodeBlock(builder, "Standard error", result.StandardError);
        return builder.ToString();
    }

    private static void AppendCodeBlock(StringBuilder builder, string heading, string content)
    {
        var safeContent = SanitizeLog(content);
        var fence = new string('`', Math.Max(3, LongestRun(safeContent, '`') + 1));
        builder.Append("\n## ").Append(heading).Append("\n\n").Append(fence).Append('\n');
        if (safeContent.Length > 0)
        {
            builder.Append(safeContent);
            if (safeContent[^1] != '\n')
            {
                builder.Append('\n');
            }
        }

        builder.Append(fence).Append('\n');
    }

    private static string SanitizeLog(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character == '\n' || character == '\t')
            {
                builder.Append(character);
            }
            else if (character == '\r')
            {
                builder.Append("\\r");
            }
            else if (char.IsControl(character))
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    private static int LongestRun(string value, char character)
    {
        var longest = 0;
        var current = 0;
        foreach (var item in value)
        {
            current = item == character ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }

        return longest;
    }

    private static string EscapeInline(string value)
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

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
