using System.Globalization;
using System.Text.Json;

var arguments = args;
var index = 0;
while (index < arguments.Length)
{
    var option = arguments[index++];
    switch (option)
    {
        case "--emit-out":
            await Console.Out.WriteLineAsync(ReadValue(arguments, ref index, option)).ConfigureAwait(false);
            break;
        case "--emit-err":
            await Console.Error.WriteLineAsync(ReadValue(arguments, ref index, option)).ConfigureAwait(false);
            break;
        case "--exit":
            return int.Parse(ReadValue(arguments, ref index, option), CultureInfo.InvariantCulture);
        case "--sleep-ms":
            await Task.Delay(int.Parse(ReadValue(arguments, ref index, option), CultureInfo.InvariantCulture)).ConfigureAwait(false);
            break;
        case "--flood":
            var count = int.Parse(ReadValue(arguments, ref index, option), CultureInfo.InvariantCulture);
            await Console.Out.WriteAsync(new string('x', count)).ConfigureAwait(false);
            break;
        case "--emit-env":
            await Console.Out.WriteLineAsync(Environment.GetEnvironmentVariable(ReadValue(arguments, ref index, option))).ConfigureAwait(false);
            break;
        case "--echo-args":
            await Console.Out.WriteAsync(JsonSerializer.Serialize(arguments[index..])).ConfigureAwait(false);
            return 0;
        default:
            await Console.Error.WriteLineAsync("Unknown helper option.").ConfigureAwait(false);
            return 2;
    }
}

return 0;

static string ReadValue(string[] arguments, ref int index, string option)
{
    if (index >= arguments.Length)
    {
        throw new ArgumentException($"Missing value for {option}.");
    }

    return arguments[index++];
}
