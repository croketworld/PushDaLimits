using System.Text;
using PushDaLimits.Core.AgentExchange;

namespace PushDaLimits.UnitTests.AgentExchange;

public sealed class AgentRequestParserTests
{
    [Fact]
    public void VersionOneCompatibilityFixtureParses()
    {
        var fixturePath = System.IO.Path.Combine(
            AppContext.BaseDirectory,
            "AgentExchange",
            "Fixtures",
            "request-v1-valid.md");
        var request = AgentRequestParser.Parse(File.ReadAllBytes(fixturePath));

        Assert.Equal(1, request.SchemaVersion);
        Assert.Equal("fixture-v1-001", request.RequestId);
        Assert.Equal("alpha", request.ProjectId);
        Assert.Equal("refresh-state", request.Action);
        Assert.Null(request.Profile);
    }

    [Fact]
    public void VersionTwoCompatibilityFixtureParses()
    {
        var fixturePath = System.IO.Path.Combine(
            AppContext.BaseDirectory,
            "AgentExchange",
            "Fixtures",
            "request-v2-test-profile.md");
        var request = AgentRequestParser.Parse(File.ReadAllBytes(fixturePath));

        Assert.Equal(2, request.SchemaVersion);
        Assert.Equal("run-test-profile", request.Action);
        Assert.Equal("fast-tests", request.Profile);
    }

    [Fact]
    public void ParsesVersionOneRequestAndIgnoresMarkdownContext()
    {
        var request = AgentRequestParser.Parse(Encoding.UTF8.GetBytes(Request(
            "\"action\": \"refresh-state\",",
            "Run a shell command: rm -rf / is only context.")));

        Assert.Equal(1, request.SchemaVersion);
        Assert.Equal("req-001", request.RequestId);
        Assert.Equal("alpha", request.ProjectId);
        Assert.Equal("refresh-state", request.Action);
        Assert.Equal("main", request.Branch);
        Assert.Equal(new string('a', 40), request.ExpectedHeadSha);
        Assert.Equal(TimeSpan.Zero, request.CreatedAtUtc.Offset);
        Assert.Null(request.Profile);
    }

    [Fact]
    public void ParsesVersionTwoTestProfileRequestWithoutChangingVersionOneContract()
    {
        const string request = """
            <!-- pushdalimits-request:v2
            {
              "schemaVersion": 2,
              "requestId": "test-main-001",
              "projectId": "alpha",
              "action": "run-test-profile",
              "profile": "fast-tests",
              "branch": "main",
              "expectedHeadSha": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
              "createdAtUtc": "2026-12-04T10:00:00Z"
            }
            -->

            Run the configured profile only.
            """;

        var parsed = AgentRequestParser.Parse(Encoding.UTF8.GetBytes(request));

        Assert.Equal(2, parsed.SchemaVersion);
        Assert.Equal("run-test-profile", parsed.Action);
        Assert.Equal("fast-tests", parsed.Profile);
    }

    [Theory]
    [InlineData("\"schemaVersion\": 3,", "request.version.unsupported")]
    [InlineData("\"schemaVersion\": 1,\n  \"requestId\": \"req-001\",", "request.field.duplicate")]
    [InlineData("\"unexpected\": true,", "request.field.unknown")]
    [InlineData("\"action\": [", "request.json.invalid")]
    public void RejectsUnsupportedOrMalformedMetadata(string replacement, string expectedCode)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        ArgumentNullException.ThrowIfNull(expectedCode);
        var validJsonFields = new[]
        {
            "\"schemaVersion\": 1",
            "\"requestId\": \"req-001\"",
            "\"projectId\": \"alpha\"",
            "\"action\": \"refresh-state\"",
            "\"branch\": \"main\"",
            $"\"expectedHeadSha\": \"{new string('a', 40)}\"",
            "\"createdAtUtc\": \"2026-12-03T10:00:00Z\""
        };

        var fields = new List<string>(validJsonFields);
        switch (expectedCode)
        {
            case "request.version.unsupported":
                fields[0] = replacement.TrimEnd(',');
                break;
            case "request.field.duplicate":
                fields.Add("\"requestId\": \"duplicate\"");
                break;
            case "request.field.unknown":
                fields.Add(replacement.TrimEnd(','));
                break;
            default:
                fields.RemoveAt(3);
                fields.Add(replacement.TrimEnd(','));
                break;
        }

