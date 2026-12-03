namespace PushDaLimits.Core.Configuration;

public sealed record AppConfiguration
{
    public const int CurrentSchemaVersion = 1;

    [System.Text.Json.Serialization.JsonRequired]
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public List<ProjectRegistration> Projects { get; init; } = [];
}
