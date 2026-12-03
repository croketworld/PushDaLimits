namespace PushDaLimits.Cli;

internal sealed record CliParseResult(CliCommand? Command, string? Error)
{
    public bool IsSuccess => Command is not null && Error is null;

    public static CliParseResult Success(CliCommand command) => new(command, null);

    public static CliParseResult Failure(string error) => new(null, error);
}
