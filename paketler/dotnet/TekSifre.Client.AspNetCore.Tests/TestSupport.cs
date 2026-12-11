using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace TekSifre.Client.AspNetCore.Tests;

public sealed class FakeTime : TimeProvider
{
    private DateTimeOffset _now;

    public FakeTime(DateTimeOffset now) => _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Sahte TekSifre: imza anahtarı, keşif belgesi ve logout_token üretimi.</summary>
public sealed class FakeIdp : IDisposable
{
    public const string Issuer = "http://localhost:5999";
    public const string ClientId = "test-uygulama";

    private readonly RSA _rsa = RSA.Create(2048);

    public FakeIdp()
    {
        Configuration = new OpenIdConnectConfiguration
        {
            Issuer = Issuer,
            AuthorizationEndpoint = Issuer + "/connect/authorize",
            TokenEndpoint = Issuer + "/connect/token",
            EndSessionEndpoint = Issuer + "/connect/endsession",
        };
        Configuration.SigningKeys.Add(new RsaSecurityKey(_rsa.ExportParameters(false)) { KeyId = "anahtar-1" });
    }

    public OpenIdConnectConfiguration Configuration { get; }

    public void Dispose() => _rsa.Dispose();

    public Dictionary<string, object?> LogoutClaims(DateTimeOffset now, string? sid = "oturum-1", string? sub = "kullanici-1") => new()
    {
        ["iss"] = Issuer,
        ["aud"] = ClientId,
        ["iat"] = now.ToUnixTimeSeconds(),
        ["exp"] = now.ToUnixTimeSeconds() + 120,
        ["jti"] = Guid.NewGuid().ToString("N"),
        ["sub"] = sub,
        ["sid"] = sid,
        ["events"] = new Dictionary<string, object> { [LogoutTokenValidator.BackChannelLogoutEvent] = new Dictionary<string, object>() },
    };

    public Dictionary<string, object?> RoleQueryClaims(DateTimeOffset now, string? sub = "kullanici-1") => new()
    {
        ["iss"] = Issuer,
        ["aud"] = RoleQueryTokenValidator.AudiencePrefix + ClientId,
        ["iat"] = now.ToUnixTimeSeconds(),
        ["exp"] = now.ToUnixTimeSeconds() + 60,
        ["jti"] = Guid.NewGuid().ToString("N"),
        ["sub"] = sub,
    };

    public string Sign(Dictionary<string, object?> claims, string typ = "logout+jwt", RSA? key = null)
    {
        var header = new Dictionary<string, object> { ["alg"] = "RS256", ["kid"] = "anahtar-1", ["typ"] = typ };
        var payload = claims.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => c.Value!);
        var input = WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(header)) + "." + WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signature = (key ?? _rsa).SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return input + "." + WebEncoders.Base64UrlEncode(signature);
    }
}
