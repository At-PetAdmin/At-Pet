using System.Runtime.CompilerServices;

namespace AtPet.Companion.Tests;

static class TestEnvironment
{
    /// <summary>The README sets AT_PET_PORT for trying a build. Here it would send every gateway to the same port.</summary>
    [ModuleInitializer]
    internal static void ForgetPort() => Environment.SetEnvironmentVariable("AT_PET_PORT", null);
}
