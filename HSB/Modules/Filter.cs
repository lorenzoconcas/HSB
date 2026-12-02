using HSB.Components;
using HSB.Constants;
using HSB.Utils;

namespace HSB.Modules;

[Module(ModuleType.RequestInterceptor, priority: 100, name: "Request Filter", author: "The HSB Team", description:"A simple modules that controls if a request came from a specific IP and allows/blocks it depending on configuration.")]
internal class Filter 
{
    [ModuleInvokeMethod]
    public ModuleExitCode Process(Configuration c, ref Request req, ref Response res)
    {
        var clientIp = req.ClientIp;
        var blockMode = c.BlockMode;
        
        
        switch (blockMode)
        {
            case BLOCK_MODE.NONE: return ModuleExitCode.Continue; //no blocking
            case BLOCK_MODE.BANLIST:
                if (c.PermanentIpList.Any(ip => ip == clientIp))
                {
                    return Deny(c, res, clientIp, "permanently banned");
                }

                // A missing banned_ips.txt means "nobody banned yet".
                return IpListStore.Contains("./banned_ips.txt", clientIp)
                    ? Deny(c, res, clientIp, "banned")
                    : ModuleExitCode.Continue;
            case BLOCK_MODE.OKLIST:
                if (c.PermanentIpList.Any(ip => ip == clientIp))
                {
                    return ModuleExitCode.Continue; //allowed request
                }

                // Fail closed: an allow list that cannot be read must not turn into "allow everyone".
                if (!IpListStore.Exists("./allowed_ips.txt"))
                {
                    c.Debug.WARNING("BlockMode is OKLIST but allowed_ips.txt does not exist: only PermanentIpList is allowed");
                    return Deny(c, res, clientIp, "not in the allow list (allowed_ips.txt missing)");
                }

                return IpListStore.Contains("./allowed_ips.txt", clientIp)
                    ? ModuleExitCode.Continue
                    : Deny(c, res, clientIp, "not in the allow list");
            default:
                return ModuleExitCode.Error;
        }
    }

    private static ModuleExitCode Deny(Configuration c, Response res, string clientIp, string reason)
    {
        c.Debug.WARNING($"Request from {clientIp} refused by the IP filter ({reason})");
        new Error(res, c, "Forbidden", HttpCodes.FORBIDDEN).Throw();
        return ModuleExitCode.Reject;
    }
}
