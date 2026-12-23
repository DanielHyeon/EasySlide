using System;
using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Licensing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>A loopback stand-in for the accounts service: it keeps what it was sent and answers what a test says.</summary>
internal sealed class StandInServer : IAsyncDisposable
{
    public sealed record Seen(string Method, string Path, string? Authorization, string? ContentType, string Body);

    /// <param name="Hang">Gives no answer until the caller gives up.</param>
    /// <param name="HangAfterHead">Sends the status and the headers, then no body until the caller gives up.</param>
    public readonly record struct Reply(int Status, string Body, bool Hang = false, bool HangAfterHead = false);

    private readonly WebApplication _app;

    private StandInServer(WebApplication app) => _app = app;

    public ConcurrentQueue<Seen> Requests { get; } = new();

    public Func<Seen, Reply> Answer { get; set; } = _ => new Reply(500, """{"error":"internal"}""");

    public Uri Address { get; private set; } = null!;

    public static async Task<StandInServer> StartAsync(Func<Seen, Reply>? answer = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0));
        var server = new StandInServer(builder.Build());
        if (answer is not null) server.Answer = answer;
        server._app.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
            string authorization = context.Request.Headers.Authorization.ToString();
            var seen = new Seen(context.Request.Method, context.Request.Path.Value ?? "",
                authorization.Length > 0 ? authorization : null, context.Request.ContentType,
                await reader.ReadToEndAsync());
            server.Requests.Enqueue(seen);
            var reply = server.Answer(seen);
            if (reply.Hang) await Task.Delay(Timeout.Infinite, context.RequestAborted);
            context.Response.StatusCode = reply.Status;
            context.Response.ContentType = "application/json";
            if (reply.HangAfterHead)
            {
                // No length is named, so the caller has a response and waits for the first piece of its body.
                await context.Response.StartAsync();
                await context.Response.Body.FlushAsync();
                await Task.Delay(Timeout.Infinite, context.RequestAborted);
            }
            await context.Response.WriteAsync(reply.Body);
        });
        await server._app.StartAsync();
        server.Address = new Uri(server._app.Urls.Single());
        return server;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    /// <summary>An address on this PC where nothing listens.</summary>
    public static Uri ClosedAddress()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return new Uri($"http://127.0.0.1:{port}/");
    }
}

/// <summary>Licences signed in the tests with the fixed keys of the licence crate's tests (32 bytes of one value).</summary>
internal static class TestLicences
{
    public const string KeyId = "test-1";

    /// <summary>The public key of the private key "32 bytes of value 7" (docs/accounts-api.md of the service).</summary>
    public const string PublicKey = "BB4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlupGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKM";

    /// <summary>The public key of "32 bytes of value 8".</summary>
    public const string OtherPublicKey = "BDrasV1mJWvxXNcWA1s_BBRE5RL-0d1k1Lp1WX0g42bxVG0skKg-uroBWVCZ5fP_u9M4THSU3mdZ_dXmXvrpzGc";

    public const string Church = "0196f1c8-0000-7000-8000-000000000001";
    public const string Device = "0196f1c8-0000-7000-8000-000000000002";

    public static readonly IReadOnlyDictionary<string, string> Keys =
        new Dictionary<string, string> { [KeyId] = PublicKey };

    public static string Payload(IEnumerable<string> hardware, long issuedAt, long expiresAt, string device = Device,
        string keyId = KeyId, string plan = "standard", int version = 1) =>
        $$"""{"v":{{version}},"kid":"{{keyId}}","church":"{{Church}}","device":"{{device}}","hardware":[{{string.Join(",", hardware.Select(hash => $"\"{hash}\""))}}],"plan":"{{plan}}","issued_at":{{issuedAt}},"expires_at":{{expiresAt}}}""";

    /// <summary>Signs as the server does: ECDSA P-256 over the payload bytes, 64 bytes r||s, both parts base64url.</summary>
    public static string Sign(string payload, byte keyValue = 7)
    {
        byte[] point = Base64Url.DecodeFromChars(keyValue == 7 ? PublicKey : OtherPublicKey);
        using var key = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = Enumerable.Repeat(keyValue, 32).ToArray(),
            Q = new ECPoint { X = point[1..33], Y = point[33..65] },
        });
        byte[] bytes = Encoding.UTF8.GetBytes(payload);
        byte[] signature = key.SignData(bytes, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return Base64Url.EncodeToString(bytes) + "." + Base64Url.EncodeToString(signature);
    }
}

/// <summary>A folder under the temp path that is gone after the test.</summary>
internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("axicultus-licence-test-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
    }
}

/// <summary>SMBIOS tables built by hand, in the form GetSystemFirmwareTable('RSMB') gives them.</summary>
internal static class Smbios
{
    /// <summary>A structure: type, length, handle, the formatted area after those four bytes, then the string set.</summary>
    public static byte[] Structure(byte type, byte[] afterHeader, params string[] strings)
    {
        var bytes = new List<byte> { type, (byte)(4 + afterHeader.Length), 0x00, type };
        bytes.AddRange(afterHeader);
        foreach (string text in strings)
        {
            bytes.AddRange(Encoding.Latin1.GetBytes(text));
            bytes.Add(0);
        }
        bytes.Add(0);
        if (strings.Length == 0) bytes.Add(0);
        return bytes.ToArray();
    }

    /// <summary>Type 0 (BIOS), 0x18 bytes, three strings.</summary>
    public static byte[] Bios() =>
        Structure(0, [1, 2, 0x00, 0xF0, 3, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 17, 0xFF, 0xFF], "Vendor", "1.0", "01/01/2025");

    /// <summary>Type 1 (system), 0x1B bytes: the UUID is at offset 8.</summary>
    public static byte[] SystemOf(byte[] uuid, string serial = "System Serial Number")
    {
        byte[] area = new byte[0x1B - 4];
        (area[0], area[1], area[2], area[3]) = (1, 2, 3, 4);
        uuid.CopyTo(area, 4);
        (area[0x18 - 4], area[0x19 - 4], area[0x1A - 4]) = (6, 5, 6);
        return Structure(1, area, "Maker", "System Product Name", "System Version", serial, "SKU", "Family");
    }

    /// <summary>Type 2 (mainboard), 0x0F bytes: the serial is string 4, named at offset 7.</summary>
    public static byte[] BoardOf(string serial) =>
        Structure(2, [1, 2, 3, 4, 5, 0x09, 6, 0x03, 0x00, 0x0A, 0x00], "Maker", "Board", "Rev 1", serial,
            "Default string", "Default string");

    public static byte[] End() => Structure(127, []);

    /// <summary>The 8-byte header (calling method, version 3.2, DMI revision, length) and the structures.</summary>
    public static byte[] Table(params byte[][] structures)
    {
        byte[] body = structures.SelectMany(structure => structure).ToArray();
        return [0, 3, 2, 0, .. BitConverter.GetBytes((uint)body.Length), .. body];
    }
}
