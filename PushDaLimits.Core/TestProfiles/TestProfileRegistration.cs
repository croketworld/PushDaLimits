namespace PushDaLimits.Core.TestProfiles;

public sealed record TestProfileRegistration(
    string Id,
    string Executable,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    int TimeoutSeconds,
    IReadOnlyList<string> AllowedEnvironmentVariables)
{
    public const int DefaultMaximumOutputCharacters = 65_536;
    public const int MinimumMaximumOutputCharacters = 1_024;
    public const int MaximumMaximumOutputCharacters = 1_048_576;
    public const int MaximumTimeoutSeconds = 21_600;
    public const int MaximumArguments = 256;
    public const int MaximumEnvironmentVariables = 64;

    public int MaximumOutputCharacters { get; init; } = DefaultMaximumOutputCharacters;
}
