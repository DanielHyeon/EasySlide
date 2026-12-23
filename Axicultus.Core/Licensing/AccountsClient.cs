using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Licensing;

public enum AccountsOutcome
{
    Success,
    /// <summary>The server said no, with one of its error codes.</summary>
    Refused,
    /// <summary>No usable answer: the network, the time limit, or a body that is not the service's JSON.</summary>
    NoAnswer,
}

/// <param name="ErrorCode">The server's code of a refusal (for example subscription_ended), else null.</param>
/// <param name="Status">The HTTP status, 0 when no response came.</param>
public sealed record AccountsResult<T>(AccountsOutcome Outcome, T? Value, string? ErrorCode, int Status)
    where T : class
{
    [MemberNotNullWhen(true, nameof(Value))]
    public bool Ok => Outcome == AccountsOutcome.Success && Value is not null;

    // The value can hold a token.
    public override string ToString() => $"{Outcome} {Status} {ErrorCode}";
}

/// <param name="ExpiresAt">The end of the session; null when the text was not a time.</param>
public sealed record SignedIn(
    string Token,
    string HardwareSalt,
    DateTimeOffset? ExpiresAt,
    string? MemberId,
    string? ChurchId,
    string? Role)
{
    public override string ToString() => nameof(SignedIn);
}

/// <summary>ServerTime and ExpiresAt are copies outside the signature: trust only the times inside the licence.</summary>
public sealed record DeviceRegistered(string DeviceId, string DeviceToken, string Licence, long ServerTime, long ExpiresAt)
{
    public override string ToString() => nameof(DeviceRegistered);
}

/// <summary>ServerTime and ExpiresAt are copies outside the signature: trust only the times inside the licence.</summary>
public sealed record LicenceRenewed(string Licence, long ServerTime, long ExpiresAt);

/// <summary>
/// The three calls a PC makes to the accounts service. Every outcome is a value: no exception leaves this class,
/// and it keeps and logs nothing (no password, no token). The password and the tokens travel in the request, so
/// nothing is sent to an address that is not https, except to this PC itself (the tests). The caller owns the
/// HttpClient and must make it with AllowAutoRedirect = false: a 307 or 308 answer would send the request, the
/// password included, on to the address it names.
/// </summary>
public sealed class AccountsClient
{
    // The service's answers are a few hundred bytes; this only stops another program on that address filling memory.
    private const int LargestAnswer = 64 * 1024;

    private static readonly JsonSerializerOptions AnswerRules = new() { RespectNullableAnnotations = true };

    private readonly HttpClient _http;
    private readonly Uri _server;
    private readonly bool _mayBeSentTo;

