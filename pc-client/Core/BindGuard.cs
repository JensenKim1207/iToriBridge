using System.Net;
using System.Net.Sockets;

namespace IToriBridge.Core;

public sealed class BindRefusedException : Exception { public BindRefusedException(string m) : base(m) { } }

/// <summary>The bridge listens only on one specific local IPv4 address. Wildcard addresses are refused in code.</summary>
public static class BindGuard
{
    public static void Validate(IPAddress address)
    {
        ValidateAny(address);
        if (address.AddressFamily != AddressFamily.InterNetwork)
            throw new BindRefusedException(Loc.T("ErrBindAny"));
        if (!NetworkInfo.List().Any(a => a.Address.Equals(address)))
            throw new BindRefusedException(Loc.F("CheckAdapterBad", address));
    }

    /// <summary>Refuses wildcard / broadcast addresses (IPv4 or IPv6). Used by the mDNS responder, which binds one interface address each.</summary>
    public static void ValidateAny(IPAddress address)
    {
        if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.None) ||
            address.Equals(IPAddress.Broadcast) || address.Equals(IPAddress.IPv6None))
            throw new BindRefusedException(Loc.T("ErrBindAny"));
    }
}
