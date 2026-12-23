using System;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axicultus.Licensing;

/// <summary>
/// What a licence of the accounts service says. The times are the server's, in Unix seconds (UTC).
/// <see cref="Hardware"/> holds the hashes the PC was registered with, not the ones it has today:
/// compare them with <see cref="SameMachine"/>.
/// </summary>
public sealed record Licence(
    uint Version,
    string KeyId,
    string Church,
    string Device,
    IReadOnlyList<string> Hardware,
    string Plan,
    long IssuedAt,
    long ExpiresAt);

public enum LicenceTokenError
{
    None,
    /// <summary>Not the token form: no dot, not base64url, a signature that is not 64 bytes, a payload that does not fit.</summary>
    Form,
    /// <summary>No key that was given made this signature (an unknown key id is this too).</summary>
    Signature,
    /// <summary>A good signature on a format this program does not know.</summary>
    Version,
    /// <summary>The public key text is not a P-256 point.</summary>
    Key,
}

public sealed record LicenceTokenResult(Licence? Licence, LicenceTokenError Error, uint UnknownVersion = 0)
{
    [MemberNotNullWhen(true, nameof(Licence))]
    public bool Ok => Licence is not null;
}

/// <summary>
/// Reads the licence text of the accounts service: base64url(payload JSON) "." base64url(signature), no padding.
/// The signature is ECDSA P-256 over SHA-256 of the payload bytes as received, 64 bytes r||s. No exception leaves
/// this class.
/// </summary>
public static class LicenceToken
{
    public const uint FormatVersion = 1;

    private static readonly JsonSerializerOptions PayloadRules = new()
    {
        // As the server reads it: null is no text, and a field written twice is an error.
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        // The server reads past an unknown field however deep it is nested; the default of 64 would refuse a
        // licence of a later server that the server itself accepts.
        MaxDepth = 1024,
    };

    /// <summary>Verifies with one public key (base64url of the 65 bytes 0x04||X||Y). The key id is not compared.</summary>
    public static LicenceTokenResult Verify(string? token, string? publicKey)
    {
        if (!TryParts(token, out var payload, out var signature)) return Failed(LicenceTokenError.Form);
        using var key = ImportKey(publicKey);
        if (key is null) return Failed(LicenceTokenError.Key);
        return Signed(key, payload, signature) ? Read(payload) : Failed(LicenceTokenError.Signature);
    }

    /// <summary>
    /// Verifies with the keys a program holds, by key id. The key id is inside the payload, which is not read before
    /// a signature is good: each key is tried, and the licence counts only when it names the key that signed it.
    /// </summary>
    public static LicenceTokenResult Verify(string? token, IReadOnlyDictionary<string, string>? publicKeys)
    {
        if (!TryParts(token, out var payload, out var signature)) return Failed(LicenceTokenError.Form);
        var failure = LicenceTokenError.Signature;
        int unusable = 0;
        foreach (var (keyId, text) in publicKeys ?? new Dictionary<string, string>())
        {
            using var key = ImportKey(text);
            if (key is null) { unusable++; continue; }
            if (!Signed(key, payload, signature)) continue;
            var read = Read(payload);
            if (!read.Ok) return read;
            if (read.Licence.KeyId == keyId) return read;
        }
        if (publicKeys is { Count: > 0 } && unusable == publicKeys.Count) failure = LicenceTokenError.Key;
        return Failed(failure);
    }

    private static LicenceTokenResult Failed(LicenceTokenError error) => new(null, error);

    private static bool TryParts(string? token, out byte[] payload, out byte[] signature)
    {
        payload = signature = [];
        if (token is null) return false;
        int dot = token.IndexOf('.');
        if (dot < 0) return false;
        if (Decode(token.AsSpan(0, dot)) is not { } first || Decode(token.AsSpan(dot + 1)) is not { Length: 64 } second)
            return false;
        (payload, signature) = (first, second);
        return true;
    }

    private static byte[]? Decode(ReadOnlySpan<char> part)
    {
        try
        {
            byte[] bytes = Base64Url.DecodeFromChars(part);
            // .NET also takes '=' padding, white space and loose last bits. The server's decoder takes none of them,
            // so only the text that these bytes are written as is accepted.
            return part.SequenceEqual(Base64Url.EncodeToString(bytes)) ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static ECDsa? ImportKey(string? text)
    {
        try
        {
            // The server trims the key text and then decodes it as strictly as a token part.
            if (Decode(text?.Trim()) is not { Length: 65 } point || point[0] != 4) return null;
            return ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = point[1..33], Y = point[33..65] },
            });
        }
        // Which exception a bad point gives depends on the platform's library (measured on Windows:
        // PlatformNotSupportedException, not CryptographicException), and none may leave this class.
        catch (Exception)
        {
            return null;
        }
    }

    private static bool Signed(ECDsa key, byte[] payload, byte[] signature)
    {
        try
        {
            // No low-s rule: the server's signatures are often high-s, and both forms are the same licence.
            return key.VerifyData(payload, signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // Called only after the signature is good: these are the bytes the server signed, read as they are.
    private static LicenceTokenResult Read(byte[] payload)
    {
        Payload? read;
        try
        {
            read = JsonSerializer.Deserialize<Payload>(payload, PayloadRules);
        }
        catch (JsonException)
        {
            return Failed(LicenceTokenError.Form);
        }
        if (read is null || Array.IndexOf<string?>(read.Hardware, null) >= 0) return Failed(LicenceTokenError.Form);
        if (read.V != FormatVersion) return new(null, LicenceTokenError.Version, read.V);
        return new(new Licence(read.V, read.Kid, read.Church, read.Device, read.Hardware, read.Plan, read.IssuedAt,
            read.ExpiresAt), LicenceTokenError.None);
    }

    private sealed class Payload
    {
        [JsonPropertyName("v")] public required uint V { get; init; }
        [JsonPropertyName("kid")] public required string Kid { get; init; }
        [JsonPropertyName("church")] public required string Church { get; init; }
        [JsonPropertyName("device")] public required string Device { get; init; }
        [JsonPropertyName("hardware")] public required string[] Hardware { get; init; }
        [JsonPropertyName("plan")] public required string Plan { get; init; }
        [JsonPropertyName("issued_at")] public required long IssuedAt { get; init; }
        [JsonPropertyName("expires_at")] public required long ExpiresAt { get; init; }
    }
}
