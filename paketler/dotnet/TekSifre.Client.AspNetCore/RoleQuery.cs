using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace TekSifre.Client.AspNetCore;

/// <summary>
/// TekSifre'nin rol sorgusu: "bu kullanıcının sizde hangi rolleri var?" TekSifre ana ekranı ("Uygulamalarım") bu yanıta
/// göre karta rol rozeti koyar ya da kartı gizler. <see cref="TekSifreClientOptions.OnRoleQuery"/> içinde
/// <see cref="Grant"/> ya da <see cref="Deny"/> çağrılır; ikisi de çağrılmazsa TekSifre "bilinmiyor" sayar ve kartı
/// rol bilgisi olmadan gösterir.
/// </summary>
public sealed class TekSifreRoleQueryContext
{
    internal TekSifreRoleQueryContext(HttpContext httpContext, string subject)
    {
        HttpContext = httpContext;
        Subject = subject;
    }

    /// <summary>Rolleri sorulan kullanıcının TekSifre kimliği (<c>sub</c>). Yerel kullanıcı bununla bulunur.</summary>
    public string Subject { get; }

    public HttpContext HttpContext { get; }

    /// <summary>İsteğin hizmetleri (ör. <c>Services.GetRequiredService&lt;AppDbContext&gt;()</c>).</summary>
    public IServiceProvider Services => HttpContext.RequestServices;

    public CancellationToken CancellationToken => HttpContext.RequestAborted;

    internal bool? HasAccess { get; private set; }

    internal IReadOnlyList<string> RoleNames { get; private set; } = Array.Empty<string>();

    /// <summary>
    /// Kullanıcının bu uygulamada kaydı var. <paramref name="roleNames"/> ekranda görünecek adlardır
    /// (ör. "Yönetici", "Komisyon üyesi"); rol kodu değil, okunur ad verin. Boş bırakılabilir.
    /// </summary>
    public void Grant(params string[] roleNames)
    {
        HasAccess = true;
        RoleNames = (roleNames ?? Array.Empty<string>())
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Kullanıcının bu uygulamada kaydı / rolü yok: TekSifre ana ekranında kart gösterilmez.</summary>
    public void Deny()
    {
        HasAccess = false;
        RoleNames = Array.Empty<string>();
    }
}

/// <param name="Error">Geçersizse nedeni (gizli değer içermez).</param>
public sealed record RoleQueryTokenResult(bool IsValid, string? Subject, string? Error)
{
    public static RoleQueryTokenResult Fail(string error) => new(false, null, error);
}

/// <summary>
/// TekSifre'nin gönderdiği <c>role_query_token</c> doğrulaması: imza (RS256, JWKS), <c>iss</c>, <c>exp</c>,
/// <c>typ = role-query+jwt</c> (zorunlu), <c>aud = urn:teksifre:rol-sorgusu:{ClientId}</c> ve <c>sub</c>.
/// <c>aud</c> client_id'nin kendisi olmadığı için bu belirteç ID token ya da logout_token yerine kullanılamaz;
/// tersi de geçerlidir (ID token ve logout_token burada reddedilir).
/// </summary>
public sealed class RoleQueryTokenValidator
{
    public const string TokenType = "role-query+jwt";
    public const string AudiencePrefix = "urn:teksifre:rol-sorgusu:";

    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(2);

    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };
    private readonly Func<IConfigurationManager<OpenIdConnectConfiguration>> _configurationManager;
    private readonly string _clientId;
    private readonly TimeProvider _time;

    public RoleQueryTokenValidator(IOptionsMonitor<OpenIdConnectOptions> oidcOptions, IOptions<TekSifreClientOptions> options, TimeProvider time)
        : this(() => oidcOptions.Get(TekSifreDefaults.OidcScheme).ConfigurationManager!, options.Value.ClientId, time)
    {
    }

    /// <summary>Testler için: keşif belgesi doğrudan verilir.</summary>
    internal RoleQueryTokenValidator(Func<IConfigurationManager<OpenIdConnectConfiguration>> configurationManager, string clientId, TimeProvider time)
    {
        _configurationManager = configurationManager;
        _clientId = clientId;
        _time = time;
    }

    public async Task<RoleQueryTokenResult> ValidateAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 8192 || !_handler.CanReadToken(token))
        {
            return RoleQueryTokenResult.Fail("role_query_token JWT biçiminde değil");
        }

        var manager = _configurationManager();
        TokenValidationResult validation;
        try
        {
            validation = await _handler.ValidateTokenAsync(token, BuildParameters(await manager.GetConfigurationAsync(cancellationToken)));

            // TekSifre imza anahtarını döndürmüş olabilir: JWKS bir kez yenilenip yeniden denenir.
            if (!validation.IsValid && validation.Exception is SecurityTokenSignatureKeyNotFoundException)
            {
                manager.RequestRefresh();
                validation = await _handler.ValidateTokenAsync(token, BuildParameters(await manager.GetConfigurationAsync(cancellationToken)));
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException)
        {
            return RoleQueryTokenResult.Fail("TekSifre keşif belgesi alınamadı");
        }

        if (!validation.IsValid || validation.SecurityToken is not JsonWebToken jwt)
        {
            return RoleQueryTokenResult.Fail(validation.Exception switch
            {
                SecurityTokenInvalidLifetimeException or SecurityTokenExpiredException => "süresi dolmuş (exp)",
                SecurityTokenInvalidIssuerException => "iss beklenen TekSifre adresi değil",
                SecurityTokenInvalidAudienceException => "aud bu uygulamanın rol sorgusu değil",
                SecurityTokenSignatureKeyNotFoundException => "imza anahtarı (kid) JWKS'te yok",
                SecurityTokenInvalidSignatureException => "imza geçersiz",
                _ => "token doğrulanamadı",
            });
        }

        // typ burada ZORUNLU: aynı anahtarla imzalanan başka belirteç türleri (ID token, logout_token) kabul edilmez.
        if (!string.Equals(jwt.Typ, TokenType, StringComparison.OrdinalIgnoreCase))
        {
            return RoleQueryTokenResult.Fail("typ başlığı role-query+jwt değil");
        }

        var subject = jwt.Subject;
        return string.IsNullOrEmpty(subject) ? RoleQueryTokenResult.Fail("sub yok") : new RoleQueryTokenResult(true, subject, null);
    }

    private TokenValidationParameters BuildParameters(OpenIdConnectConfiguration configuration) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = configuration.Issuer,
        ValidateAudience = true,
        ValidAudience = AudiencePrefix + _clientId,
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
}
