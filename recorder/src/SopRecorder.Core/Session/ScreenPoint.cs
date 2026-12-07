namespace SopRecorder.Core.Session;

/// <summary>
/// Virtual-screen click in physical pixels, plus the monitor id. JSON <c>screen</c>.
/// </summary>
public readonly record struct ScreenPoint(int X, int Y, int Monitor);
