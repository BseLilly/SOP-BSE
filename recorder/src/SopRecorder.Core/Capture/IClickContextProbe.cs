namespace SopRecorder.Core.Capture;

public interface IClickContextProbe
{
    ClickCaptureContext Probe(int x, int y, long foregroundHwnd);
}
