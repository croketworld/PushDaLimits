using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PushDaLimits.Core.Configuration;

namespace PushDaLimits.Infrastructure.Configuration;

public sealed class JsonAppConfigurationStore : IAppConfigurationStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly string _configurationFilePath;

    public JsonAppConfigurationStore(string configurationFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationFilePath);
        _configurationFilePath = Path.GetFullPath(configurationFilePath);
    }

    public async Task<AppConfiguration> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(_configurationFilePath))
        {
            return new AppConfiguration();
        }

        try
        {
            var json = await File.ReadAllTextAsync(_configurationFilePath, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<AppConfiguration>(json, SerializerOptions)
                ?? throw new ConfigurationStoreException(
                    $"Configuration file at '{_configurationFilePath}' is empty. Replace it with valid PushDaLimits JSON.");
        }
        catch (JsonException exception)
        {
            throw new ConfigurationStoreException(
                $"Configuration file at '{_configurationFilePath}' is not valid JSON. Repair or move the file, then run config init.",
                exception);
        }
        catch (IOException exception)
        {
            throw new ConfigurationStoreException(
                $"Unable to read configuration file at '{_configurationFilePath}'. Check that the file is accessible.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new ConfigurationStoreException(
                $"Access to configuration file at '{_configurationFilePath}' was denied. Check its permissions.",
                exception);
        }
    }

    public async Task SaveAsync(AppConfiguration configuration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        cancellationToken.ThrowIfCancellationRequested();

        var directory = Path.GetDirectoryName(_configurationFilePath)
            ?? throw new ConfigurationStoreException("The configuration file path must have a parent directory.");
        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(_configurationFilePath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            Directory.CreateDirectory(directory);
            var json = JsonSerializer.Serialize(configuration, SerializerOptions);
            await File.WriteAllTextAsync(temporaryPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken).ConfigureAwait(false);
            File.Move(temporaryPath, _configurationFilePath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationStoreException(
                $"Unable to save configuration file at '{_configurationFilePath}'. Check that its directory is writable.",
                exception);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Temporary-file cleanup must not hide the original storage error.
            }
        }
    }

    public Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(File.Exists(_configurationFilePath));
    }
}
