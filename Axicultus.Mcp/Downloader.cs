using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Axicultus.Mcp;

/// <summary>Which addresses download_fetch may connect to: public unicast internet addresses only, so the server cannot
/// be used to reach this PC or the church's network (a router page, a printer, a cloud metadata address).</summary>
public static class AddressRule
{
    private static readonly byte[] Nat64 = [0, 0x64, 0xff, 0x9b, 0, 0, 0, 0, 0, 0, 0, 0];
    private static readonly byte[] LocalNat64 = [0, 0x64, 0xff, 0x9b, 0, 1];
    private static readonly byte[] Teredo = [0x20, 0x01, 0, 0];

    public static bool Allowed(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            address.TryWriteBytes(b, out _);
            return !(b[0] is 0 or 10 or 127 or >= 224                // "this network", private, loopback, multicast and reserved
                     || (b[0] == 100 && (b[1] & 0xC0) == 64)          // 100.64/10, carrier-grade NAT
                     || (b[0] == 169 && b[1] == 254)                  // link-local, cloud metadata
                     || (b[0] == 172 && (b[1] & 0xF0) == 16)          // 172.16/12
                     || (b[0] == 192 && b[1] == 168)                  // 192.168/16
                     || (b[0] == 192 && b[1] == 0 && b[2] == 0)       // 192.0.0/24, protocol assignments
                     || (b[0] == 198 && (b[1] & 0xFE) == 18));        // 198.18/15, benchmarking
        }
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return false;
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal || address.IsIPv6Multicast)
            return false;
        Span<byte> v6 = stackalloc byte[16];
        address.TryWriteBytes(v6, out _);
        if (v6[..12].IndexOfAnyExcept((byte)0) < 0) return false; // ::, and ::a.b.c.d (IPv4-compatible, deprecated)
        if (v6[..12].SequenceEqual(Nat64)) return Allowed(new IPAddress(v6[12..])); // 64:ff9b::/96 carries an IPv4 address
        if (v6[..6].SequenceEqual(LocalNat64)) return false; // 64:ff9b:1::/48, a NAT64 of the local network's own choosing
        if (v6[0] == 0x20 && v6[1] == 0x02) return false;     // 2002::/16, 6to4: reaches an IPv4 address through a relay
        if (v6[..4].SequenceEqual(Teredo)) return false;      // 2001::/32, Teredo: a tunnel to an IPv4 host
        return true;
    }
}

/// <summary>A download refused for a reason of the server's own wording (never the remote server's text).</summary>
public sealed class DownloadRefusedException(string reason) : Exception(reason);

public sealed record Fetched(Uri FinalUrl, int Redirects, long Size, string Sha256);

/// <summary>
/// One file over http or https into a file the server names. Redirects are followed here, one hop at a time, each hop
/// checked (scheme, no credentials, no https to http). Every connection goes through <see cref="ConnectAsync"/>, which
/// resolves the host once, refuses it when any of its addresses is not <see cref="Allowed"/>, and connects to exactly
/// those addresses. No proxy, cookies or credentials are used. The size is counted while the body comes, whatever
/// Content-Length says; a total time and a time without progress stop it.
/// </summary>
public sealed class Downloader
{
    public const long MaxBytes = 50L * 1024 * 1024;
    public const int MaxRedirects = 5;

