using System.Reflection;

namespace SopRecorder.App;

internal static class AppVersion
{
    public static string Current()
    {
        var info = typeof(AppVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(info))
            return "0.0.0";

        var plus = info.IndexOf('+', StringComparison.Ordinal);
        var text = plus >= 0 ? info[..plus] : info;
        return text.Length == 0 ? "0.0.0" : text;
    }
}
