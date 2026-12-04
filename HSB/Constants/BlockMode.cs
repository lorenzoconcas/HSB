namespace HSB.Constants;

/// <summary>
/// Defines how to block requests
/// </summary>
public enum BlockMode
{
    None, //no blocking
    AllowList, //accept only requests from ip presents in allowed_ips.txt
    BanList //bans requests from ip presents in banned_ips.txt
}
