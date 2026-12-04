using System.Globalization;
using System.Text;
using System.Text.Json;
using PushDaLimits.Core.TestProfiles;

namespace PushDaLimits.Core.AgentExchange;

public static class AgentRequestParser
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly HashSet<string> VersionOneFields = new(StringComparer.Ordinal)
    {
        "schemaVersion",
        "requestId",
        "projectId",
        "action",
        "branch",
        "expectedHeadSha",
        "createdAtUtc"
    };
    private static readonly HashSet<string> VersionTwoFields = new(VersionOneFields, StringComparer.Ordinal)
    {
        "profile"
    };

    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 8
    };

    public const int MaximumRequestBytes = AgentExchangeContract.MaximumRequestBytes;

    public static AgentRequest Parse(ReadOnlySpan<byte> content)
    {
        if (content.Length > MaximumRequestBytes)
        {
            throw new AgentRequestParseException(
                "request.size.exceeded",
                $"Request files cannot exceed {MaximumRequestBytes} bytes.");
        }

        string markdown;
        try
        {
            markdown = StrictUtf8.GetString(content);
        }
        catch (DecoderFallbackException exception)
        {
            throw new AgentRequestParseException(
                "request.encoding.invalid",
                "The request must be valid UTF-8.",
                exception);
        }

        if (markdown.StartsWith('\uFEFF', StringComparison.Ordinal))
        {
            markdown = markdown[1..];
        }

        var (headerVersion, json, context) = ExtractEnvelope(markdown);
        if (context.Contains(AgentExchangeContract.RequestMarkerPrefix, StringComparison.Ordinal))
        {
            throw new AgentRequestParseException(
                "request.header.duplicate",
                "A request must contain exactly one metadata block at the beginning.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(Encoding.UTF8.GetBytes(json), JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new AgentRequestParseException(
                "request.json.invalid",
                "The request metadata is not valid JSON.",
                exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new AgentRequestParseException(
                    "request.json.invalid",
                    "The request metadata must be a JSON object.");
            }

            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!fields.TryAdd(property.Name, property.Value))
                {
                    throw new AgentRequestParseException(
                        "request.field.duplicate",
                        "The request metadata contains a duplicate field.");
                }

            }

            var schemaVersion = GetInteger(fields, "schemaVersion");
            if (schemaVersion is not (AgentExchangeContract.RequestSchemaVersionV1 or AgentExchangeContract.RequestSchemaVersionV2))
            {
                throw new AgentRequestParseException(
                    "request.version.unsupported",
                    $"Request schema version {schemaVersion} is not supported.");
            }

            if (schemaVersion != headerVersion)
            {
                throw new AgentRequestParseException(
                    "request.version.mismatch",
                    "The request header version does not match schemaVersion.");
            }

            var supportedFields = schemaVersion == AgentExchangeContract.RequestSchemaVersionV1
                ? VersionOneFields
                : VersionTwoFields;
            var unknownField = fields.Keys.FirstOrDefault(field => !supportedFields.Contains(field));
            if (unknownField is not null)
            {
                throw new AgentRequestParseException(
                    "request.field.unknown",
                    $"Request metadata field '{unknownField}' is not supported by schema version {schemaVersion}.");
            }

            var requestId = GetString(fields, "requestId");
            if (!IsValidRequestId(requestId))
            {
                throw new AgentRequestParseException(
                    "request.id.invalid",
                    "Request IDs must be 1–64 ASCII letters, digits, dots, underscores, or hyphens, and cannot be dot path segments.");
            }

            var projectId = GetString(fields, "projectId");
            if (!IsValidProjectId(projectId))
            {
                throw new AgentRequestParseException(
                    "request.project.invalid",
                    "The request must name a valid registered project ID.");
            }

            var action = GetString(fields, "action");
            if (action.Length > 64 || action.Any(character => !(char.IsAsciiLetterLower(character) || character == '-')))
            {
                throw new AgentRequestParseException(
                    "request.action.invalid",
                    "The request action must use lowercase ASCII letters and hyphens.");
            }

            if (schemaVersion == AgentExchangeContract.RequestSchemaVersionV1
                && string.Equals(action, TestProfileContract.AgentRequestAction, StringComparison.Ordinal))
            {
                throw new AgentRequestParseException(
                    "request.action.version.invalid",
                    "The run-test-profile action requires request schema version 2.");
            }

            string? profile = null;
            if (schemaVersion == AgentExchangeContract.RequestSchemaVersionV2)
            {
                profile = GetString(fields, "profile");
                if (!IsValidProfileId(profile))
                {
                    throw new AgentRequestParseException(
                        "request.profile.invalid",
                        "The profile field must be a valid registered test profile ID.");
                }

                if (!string.Equals(action, TestProfileContract.AgentRequestAction, StringComparison.Ordinal))
                {
                    throw new AgentRequestParseException(
                        "request.action.version.invalid",
                        "Schema version 2 supports only the run-test-profile action.");
                }
            }

            var branch = GetString(fields, "branch");
            if (branch.Length > 255 || branch.Any(char.IsControl))
            {
                throw new AgentRequestParseException(
                    "request.branch.invalid",
                    "The requested branch is empty or contains unsupported characters.");
            }

            var expectedHeadSha = GetString(fields, "expectedHeadSha");
            if (!IsValidSha(expectedHeadSha))
            {
                throw new AgentRequestParseException(
                    "request.sha.invalid",
                    "The expected HEAD must be a 40- or 64-character hexadecimal commit ID.");
            }

            var createdAtText = GetString(fields, "createdAtUtc");
            if (!DateTimeOffset.TryParseExact(
                    createdAtText,
                    ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var createdAtUtc))
            {
                throw new AgentRequestParseException(
                    "request.timestamp.invalid",
                    "createdAtUtc must be an ISO 8601 UTC timestamp ending in Z.");
            }

            return new AgentRequest(
                schemaVersion,
                requestId,
                projectId,
                action,
                branch,
                expectedHeadSha,
                createdAtUtc,
                profile);
        }
    }

    public static bool IsValidRequestId(string value)
    {
        if (string.IsNullOrEmpty(value)
            || value.Length > 64
            || value is "." or "..")
        {
            return false;
        }

        return value.All(character =>
            char.IsAsciiLetterOrDigit(character)
            || character is '.' or '_' or '-');
    }

    private static (int Version, string Json, string Context) ExtractEnvelope(string markdown)
    {
        if (!markdown.StartsWith(AgentExchangeContract.RequestHeaderPrefix, StringComparison.Ordinal))
        {
            throw new AgentRequestParseException(
                "request.header.invalid",
                "The request must start with a supported pushdalimits-request version header.");
        }

        var markerEnd = markdown.IndexOf(
            '\n',
            AgentExchangeContract.RequestHeaderPrefix.Length,
            StringComparison.Ordinal);
        if (markerEnd < 0)
        {
            throw InvalidHeader();
        }

        var versionText = markdown[AgentExchangeContract.RequestHeaderPrefix.Length..markerEnd].TrimEnd('\r');
        if (!int.TryParse(versionText, NumberStyles.None, CultureInfo.InvariantCulture, out var headerVersion))
        {
            throw InvalidHeader();
        }

        var afterMarker = markdown.AsSpan(markerEnd);
        if (!afterMarker.StartsWith("\n", StringComparison.Ordinal)
            && !afterMarker.StartsWith("\r\n", StringComparison.Ordinal))
        {
            throw InvalidHeader();
        }

        var jsonStart = markerEnd + 1;
        var closeStart = markdown.IndexOf("\n-->", jsonStart, StringComparison.Ordinal);
        if (closeStart < 0)
        {
            throw InvalidHeader();
        }

        var jsonEnd = closeStart > jsonStart && markdown[closeStart - 1] == '\r'
            ? closeStart - 1
            : closeStart;
        var afterHeader = closeStart + 4;
        if (afterHeader < markdown.Length && markdown[afterHeader] == '\r')
        {
            afterHeader++;
        }

        if (afterHeader < markdown.Length && markdown[afterHeader] == '\n')
        {
            afterHeader++;
        }

        return (headerVersion, markdown[jsonStart..jsonEnd], markdown[afterHeader..]);
    }

    private static string GetString(Dictionary<string, JsonElement> fields, string name)
    {
        if (!fields.TryGetValue(name, out var value))
        {
            throw new AgentRequestParseException(
                "request.field.missing",
                $"Required request field '{name}' is missing.");
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new AgentRequestParseException(
                "request.field.invalid",
                $"Request field '{name}' must be a string.");
        }

        var result = value.GetString();
        if (string.IsNullOrWhiteSpace(result))
        {
            throw new AgentRequestParseException(
                "request.field.invalid",
                $"Request field '{name}' cannot be empty.");
        }

        return result;
    }

    private static int GetInteger(Dictionary<string, JsonElement> fields, string name)
    {
        if (!fields.TryGetValue(name, out var value))
        {
            throw new AgentRequestParseException(
                "request.field.missing",
                $"Required request field '{name}' is missing.");
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var result))
        {
            throw new AgentRequestParseException(
                "request.field.invalid",
                $"Request field '{name}' must be an integer.");
        }

        return result;
    }

    private static bool IsValidProjectId(string value)
    {
        if (value.Length is < 1 or > 63)
        {
            return false;
        }

        return (char.IsAsciiLetterLower(value[0]) || char.IsAsciiDigit(value[0]))
            && value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');
    }

    private static bool IsValidProfileId(string value) =>
        value.Length is >= 1 and <= 63
        && (char.IsAsciiLetterLower(value[0]) || char.IsAsciiDigit(value[0]))
        && value.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');

    private static bool IsValidSha(string value) =>
        value.Length is 40 or 64 && value.All(Uri.IsHexDigit);

    private static AgentRequestParseException InvalidHeader() => new(
        "request.header.invalid",
        "The request metadata comment is incomplete or malformed.");
}
