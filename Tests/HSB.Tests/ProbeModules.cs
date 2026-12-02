using HSB.Components;

namespace HSB.Modules.TestProbe;

/// <summary>Highest priority and "Continue": it used to stop every other interceptor from running.</summary>
[Module(ModuleType.RequestInterceptor, priority: 200, name: "Probe A", author: "tests", description: "returns Continue")]
public class ProbeModuleA
{
    [ModuleInvokeMethod]
    public ModuleExitCode Run(Request req) => ModuleExitCode.Continue;
}

[Module(ModuleType.RequestInterceptor, priority: 50, name: "Probe B", author: "tests", description: "records that it ran")]
public class ProbeModuleB
{
    public static int Executions;

    [ModuleInvokeMethod]
    public ModuleExitCode Run(Request req)
    {
        Interlocked.Increment(ref Executions);
        return ModuleExitCode.Continue;
    }
}
