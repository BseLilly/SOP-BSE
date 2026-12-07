namespace SopRecorder.Core.Capture;

public interface IForegroundProbe
{
    /// <summary>
    /// <paramref name="foregroundHwnd"/> 0 means the probe should read the current foreground window.
    /// </summary>
    ForegroundTarget Probe(long foregroundHwnd);
}
