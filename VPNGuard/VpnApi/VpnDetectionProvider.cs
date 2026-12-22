using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using VPNGuard.ApiFeatures;

namespace VPNGuard.VpnApi;

public sealed class VpnDetectionProvider(HttpClient client) : IVpnProvider
{
    public static string Name => "vpndetection.io";

    // The proxy flags are only in a paid plan's answers.
    private static readonly (string Name, string Field)[] Flags =
    [
        ("VPN", "is_vpn"),
        ("Tor", "is_tor"),
        ("Residential proxy", "is_resproxy"),
        ("Datacenter proxy", "is_dcproxy"),
        ("Mobile proxy", "is_mobproxy"),
        ("ISP proxy", "is_ispproxy"),
        ("Public proxy", "is_pubproxy")
    ];

    public async Task<VpnCheckResult> CheckAsync(string ipAddress)
    {
        var config = VpnGuard.Singleton.Config;

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.vpndetection.io/{Uri.EscapeDataString(ipAddress)}");
        request.Headers.TryAddWithoutValidation("User-Agent", "VPNGuard");
        if (!string.IsNullOrWhiteSpace(config.VpnDetectionApiKey))
            request.Headers.TryAddWithoutValidation("X-Api-Key", config.VpnDetectionApiKey.Trim());

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        LogManager.Debug($"vpndetection.io response: {body}");

        if (!response.IsSuccessStatusCode)
            return VpnCheckResult.Failed(Name, $"HTTP {(int)response.StatusCode} {response.StatusCode}");

        using var doc = JsonDocument.Parse(body);
        return Parse(ipAddress, doc.RootElement, config);
    }

    private static VpnCheckResult Parse(string ipAddress, JsonElement root, Config config)
    {
        var reasons = new List<string>();
        foreach (var (name, field) in Flags)
            if (GetBool(root, field))
                reasons.Add(name);

        var isVpn = reasons.Count > 0;
        if (GetBool(root, "is_hosting"))
        {
            reasons.Add("Hosting");
            if (config.BlockHostingProviders) isVpn = true;
        }

        // Without a key, some answers have no is_vpn. That is unknown, not clean.
        if (!isVpn && !root.TryGetProperty("is_vpn", out _))
            return VpnCheckResult.Failed(Name, "No VPN flag in the response. Set VpnDetectionApiKey to always get it.");

        var asn = GetObject(root, "asn");
        var location = GetObject(root, "location");

        return new VpnCheckResult
        {
            Success = true,
            IsVpn = isVpn,
            Provider = Name,
            Ip = ipAddress,
            Hostname = GetString(root, "hostname"),
            CountryName = GetString(location, "country_name"),
            CountryCode = GetString(location, "country"),
            Isp = GetString(asn, "name"),
            Asn = GetAsn(asn),
            Operator = GetString(GetObject(root, "vpn"), "provider_name"),
            DetectionReason = reasons.Count > 0 ? string.Join(", ", reasons) : "Clean"
        };
    }

    private static string GetAsn(JsonElement? asn)
    {
        return asn is { } obj && obj.TryGetProperty("asn", out var v) && v.TryGetInt64(out var number) && number > 0
            ? $"AS{number}"
            : null;
    }

    private static JsonElement? GetObject(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;
    }

    private static string GetString(JsonElement? obj, string name)
    {
        return obj is { } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
    }

    private static bool GetBool(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    }
}