    /// <summary>The address rule; tests add this PC for their local server.</summary>
    public Func<IPAddress, bool> Allowed { get; init; } = AddressRule.Allowed;
    public TimeSpan TotalLimit { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan IdleLimit { get; init; } = TimeSpan.FromSeconds(30);

    public const string Unreachable = "The address leads to this PC or the local network (loopback, private, link-local or similar); only public internet addresses are fetched.";

    /// <summary>Why the server does not go from <paramref name="from"/> (null for the first address) to <paramref name="to"/>, or null.</summary>
    public static string? HopProblem(Uri? from, Uri to)
    {
        if (!to.IsAbsoluteUri || (to.Scheme != Uri.UriSchemeHttp && to.Scheme != Uri.UriSchemeHttps) || to.Host.Length == 0)
            return from is null ? "Only http and https web addresses are fetched." : "The address redirected to something other than an http and https web address.";
        if (to.UserInfo.Length > 0) return "The address has a user name or password in it; the server never sends one.";
        if (from?.Scheme == Uri.UriSchemeHttps && to.Scheme == Uri.UriSchemeHttp) return "The address redirected from https to plain http; that is refused.";
        return null;
    }

    /// <summary>Fetches <paramref name="start"/> into <paramref name="destination"/> (created new). On any refusal the
    /// caller deletes what was written.</summary>
    public async Task<Fetched> FetchAsync(Uri start, string destination, CancellationToken token)
    {
        if (HopProblem(null, start) is { } bad) throw new DownloadRefusedException(bad);
        using var total = CancellationTokenSource.CreateLinkedTokenSource(token);
        total.CancelAfter(TotalLimit);
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(total.Token);
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false, Credentials = null, PreAuthenticate = false,
            AutomaticDecompression = DecompressionMethods.None, ConnectTimeout = IdleLimit, ConnectCallback = ConnectAsync
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        var url = start;
        try
        {
            for (int hop = 0; ; hop++)
            {
                idle.CancelAfter(IdleLimit);
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd("Axicultus.Mcp/1.0");
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, idle.Token).ConfigureAwait(false);
                int status = (int)response.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    if (hop == MaxRedirects) throw new DownloadRefusedException($"The address redirected more than {MaxRedirects} times.");
                    if (response.Headers.Location is not { } location) throw new DownloadRefusedException("The server answered with a redirect without a target.");
                    var next = location.IsAbsoluteUri ? location : new Uri(url, location);
                    if (HopProblem(url, next) is { } problem) throw new DownloadRefusedException(problem);
                    url = next;
                    continue;
                }
                if (status is < 200 or > 299) throw new DownloadRefusedException($"The server answered with HTTP status {status}, not with a file.");
                if (response.Content.Headers.ContentLength > MaxBytes) throw TooLarge();

                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long size = 0;
                await using (var body = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false))
                await using (var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[81920];
                    while (true)
                    {
                        idle.CancelAfter(IdleLimit);
                        int read = await body.ReadAsync(buffer, idle.Token).ConfigureAwait(false);
                        if (read == 0) break;
                        if ((size += read) > MaxBytes) throw TooLarge();
                        hash.AppendData(buffer, 0, read);
                        await file.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None).ConfigureAwait(false);
                    }
                }
                return new(url, hop, size, Convert.ToHexString(hash.GetHashAndReset()));
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new DownloadRefusedException(total.IsCancellationRequested
                ? $"The download took longer than {TotalLimit.TotalMinutes:0.#} minutes."
                : $"The server sent nothing for {IdleLimit.TotalSeconds:0} seconds.");
        }
        catch (HttpRequestException ex)
        {
            for (Exception? inner = ex; inner is not null; inner = inner.InnerException)
                if (inner is DownloadRefusedException refused) throw refused;
            throw new DownloadRefusedException($"The server could not be reached or broke off ({ex.HttpRequestError}).");
        }
        catch (HttpIOException ex) { throw new DownloadRefusedException($"The server broke off the download ({ex.HttpRequestError})."); }

        static DownloadRefusedException TooLarge() => new($"The file is larger than {MaxBytes / (1024 * 1024)} MB.");
    }

    // The host is resolved once here and the socket connects to exactly the addresses that were checked.
    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        string host = context.DnsEndPoint.Host;
        IPAddress[] addresses = IPAddress.TryParse(host.Trim('[', ']'), out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
        if (addresses.Length == 0) throw new DownloadRefusedException("The host name has no address.");
        if (addresses.Any(a => !Allowed(a))) throw new DownloadRefusedException(Unreachable);
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, token).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
