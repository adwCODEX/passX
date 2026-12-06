using passX.Core;
using Xunit;

namespace passX.Tests;

public class CoreSmokeTests
{
    [Fact]
    public void CoreModule_Name_MatchesExpectedAssemblyBoundary()
    {
        Assert.Equal("passX.Core", CoreModule.Name);
    }
}
