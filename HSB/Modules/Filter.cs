using HSB.Components;
using HSB.Constants;

namespace HSB.Modules;

[Module(ModuleType.RequestInterceptor, priority: 100, name: "Request Filter", author: "The HSB Team", description:"A simple modules that controls if a request came from a specific IP and allows/blocks it depending on configuration.")]
public class Filter 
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
                    return ModuleExitCode.Reject; //blocked request
                }
                // The ban list is its own file: a missing banned_ips.txt means "nobody banned yet".
                // (It used to test for allowed_ips.txt here, which silently disabled banning.)
                if (!File.Exists("./banned_ips.txt"))
                {
                    return ModuleExitCode.Continue;
                }

                var bannedIps = File.ReadAllLines("./banned_ips.txt");
                return bannedIps.Contains(clientIp) ? ModuleExitCode.Reject : ModuleExitCode.Continue; //blocked request
            case BLOCK_MODE.OKLIST:
                if (c.PermanentIpList.Any(ip => ip == clientIp))
                {
                    return ModuleExitCode.Continue; //allowed request
                }

              
                if (!File.Exists("./allowed_ips.txt"))
                {
                    return ModuleExitCode.Continue; //no allowed_ips.txt file found, so we allow all requests
                }

                var allowedIps = File.ReadAllLines("./allowed_ips.txt");
                return allowedIps.Contains(clientIp) ? ModuleExitCode.Continue : ModuleExitCode.Reject;
            default:
                return ModuleExitCode.Error;
        }
    }
}