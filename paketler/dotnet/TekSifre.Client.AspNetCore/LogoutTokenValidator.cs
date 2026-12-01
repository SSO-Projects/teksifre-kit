using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace TekSifre.Client.AspNetCore;

/// <param name="Error">Geçersizse nedeni (gizli değer içermez).</param>
public sealed record LogoutTokenResult(bool IsValid, string? Subject, string? SessionId, string? TokenId, DateTimeOffset ExpiresAt, string? Error)
{
    public static LogoutTokenResult Fail(string error) => new(false, null, null, null, default, error);
}

/// <summary>
/// OpenID Connect Back-Channel Logout 1.0 §2.6: TekSifre'nin gönderdiği <c>logout_token</c> doğrulaması.
/// İmza (RS256, JWKS), <c>iss</c>, <c>aud</c>, <c>exp</c>, <c>iat</c>, <c>jti</c>, <c>events</c> üyesi,
/// <c>nonce</c> yokluğu ve <c>sid</c>/<c>sub</c> varlığı denetlenir.
/// </summary>
public sealed class LogoutTokenValidator
{
    public const string BackChannelLogoutEvent = "http://schemas.openid.net/event/backchannel-logout";

    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(2);

    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };
    private readonly Func<IConfigurationManager<OpenIdConnectConfiguration>> _configurationManager;
    private readonly string _clientId;
    private readonly TimeProvider _time;

    public LogoutTokenValidator(IOptionsMonitor<OpenIdConnectOptions> oidcOptions, IOptions<TekSifreClientOptions> options, TimeProvider time)
        : this(() => oidcOptions.Get(TekSifreDefaults.OidcScheme).ConfigurationManager!, options.Value.ClientId, time)
    {
    }

    /// <summary>Testler için: keşif belgesi doğrudan verilir.</summary>
    internal LogoutTokenValidator(Func<IConfigurationManager<OpenIdConnectConfiguration>> configurationManager, string clientId, TimeProvider time)
    {
        _configurationManager = configurationManager;
        _clientId = clientId;
        _time = time;
    }

    public async Task<LogoutTokenResult> ValidateAsync(string? logoutToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(logoutToken) || logoutToken.Length > 8192 || !_handler.CanReadToken(logoutToken))
        {
            return LogoutTokenResult.Fail("logout_token JWT biçiminde değil");
        }

        var manager = _configurationManager();
        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await manager.GetConfigurationAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException)
        {
            return LogoutTokenResult.Fail("TekSifre keşif belgesi alınamadı");
        }

        var validation = await _handler.ValidateTokenAsync(logoutToken, BuildParameters(configuration));

        // TekSifre imza anahtarını döndürmüş olabilir: JWKS bir kez yenilenip yeniden denenir.
        if (!validation.IsValid && validation.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            manager.RequestRefresh();
            try
            {
                configuration = await manager.GetConfigurationAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException)
            {
                return LogoutTokenResult.Fail("TekSifre keşif belgesi alınamadı");
            }

            validation = await _handler.ValidateTokenAsync(logoutToken, BuildParameters(configuration));
        }

        if (!validation.IsValid || validation.SecurityToken is not JsonWebToken jwt)
        {
            return LogoutTokenResult.Fail(Describe(validation.Exception));
        }

        var type = jwt.Typ;
        if (!string.IsNullOrEmpty(type)
            && !string.Equals(type, "logout+jwt", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(type, "JWT", StringComparison.OrdinalIgnoreCase))
        {
            return LogoutTokenResult.Fail("typ başlığı logout token değil");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(jwt.EncodedPayload));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            return LogoutTokenResult.Fail("gövde çözülemedi");
        }

        using (document)
        {
            var payload = document.RootElement;
            if (payload.ValueKind != JsonValueKind.Object)
            {
                return LogoutTokenResult.Fail("gövde JSON nesnesi değil");
            }

            if (!payload.TryGetProperty("iat", out var iat) || iat.ValueKind != JsonValueKind.Number || !iat.TryGetInt64(out var issuedAt))
            {
                return LogoutTokenResult.Fail("iat yok");
            }

            var now = _time.GetUtcNow();
            if (DateTimeOffset.FromUnixTimeSeconds(issuedAt) > now + ClockSkew)
            {
                return LogoutTokenResult.Fail("iat gelecekte");
            }

            if (!payload.TryGetProperty("events", out var events)
                || events.ValueKind != JsonValueKind.Object
                || !events.TryGetProperty(BackChannelLogoutEvent, out var logoutEvent)
                || logoutEvent.ValueKind != JsonValueKind.Object)
            {
                return LogoutTokenResult.Fail("events içinde backchannel-logout üyesi yok");
            }

            if (payload.TryGetProperty("nonce", out _))
            {
                return LogoutTokenResult.Fail("nonce içeren token logout token olamaz");
            }

            var sub = GetString(payload, "sub");
            var sid = GetString(payload, "sid");
            if (string.IsNullOrEmpty(sub) && string.IsNullOrEmpty(sid))
            {
                return LogoutTokenResult.Fail("sub ve sid yok");
            }

            var jti = GetString(payload, "jti");
            if (string.IsNullOrEmpty(jti))
            {
                return LogoutTokenResult.Fail("jti yok");
            }

            var expiresAt = payload.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var expSeconds)
                ? DateTimeOffset.FromUnixTimeSeconds(expSeconds)
                : now;

            return new LogoutTokenResult(true, sub, sid, jti, expiresAt, null);
        }
    }

    private TokenValidationParameters BuildParameters(OpenIdConnectConfiguration configuration) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = configuration.Issuer,
        ValidateAudience = true,
        ValidAudience = _clientId,
        ValidateIssuerSigningKey = true,
        IssuerSigningKeys = configuration.SigningKeys,
        RequireSignedTokens = true,
        ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
        RequireExpirationTime = true,
        ValidateLifetime = true,
        ClockSkew = ClockSkew,
        LifetimeValidator = (notBefore, expires, _, _) =>
        {
            var now = _time.GetUtcNow().UtcDateTime;
            return expires is not null && expires.Value + ClockSkew >= now && (notBefore is null || notBefore.Value - ClockSkew <= now);
        },
    };

    private static string? GetString(JsonElement payload, string name) =>
        payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Describe(Exception? exception) => exception switch
    {
        SecurityTokenInvalidLifetimeException or SecurityTokenExpiredException => "süresi dolmuş (exp)",
        SecurityTokenInvalidIssuerException => "iss beklenen TekSifre adresi değil",
        SecurityTokenInvalidAudienceException => "aud bu istemci değil",
        SecurityTokenSignatureKeyNotFoundException => "imza anahtarı (kid) JWKS'te yok",
        SecurityTokenInvalidSignatureException => "imza geçersiz",
        SecurityTokenInvalidAlgorithmException => "imza algoritması kabul edilmiyor",
        SecurityTokenNoExpirationException => "exp yok",
        SecurityTokenMalformedException => "token çözülemedi",
        _ => "token doğrulanamadı",
    };
}
