namespace PushDaLimits.UnitTests.Helpers;

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PushDaLimits.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string CreateDirectory(string name)
    {
        var path = System.IO.Path.Combine(Path, name);
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        if (!Directory.Exists(Path))
        {
            return;
        }

        var pending = new Stack<(string Path, bool VisitAfterChildren)>();
        pending.Push((Path, VisitAfterChildren: false));
        while (pending.TryPop(out var entry))
        {
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(entry.Path);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                continue;
            }

            var isDirectory = (attributes & FileAttributes.Directory) != 0;
            var isReparsePoint = (attributes & FileAttributes.ReparsePoint) != 0;
            if (isReparsePoint)
            {
                if (isDirectory)
                {
                    Directory.Delete(entry.Path, recursive: false);
                }
                else
                {
                    File.Delete(entry.Path);
                }

                continue;
            }

            if (isDirectory && !entry.VisitAfterChildren)
            {
                pending.Push((entry.Path, VisitAfterChildren: true));
                foreach (var child in Directory.EnumerateFileSystemEntries(entry.Path, "*", SearchOption.TopDirectoryOnly))
                {
                    pending.Push((child, VisitAfterChildren: false));
                }

                continue;
            }

            File.SetAttributes(entry.Path, FileAttributes.Normal);
            if (isDirectory)
            {
                Directory.Delete(entry.Path, recursive: false);
            }
            else
            {
                File.Delete(entry.Path);
            }
        }
    }
}