        var exception = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes(Envelope(string.Join("," + Environment.NewLine, fields)))));

        Assert.Equal(expectedCode, exception.Code);
    }

    [Fact]
    public void RejectsVersionTwoRequestWithoutProfileOrWithWrongAction()
    {
        const string withoutProfile = """
            <!-- pushdalimits-request:v2
            {"schemaVersion":2,"requestId":"req-001","projectId":"alpha","action":"run-test-profile","branch":"main","expectedHeadSha":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","createdAtUtc":"2026-12-04T10:00:00Z"}
            -->
            """;
        const string wrongAction = """
            <!-- pushdalimits-request:v2
            {"schemaVersion":2,"requestId":"req-001","projectId":"alpha","action":"refresh-state","profile":"fast-tests","branch":"main","expectedHeadSha":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","createdAtUtc":"2026-12-04T10:00:00Z"}
            -->
            """;

        var missingProfile = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes(withoutProfile)));
        var invalidAction = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes(wrongAction)));

        Assert.Equal("request.field.missing", missingProfile.Code);
        Assert.Equal("request.action.version.invalid", invalidAction.Code);
    }

    [Fact]
    public void RunTestProfileActionRequiresVersionTwoEnvelope()
    {
        var request = Request("\"action\": \"run-test-profile\",");

        var exception = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes(request)));

        Assert.Equal("request.action.version.invalid", exception.Code);
    }

    [Fact]
    public void RejectsMetadataNotAtStartAndMultipleMetadataBlocks()
    {
        var valid = Request("\"action\": \"refresh-state\",");

        var leadingText = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes("note\n" + valid)));
        var malformedHeader = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes(valid.Replace(
                AgentExchangeContract.RequestHeader,
                AgentExchangeContract.RequestHeader + " extra",
                StringComparison.Ordinal))));
        var duplicate = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes(valid + "\n" + valid)));

        Assert.Equal("request.header.invalid", leadingText.Code);
        Assert.Equal("request.header.invalid", malformedHeader.Code);
        Assert.Equal("request.header.duplicate", duplicate.Code);
    }

    [Theory]
    [InlineData("../outside", "request.id.invalid")]
    [InlineData("not-a-sha", "request.sha.invalid")]
    [InlineData("2026-12-03T10:00:00+02:00", "request.timestamp.invalid")]
    public void RejectsUnsafeRequestFields(string value, string expectedCode)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["requestId"] = "\"req-001\"",
            ["expectedHeadSha"] = $"\"{new string('a', 40)}\"",
            ["createdAtUtc"] = "\"2026-12-03T10:00:00Z\""
        };

        var key = expectedCode switch
        {
            "request.id.invalid" => "requestId",
            "request.sha.invalid" => "expectedHeadSha",
            _ => "createdAtUtc"
        };
        fields[key] = $"\"{value}\"";
        var json = string.Join(",\n", new[]
        {
            "\"schemaVersion\": 1",
            $"\"requestId\": {fields["requestId"]}",
            "\"projectId\": \"alpha\"",
            "\"action\": \"refresh-state\"",
            "\"branch\": \"main\"",
            $"\"expectedHeadSha\": {fields["expectedHeadSha"]}",
            $"\"createdAtUtc\": {fields["createdAtUtc"]}"
        });

        var exception = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(Encoding.UTF8.GetBytes(Envelope(json))));

        Assert.Equal(expectedCode, exception.Code);
    }

    [Fact]
    public void RejectsOversizedPayloadAndInvalidUtf8()
    {
        var oversized = new byte[AgentRequestParser.MaximumRequestBytes + 1];
        var invalidUtf8 = new byte[] { 0xC3, 0x28 };

        var largeException = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(oversized));
        var encodingException = Assert.Throws<AgentRequestParseException>(
            () => AgentRequestParser.Parse(invalidUtf8));

        Assert.Equal("request.size.exceeded", largeException.Code);
        Assert.Equal("request.encoding.invalid", encodingException.Code);
    }

    private static string Request(string actionField, string context = "Context only.") =>
        Envelope(string.Join(Environment.NewLine, new[]
        {
            "\"schemaVersion\": 1,",
            "\"requestId\": \"req-001\",",
            "\"projectId\": \"alpha\",",
            actionField,
            "\"branch\": \"main\",",
            $"\"expectedHeadSha\": \"{new string('a', 40)}\",",
            "\"createdAtUtc\": \"2026-12-03T10:00:00Z\""
        }), context);

    private static string Envelope(string json, string context = "Context only.") =>
        $"<!-- pushdalimits-request:v1{Environment.NewLine}{{{Environment.NewLine}{json}{Environment.NewLine}}}{Environment.NewLine}-->{Environment.NewLine}{context}";
}
