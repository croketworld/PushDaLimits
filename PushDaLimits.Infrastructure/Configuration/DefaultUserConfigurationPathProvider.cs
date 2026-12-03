namespace PushDaLimits.Infrastructure.Configuration;

public sealed class DefaultUserConfigurationPathProvider : IUserConfigurationPathProvider
{
    public string GetConfigurationFilePath()
    {
        var overridePath = Environment.GetEnvironmentVariable("PUSHDALIMITS_CONFIG_PATH");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return Path.GetFullPath(overridePath);
        }

        if (OperatingSystem.IsWindows())
        {
            var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localApplicationData))
            {
                throw new InvalidOperationException("Windows LocalAppData is not available for PushDaLimits configuration.");
            }

            return Path.Combine(localApplicationData, "PushDaLimits", "config.json");
        }

        var xdgConfigurationHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdgConfigurationHome))
        {
            return Path.Combine(xdgConfigurationHome, "pushdalimits", "config.json");
        }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(userProfile))
        {
            throw new InvalidOperationException("A user configuration directory is not available for PushDaLimits.");
        }

        return Path.Combine(userProfile, ".config", "pushdalimits", "config.json");
    }
}
