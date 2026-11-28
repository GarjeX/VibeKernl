---
name: ssrf-safe-connectors
description: Use when implementing outbound HTTP clients, webhook dispatchers, or external integration connectors in .NET 10 to prevent SSRF attacks.
---

# SSRF-Safe Outbound HTTP Connectors SOP (.NET 10)

## 1. URL Pre-Validation

- Require `Uri.TryCreate(url, UriKind.Absolute, out var uri)`.
- In production, require `uri.Scheme == Uri.UriSchemeHttps` (allow `http` only in explicit local development).
- Reject URLs with embedded userinfo (`uri.UserInfo` non-empty).

## 2. Socket-Level IP Filtering (`SocketsHttpHandler.ConnectCallback`)

DNS can resolve to private/metadata IPs (or via DNS rebinding). Always resolve DNS and validate every `IPAddress` inside `ConnectCallback` right before opening the socket:

```csharp
public static SocketsHttpHandler CreateSsrfSafeHandler()
{
    return new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        ConnectCallback = async (context, cancellationToken) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
            foreach (var ip in addresses)
            {
                if (IsBlockedIp(ip))
                {
                    throw new HttpRequestException($"Blocked SSRF target IP: {ip}");
                }
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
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
```

## 3. Blocked IP Ranges (`IsBlockedIp`)

Reject any IPv4 or IPv6 (including IPv4-mapped IPv6 `ip.MapToIPv4()`) matching:
- Loopback: `127.0.0.0/8`, `::1`
- Unspecified: `0.0.0.0/8`, `::`
- RFC1918 Private: `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`
- Link-Local / Cloud Metadata: `169.254.0.0/16` (includes `169.254.169.254`), `fe80::/10`
- Unique Local IPv6: `fc00::/7`
- Multicast: `224.0.0.0/4`, `ff00::/8`
- Carrier-Grade NAT: `100.64.0.0/10`

## 4. Resilience & Timeouts

- Set `AllowAutoRedirect = false` so 30x redirects cannot pivot to `http://169.254.169.254/`.
- Wrap with `Microsoft.Extensions.Http.Resilience` standard timeouts and circuit breakers.
