namespace SopRecorder.Tests;

internal sealed class TempSessionRoot : IDisposable
{
    public TempSessionRoot()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sop-t003", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
