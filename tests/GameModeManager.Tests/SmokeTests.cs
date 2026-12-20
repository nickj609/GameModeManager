namespace GameModeManager.Tests;

public class SmokeTests
{
    // The plugin's assembly and its references load outside a server
    [Fact]
    public void PluginAssemblyLoads() => Assert.Equal("GameModeManager", typeof(Plugin).Assembly.GetName().Name);
}
