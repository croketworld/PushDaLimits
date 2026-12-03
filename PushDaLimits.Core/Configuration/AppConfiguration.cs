using System.Collections.ObjectModel;

namespace PushDaLimits.Core.Configuration;

public sealed record AppConfiguration
{
    public const int CurrentSchemaVersion = 1;

    [System.Text.Json.Serialization.JsonRequired]
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public Collection<ProjectRegistration> Projects { get; init; } = new();
}
