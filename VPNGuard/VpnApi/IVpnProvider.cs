using System.Threading.Tasks;

namespace VPNGuard.VpnApi;

public enum VpnProvider
{
    ProxyCheck,
    VpnDetection
}

public interface IVpnProvider
{
    Task<VpnCheckResult> CheckAsync(string ipAddress);
}