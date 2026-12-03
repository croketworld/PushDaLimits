namespace PushDaLimits.Infrastructure.Configuration;

public sealed class ConfigurationStoreException : Exception
{
    public ConfigurationStoreException(string message)
        : base(message)
    {
    }

    public ConfigurationStoreException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ConfigurationStoreException()
        : this("Configuration store operation failed.")
    {
    }
}