    public AccountsClient(HttpClient http, Uri server)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(server);
        _http = http;
        // Up to the path only: a query or a fragment would take the place of the last part of the path. Without
        // the last slash a relative address would replace that part too.
        string start = server.GetLeftPart(UriPartial.Path);
        _server = new Uri(start.EndsWith('/') ? start : start + "/");
        _mayBeSentTo = server.Scheme == Uri.UriSchemeHttps || server.IsLoopback;
    }

    /// <summary>POST /v1/sessions. The salt of the answer is needed for the hardware hashes.</summary>
    public async Task<AccountsResult<SignedIn>> SignInAsync(string email, string password, TimeSpan limit,
        CancellationToken cancellation = default)
    {
        var body = new JsonObject { ["email"] = email, ["password"] = password };
        var (answer, code, status) = await Post<SignInAnswer>("v1/sessions", null, body, limit, cancellation)
            .ConfigureAwait(false);
        if (answer is null) return Failed<SignedIn>(code, status);
        if (answer.Token.Length == 0 || answer.HardwareSalt.Length == 0) return Failed<SignedIn>(null, status);
        // Text here (RFC 3339), while the device answers give their times as numbers.
        DateTimeOffset? expires = DateTimeOffset.TryParse(answer.ExpiresAt, CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;
        return new(AccountsOutcome.Success,
            new SignedIn(answer.Token, answer.HardwareSalt, expires, answer.MemberId, answer.ChurchId, answer.Role),
            null, status);
    }

    /// <summary>POST /v1/devices with the session token of a member. A PC that is known keeps its place and gets a new token.</summary>
    public async Task<AccountsResult<DeviceRegistered>> RegisterAsync(string sessionToken, string name,
        IReadOnlyList<string> hardware, TimeSpan limit, CancellationToken cancellation = default)
    {
        var body = new JsonObject { ["name"] = name, ["hardware"] = Texts(hardware) };
        var (answer, code, status) = await Post<RegisterAnswer>("v1/devices", sessionToken, body, limit, cancellation)
            .ConfigureAwait(false);
        if (answer is null) return Failed<DeviceRegistered>(code, status);
        if (answer.DeviceId.Length == 0 || answer.DeviceToken.Length == 0 || answer.Licence.Length == 0)
            return Failed<DeviceRegistered>(null, status);
        return new(AccountsOutcome.Success,
            new DeviceRegistered(answer.DeviceId, answer.DeviceToken, answer.Licence, answer.ServerTime, answer.ExpiresAt),
            null, status);
    }

    /// <summary>POST /v1/devices/{id}/licence with the device token. No member is needed.</summary>
    public async Task<AccountsResult<LicenceRenewed>> RenewAsync(string deviceId, string deviceToken,
        IReadOnlyList<string> hardware, TimeSpan limit, CancellationToken cancellation = default)
    {
        // The service's ids are UUIDs. Any other text is not sent: "." and ".." would change the address, and the
        // id comes from a plain file.
        if (!Guid.TryParse(deviceId, out Guid id)) return Failed<LicenceRenewed>(null, 0);
        var body = new JsonObject { ["hardware"] = Texts(hardware) };
        string path = "v1/devices/" + id.ToString("D") + "/licence";
        var (answer, code, status) = await Post<RenewAnswer>(path, deviceToken, body, limit, cancellation)
            .ConfigureAwait(false);
        if (answer is null) return Failed<LicenceRenewed>(code, status);
        if (answer.Licence.Length == 0) return Failed<LicenceRenewed>(null, status);
        return new(AccountsOutcome.Success, new LicenceRenewed(answer.Licence, answer.ServerTime, answer.ExpiresAt),
            null, status);
    }

    private static AccountsResult<T> Failed<T>(string? code, int status) where T : class =>
        new(code is null ? AccountsOutcome.NoAnswer : AccountsOutcome.Refused, null, code, status);

    private static JsonArray Texts(IReadOnlyList<string>? values)
    {
        var array = new JsonArray();
        foreach (string value in values ?? []) array.Add(value);
        return array;
    }

    /// <summary>One request under one time limit, the reading of the body included. Answer, or code, or neither.</summary>
    private async Task<(T? Answer, string? ErrorCode, int Status)> Post<T>(string path, string? bearer, JsonObject body,
        TimeSpan limit, CancellationToken cancellation) where T : class
    {
        int status = 0;
        if (!_mayBeSentTo) return (null, null, status);
        try
        {
            using var timed = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timed.CancelAfter(limit);
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_server, path));
            request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timed.Token).ConfigureAwait(false);
            status = (int)response.StatusCode;
            byte[]? bytes = await ReadLimited(response.Content, timed.Token).ConfigureAwait(false);
            if (bytes is null) return (null, null, status);
            if (response.IsSuccessStatusCode)
                return (JsonSerializer.Deserialize<T>(bytes, AnswerRules), null, status);
            string? code = JsonSerializer.Deserialize<ErrorAnswer>(bytes, AnswerRules)?.Error;
            return (null, IsCode(code) ? code : null, status);
        }
        // Every failure is "no answer" for the caller: the network, the time limit, a body that is no JSON, a token
        // that cannot be a header, or what a handler of the caller's HttpClient throws. None may leave this class.
        catch (Exception)
        {
            return (null, null, status);
        }
    }

    private static async Task<byte[]?> ReadLimited(HttpContent content, CancellationToken cancellation)
    {
        using var stream = await content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        using var kept = new MemoryStream();
        byte[] buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
        {
            if (kept.Length + read > LargestAnswer) return null;
            kept.Write(buffer, 0, read);
        }
        return kept.ToArray();
    }

    // The service's codes are lower-case words joined by '_'. Other text in "error" is another program's answer
    // (a proxy, a sign-in page of a network) and counts as no answer.
    private static bool IsCode([NotNullWhen(true)] string? text)
    {
        if (text is not { Length: > 0 and <= 64 }) return false;
        foreach (char c in text)
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')) return false;
        return true;
    }

    private sealed class SignInAnswer
    {
        [JsonPropertyName("token")] public required string Token { get; init; }
        [JsonPropertyName("hardware_salt")] public required string HardwareSalt { get; init; }
        [JsonPropertyName("expires_at")] public string? ExpiresAt { get; init; }
        [JsonPropertyName("member_id")] public string? MemberId { get; init; }
        [JsonPropertyName("church_id")] public string? ChurchId { get; init; }
        [JsonPropertyName("role")] public string? Role { get; init; }
    }

    private sealed class RegisterAnswer
    {
        [JsonPropertyName("device_id")] public required string DeviceId { get; init; }
        [JsonPropertyName("device_token")] public required string DeviceToken { get; init; }
        [JsonPropertyName("licence")] public required string Licence { get; init; }
        [JsonPropertyName("server_time")] public required long ServerTime { get; init; }
        [JsonPropertyName("expires_at")] public required long ExpiresAt { get; init; }
    }

    private sealed class RenewAnswer
    {
        [JsonPropertyName("licence")] public required string Licence { get; init; }
        [JsonPropertyName("server_time")] public required long ServerTime { get; init; }
        [JsonPropertyName("expires_at")] public required long ExpiresAt { get; init; }
    }

    private sealed class ErrorAnswer
    {
        [JsonPropertyName("error")] public required string Error { get; init; }
    }
}
