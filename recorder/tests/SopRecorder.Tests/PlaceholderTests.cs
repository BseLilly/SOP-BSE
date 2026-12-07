using SopRecorder.Core;

namespace SopRecorder.Tests;

public class PlaceholderTests
{
    [Fact]
    public void Core_assembly_is_referenced()
    {
        var name = typeof(CoreAssembly).Assembly.GetName().Name;
        Assert.Equal("SopRecorder.Core", name);
    }
}
