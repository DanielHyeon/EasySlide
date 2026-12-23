using System;
using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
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
    public readonly record struct Reply(int Status, string Body, bool Hang = false, bool HangAfterHead = false,
        string? Location = null);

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
            if (reply.Location is not null) context.Response.Headers.Location = reply.Location;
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

    public void RenewalGives(string licence) => Answer = _ => new Reply(200,
        $$"""{"licence":"{{licence}}","server_time":1,"expires_at":2}""");

    public void Refuses(int status, string code) =>
        Answer = _ => new Reply(status, $$"""{"error":"{{code}}"}""");

    /// <summary>The service's two calls of a registration: the licence holds the hashes that were sent.</summary>
    public void Registers(long serverTime, Func<IReadOnlyList<string>, string>? licence = null,
        string deviceToken = "device-token-new") => Answer = seen =>
    {
        if (seen.Path == "/v1/sessions")
            return new(200, $$"""{"token":"{{TestPc.SessionToken}}","expires_at":"2027-02-14T08:00:00.000000Z","member_id":"m","church_id":"{{TestLicences.Church}}","role":"broadcast","hardware_salt":"{{TestPc.Salt}}"}""");
        if (seen.Path != "/v1/devices") return new(404, """{"error":"not_found"}""");
        var sent = JsonNode.Parse(seen.Body)!["hardware"]!.AsArray().Select(hash => (string)hash!).ToList();
        string signed = licence?.Invoke(sent) ?? TestPc.LicenceOf(serverTime, serverTime + 21 * TestPc.Day, sent);
        return new(201, $$"""{"device_id":"{{TestLicences.Device}}","device_token":"{{deviceToken}}","licence":"{{signed}}","server_time":{{serverTime}},"expires_at":{{serverTime + 21 * TestPc.Day}}}""");
    };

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

/// <summary>A made-up PC and its licences, for the tests of the check and of the session.</summary>
internal static class TestPc
{
    public const long Day = 86_400;
    public const long Issued = 1_800_000_000;
    public const long Expires = Issued + 21 * Day;
    public const string Salt = "salt-of-the-church-for-tests";
    public const string DeviceToken = "device-token-1";
    public const string SessionToken = "session-token-1";
    public const string Password = "a long password of a member";

    public const string RawSerial = "zk-48217-b06";
    public const string RawDisk = "s6abc123def4567";
    public const string RawGuid = "6f9619ff-8b86-d011-b42d-00c04fc964ff";
    public const string RawUuidHex = "00112233445566778899AABBCCDDEEFF";

    public static HardwareReads Reads(string? disk = RawDisk, string? guid = RawGuid, string serial = RawSerial) => new()
    {
        SmbiosTable = Smbios.Table(Smbios.Bios(), Smbios.SystemOf(Convert.FromHexString(RawUuidHex)),
            Smbios.BoardOf(serial), Smbios.End()),
        DiskSerial = disk,
        MachineGuid = guid,
        OnboardNetworkAddresses = [[0x00, 0x11, 0x22, 0x33, 0x44, 0x55]],
    };

    public static IReadOnlyList<string> HashesOf(HardwareReads reads) => HardwareIdentity.From(reads, Salt).Hashes;

    public static readonly IReadOnlyList<string> ThisPc = HashesOf(Reads());

    public static readonly IReadOnlyList<string> AnotherPc =
        HashesOf(Reads("another-disk-777", "11111111-2222-3333-4444-555555555555", "another-board-9"));

    public static string LicenceOf(long issued, long expires, IEnumerable<string>? hardware = null,
        string device = TestLicences.Device, byte keyValue = 7, string keyId = TestLicences.KeyId,
        string plan = "standard", int version = 1) =>
        TestLicences.Sign(TestLicences.Payload(hardware ?? ThisPc, issued, expires, device, keyId, plan, version), keyValue);
}

/// <summary>A clock, a count of seconds and a timer that move only when a test says so.</summary>
internal sealed class ManualTime : TimeProvider
{
    /// <summary>The PC clock, in Unix seconds.</summary>
    public long Clock { get; set; } = TestPc.Issued;

    /// <summary>The count that only rises.</summary>
    public long Seconds { get; set; }

    /// <summary>The count cannot be asked.</summary>
    public bool Broken { get; set; }

    public List<ManualTimer> Timers { get; } = [];

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(Clock);

    public override long GetTimestamp() => Broken ? throw new InvalidOperationException("no count") : Seconds;

    public override long TimestampFrequency => 1;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(() => callback(state), dueTime, period);
        Timers.Add(timer);
        return timer;
    }

    internal sealed class ManualTimer(Action tick, TimeSpan dueTime, TimeSpan period) : ITimer
    {
        public TimeSpan DueTime => dueTime;
        public TimeSpan Period => period;
        public bool Disposed { get; private set; }
        public void Fire() => tick();
        public bool Change(TimeSpan due, TimeSpan every) => throw new NotSupportedException();
        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Another program that is inside the lock of a state folder until this is disposed.</summary>
internal sealed class LockHolder : IDisposable
{
    private readonly ManualResetEventSlim _leave = new();
    private readonly Thread _thread;

    /// <param name="beforeLeaving">Done by the other program before it lets go.</param>
    /// <param name="abandon">It ends without letting go.</param>
    public LockHolder(string folder, Action? beforeLeaving = null, bool abandon = false)
    {
        using var inside = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            var mutex = new Mutex(false, LicenceStore.LockName(folder));
            mutex.WaitOne();
            inside.Set();
            if (abandon) return;
            _leave.Wait();
            beforeLeaving?.Invoke();
            mutex.ReleaseMutex();
            mutex.Dispose();
        });
        _thread.Start();
        inside.Wait();
        if (abandon) _thread.Join();
    }

    public void Leave() => _leave.Set();

    public void Dispose()
    {
        Leave();
        _thread.Join();
    }
}

/// <summary>The source files, for the rules that only the source can show.</summary>
internal static class TestSource
{
    public static string File(params string[] path)
    {
        string? root = AppContext.BaseDirectory;
        while (root is not null && !System.IO.File.Exists(Path.Combine(root, "Axicultus.sln"))) root = Path.GetDirectoryName(root);
        return Path.Combine([root!, .. path]);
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
