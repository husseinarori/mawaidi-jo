using System.Net;
using System.Net.Sockets;

namespace MawaidiClinics.Api.Services;

public static class UrlSecurityValidator
{
    private static readonly HashSet<string> AllowedGoogleMapsHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "maps.google.com",
        "www.google.com",
        "google.com",
        "maps.app.goo.gl",
        "goo.gl"
    };

    public static (bool IsValid, string? NormalizedUrl, string? ErrorMessageAr) ValidateWebhookUrl(
        string? rawUrl,
        bool allowHttpLocalhost = false)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return (true, null, null);

        var trimmed = rawUrl.Trim();
        if (trimmed.Length > 500 || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return (false, null, "رابط الـ Webhook غير صالح");

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return (false, null, "لا يُسمح بتضمين بيانات اعتماد داخل رابط الـ Webhook");

        var isHttps = uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        var isHttp = uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);

        if (!isHttps && !(allowHttpLocalhost && isHttp && uri.IsLoopback))
            return (false, null, "يجب أن يستخدم رابط الـ Webhook بروتوكول HTTPS الآمن");

        if (!uri.IsDefaultPort && (uri.Port < 1 || uri.Port > 65535))
            return (false, null, "منفذ رابط الـ Webhook غير صالح");

        if (!(allowHttpLocalhost && uri.IsLoopback) && IsBlockedHostOrLiteralIp(uri.DnsSafeHost))
            return (false, null, "عنوان رابط الـ Webhook غير مسموح به أمنياً");

        return (true, uri.ToString(), null);
    }

    public static (bool IsValid, string? NormalizedUrl, string? ErrorMessageAr) ValidateGoogleMapsUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return (true, null, null);

        var trimmed = rawUrl.Trim();
        if (trimmed.Length > 500 || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return (false, null, "رابط خرائط جوجل غير صالح");

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return (false, null, "رابط خرائط جوجل غير صالح");

        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return (false, null, "يجب أن يبدأ رابط خرائط جوجل بـ https://");

        var host = uri.DnsSafeHost;
        if (!AllowedGoogleMapsHosts.Contains(host))
            return (false, null, "يجب أن يكون الرابط من نطاق Google Maps الرسمي فقط");

        if ((host.Equals("www.google.com", StringComparison.OrdinalIgnoreCase) ||
             host.Equals("google.com", StringComparison.OrdinalIgnoreCase) ||
             host.Equals("goo.gl", StringComparison.OrdinalIgnoreCase)) &&
            !uri.AbsolutePath.StartsWith("/maps", StringComparison.OrdinalIgnoreCase))
        {
            return (false, null, "مسار رابط خرائط جوجل غير صالح");
        }

        return (true, trimmed, null);
    }

    public static (bool IsValid, string? NormalizedUrl, string? ErrorMessageAr) ValidatePhotoUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return (true, null, null);

        var trimmed = rawUrl.Trim();
        if (trimmed.Length > 500)
            return (false, null, "رابط الصورة يتجاوز الطول المسموح");

        // Relative safe upload path (e.g., /uploads/doctors/doc_1_xxx.jpg)
        if (trimmed.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            if (trimmed.Contains("..", StringComparison.Ordinal) ||
                trimmed.Contains('\\', StringComparison.Ordinal) ||
                trimmed.Contains(':', StringComparison.Ordinal))
            {
                return (false, null, "مسار الصورة غير صالح");
            }
            return (true, trimmed, null);
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            IsBlockedHostOrLiteralIp(uri.DnsSafeHost))
        {
            return (false, null, "يجب أن يكون رابط الصورة مسار رفع داخلي أو رابط HTTPS عام آمن");
        }

        return (true, trimmed, null);
    }

    public static SocketsHttpHandler CreateSsrfSafeHandler(bool allowHttpLocalhost = false)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = async (context, cancellationToken) =>
            {
                var host = context.DnsEndPoint.Host;
                IPAddress[] addresses;

                if (IPAddress.TryParse(host, out var literalIp))
                {
                    addresses = new[] { literalIp };
                }
                else
                {
                    addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
                }

                if (addresses.Length == 0)
                    throw new HttpRequestException("Webhook DNS resolution returned no addresses.");

                IPAddress? chosen = null;
                foreach (var ip in addresses)
                {
                    if (IsBlockedIpAddress(ip, allowLoopback: allowHttpLocalhost))
                        throw new HttpRequestException($"Webhook target IP is blocked by SSRF policy: {ip}");
                    chosen ??= ip;
                }

                var socket = new Socket(chosen!.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                {
                    NoDelay = true
                };

                try
                {
                    await socket.ConnectAsync(new IPEndPoint(chosen, context.DnsEndPoint.Port), cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
    }

    public static bool IsBlockedHostOrLiteralIp(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return true;

        var h = host.Trim().TrimEnd('.');
        if (h.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            h.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
            h.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
            h.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IPAddress.TryParse(h, out var ip))
            return IsBlockedIpAddress(ip, allowLoopback: false);

        return false;
    }

    public static bool IsBlockedIpAddress(IPAddress ip, bool allowLoopback = false)
    {
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (IPAddress.IsLoopback(ip))
            return !allowLoopback;

        if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.Broadcast))
            return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            // 0.0.0.0/8 ("This host")
            if (b[0] == 0) return true;
            // 10.0.0.0/8
            if (b[0] == 10) return true;
            // 100.64.0.0/10 (Carrier-grade NAT)
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;
            // 127.0.0.0/8 (Loopback)
            if (b[0] == 127) return !allowLoopback;
            // 169.254.0.0/16 (Link-local / Cloud Metadata)
            if (b[0] == 169 && b[1] == 254) return true;
            // 172.16.0.0/12 (Private)
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
            // 192.0.0.0/24 & 192.0.2.0/24
            if (b[0] == 192 && b[1] == 0 && (b[2] == 0 || b[2] == 2)) return true;
            // 192.168.0.0/16 (Private)
            if (b[0] == 192 && b[1] == 168) return true;
            // 198.18.0.0/15 (Benchmarking)
            if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) return true;
            // 198.51.100.0/24, 203.0.113.0/24 (Documentation)
            if ((b[0] == 198 && b[1] == 51 && b[2] == 100) || (b[0] == 203 && b[1] == 0 && b[2] == 113)) return true;
            // 224.0.0.0/4 (Multicast) and >= 240.0.0.0 (Reserved)
            if (b[0] >= 224) return true;
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6Multicast || ip.IsIPv6SiteLocal || ip.IsIPv6Teredo)
                return true;

            var b = ip.GetAddressBytes();
            // Unique Local Address (fc00::/7)
            if ((b[0] & 0xFE) == 0xFC) return true;
            return false;
        }

        return true;
    }
}
