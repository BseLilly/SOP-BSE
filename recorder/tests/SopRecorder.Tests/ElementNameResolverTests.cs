using SopRecorder.Core.Capture;

namespace SopRecorder.Tests;

public class ElementNameResolverTests
{
    [Theory(DisplayName = "Name fallback order")]
    [InlineData("Name", "Legacy", "Help", "Label", "Child", "Name")]
    [InlineData("", "Legacy", "Help", "Label", "Child", "Legacy")]
    [InlineData("  ", "Legacy", "Help", "Label", "Child", "Legacy")]
    [InlineData(null, null, "Help", "Label", "Child", "Help")]
    [InlineData(null, " ", "Help", "Label", "Child", "Help")]
    [InlineData(null, null, null, "Label", "Child", "Label")]
    [InlineData(null, null, "  ", "Label", "Child", "Label")]
    [InlineData(null, null, null, null, "Child", "Child")]
    [InlineData(null, null, null, null, "  ", null)]
    public void Name_fallback_order(
        string? name,
        string? legacy,
        string? help,
        string? label,
        string? child,
        string? expected)
    {
        var resolved = ElementNameResolver.Resolve(new NameCandidates(name, legacy, help, label, child));
        Assert.Equal(expected, resolved);
    }
}
