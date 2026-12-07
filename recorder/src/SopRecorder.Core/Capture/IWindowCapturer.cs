using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// PNG bytes for a physical-pixel rectangle. Null when capture fails.
/// Implementations must not draw highlights into the image.
/// </summary>
public interface IWindowCapturer
{
    byte[]? CapturePng(Bounds bounds);
}
