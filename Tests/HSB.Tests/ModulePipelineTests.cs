using HSB.Modules.TestProbe;
using Xunit;

namespace HSB.Tests;

public sealed class ModulePipelineTests
{
    [Fact]
    public async Task EveryInterceptorModuleRuns_NotJustTheFirst()
    {
        var server = TestServer.Start(config => config.Get("/ping", (Request req, Response res) => res.Send("pong")));
        var before = ProbeModuleB.Executions;

        var response = await server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.True(ProbeModuleB.Executions > before,
            "a lower-priority RequestInterceptor was skipped because an earlier one returned Continue");
    }
}
