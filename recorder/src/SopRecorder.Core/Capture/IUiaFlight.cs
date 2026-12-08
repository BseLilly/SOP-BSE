namespace SopRecorder.Core.Capture;

/// <summary>
/// Whether a UI Automation call for a process is still running inside that process.
/// The worker consults this before starting another call. Only a guarded process
/// (Revit) reports true; other apps are unchanged.
/// </summary>
public interface IUiaFlight
{
    bool Blocks(string? processName);
}
