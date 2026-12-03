using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PushDaLimits.Core.AgentExchange;

public static class AgentRequestReceiptSerializer
{
    public static string ToMarkdown(AgentRequestReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        var outcome = JsonNamingPolicy.CamelCase.ConvertName(receipt.Outcome.ToString());
        var builder = new StringBuilder(384);
        AppendLine(builder, "# PushDaLimits request receipt");
        AppendLine(builder, string.Empty);
        AppendLine(builder, $"- Request ID: `{Escape(receipt.RequestId ?? "(unidentified)")}`");
        AppendLine(builder, $"- Operation: `{Escape(receipt.OperationId)}`");
        AppendLine(builder, $"- Project: `{Escape(receipt.ProjectId)}`");
        AppendLine(builder, $"- Outcome: `{outcome}`");
        AppendLine(builder, $"- Code: `{Escape(receipt.Code)}`");
        AppendLine(builder, $"- Started (UTC): `{FormatTimestamp(receipt.StartedAtUtc)}`");
        AppendLine(builder, $"- Completed (UTC): `{FormatTimestamp(receipt.CompletedAtUtc)}`");
        AppendLine(builder, $"- HEAD: `{Escape(receipt.HeadSha ?? "(unavailable)")}`");
        AppendLine(builder, $"- State Markdown: `{Escape(receipt.StateMarkdownPath ?? "(not generated)")}`");
        AppendLine(builder, $"- State JSON: `{Escape(receipt.StateJsonPath ?? "(not generated)")}`");
        AppendLine(builder, string.Empty);
        AppendLine(builder, $"- Message: `{Escape(receipt.Message)}`");
        return builder.ToString();
    }

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static string Escape(string value)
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

    private static void AppendLine(StringBuilder builder, string value) => builder.Append(value).Append('\n');
}
