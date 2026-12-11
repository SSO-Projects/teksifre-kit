using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace TekSifre.Client.AspNetCore;

public static class TekSifreDefaults
{
    /// <summary>Yerel oturum çerezinin şeması (varsayılan şema: <c>[Authorize]</c> bunu kullanır).</summary>
    public const string CookieScheme = CookieAuthenticationDefaults.AuthenticationScheme;

    /// <summary>TekSifre OpenID Connect şeması.</summary>
    public const string OidcScheme = "TekSifre";

    internal const string LoginTimeKey = "teksifre.giris";

    // Identity modunda TekSifre oturum bilgisi claim olarak değil çerezin özelliklerinde taşınır:
    // Identity kullanıcıyı yeniden doğrularken (güvenlik damgası) claim'leri baştan üretir, özellikler ise korunur.
    internal const string SubjectKey = "teksifre.sub";
    internal const string SessionIdKey = "teksifre.sid";
    internal const string IdTokenParameter = "teksifre.id_token";
}

public static class TekSifreServiceCollectionExtensions
{
    /// <summary>
    /// TekSifre girişini ekler: çerez oturumu + OpenID Connect (Authorization Code + PKCE), rol eşleme,
    /// back-channel logout deposu. Ayarlar <c>TekSifre</c> bölümünden okunur; <paramref name="configure"/> ile ezilebilir.
    /// </summary>
    public static AuthenticationBuilder AddTekSifre(this IServiceCollection services, IConfiguration configuration, Action<TekSifreClientOptions>? configure = null)
    {
        AddTekSifreCore(services, configuration, configure);

        services.AddOptions<CookieAuthenticationOptions>(TekSifreDefaults.CookieScheme)
            .Configure<IOptions<TekSifreClientOptions>>((cookie, ts) => ConfigureCookie(cookie, ts.Value));
        services.AddOptions<OpenIdConnectOptions>(TekSifreDefaults.OidcScheme)
            .Configure<IOptions<TekSifreClientOptions>>((oidc, ts) => ConfigureOidc(oidc, ts.Value, TekSifreDefaults.CookieScheme, identityMode: false));

        return services
            .AddAuthentication(o =>
            {
                o.DefaultScheme = TekSifreDefaults.CookieScheme;

                // Korunan sayfaya oturumsuz gelen kullanıcı çerez şemasıyla karşılanır: API ise 401, sayfa ise /login ucuna.
                o.DefaultChallengeScheme = TekSifreDefaults.CookieScheme;
            })
            .AddCookie(TekSifreDefaults.CookieScheme)
            .AddOpenIdConnect(TekSifreDefaults.OidcScheme, "TekSifre", _ => { });
    }

    /// <summary>İki modun (paketin kendi oturumu / ASP.NET Identity) ortak kayıtları.</summary>
    internal static void AddTekSifreCore(IServiceCollection services, IConfiguration configuration, Action<TekSifreClientOptions>? configure)
    {
        var options = services.AddOptions<TekSifreClientOptions>().Bind(configuration.GetSection(TekSifreClientOptions.SectionName));
        if (configure is not null)
        {
            options.Configure(configure);
        }

        options
            .Validate(o => !string.IsNullOrWhiteSpace(o.ClientId), "TekSifre:ClientId boş olamaz.")
            .Validate(
                o => Uri.TryCreate(o.NormalizedAuthority, UriKind.Absolute, out var uri)
                     && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)),
                "TekSifre:Authority https:// ile başlamalıdır (http yalnızca localhost için kabul edilir).")
            .Validate(o => o.SessionLifetime > TimeSpan.Zero, "TekSifre:SessionLifetime pozitif olmalıdır.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ITekSifreSessionStore, MemoryTekSifreSessionStore>();
        services.TryAddSingleton<LogoutTokenValidator>();
        services.TryAddSingleton<RoleQueryTokenValidator>();

        // OIDC ara katmanı dönüş adresindeki error/error_description değerlerini OLDUĞU GİBİ günlüğe yazar (log enjeksiyonu).
        // Bu kayıt kapatılır; aynı hata OnRemoteFailure içinde temizlenerek yazılır.
        services.Configure<LoggerFilterOptions>(o =>
            o.AddFilter("Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectHandler", LogLevel.Critical));
    }

    /// <summary>
    /// Back-channel logout iptal listesini <see cref="Microsoft.Extensions.Caching.Distributed.IDistributedCache"/>'te tutar
    /// (birden çok sunucu, sunucusuz ortam). Önce bir dağıtık önbellek eklenmelidir (ör. <c>AddStackExchangeRedisCache</c>).
    /// </summary>
    public static IServiceCollection AddTekSifreDistributedSessionStore(this IServiceCollection services)
    {
        services.RemoveAll<ITekSifreSessionStore>();
        services.AddSingleton<ITekSifreSessionStore, DistributedTekSifreSessionStore>();
        return services;
    }

    private static void ConfigureCookie(CookieAuthenticationOptions cookie, TekSifreClientOptions ts)
    {
        cookie.Cookie.Name = ts.EffectiveCookieName;
        cookie.Cookie.HttpOnly = true;
        cookie.Cookie.SameSite = SameSiteMode.Lax;
        cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        cookie.ExpireTimeSpan = ts.SessionLifetime;
        cookie.SlidingExpiration = false;

        cookie.Events.OnRedirectToLogin = context =>
        {
            if (TekSifreRequest.IsApi(context.Request, ts))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }

            var returnUrl = context.Request.PathBase + context.Request.Path + context.Request.QueryString;
            context.Response.Redirect(QueryHelpers.AddQueryString(context.Request.PathBase + ts.NormalizedPrefix + "/login", "returnUrl", returnUrl));
            return Task.CompletedTask;
        };

        cookie.Events.OnRedirectToAccessDenied = context =>
        {
            if (TekSifreRequest.IsApi(context.Request, ts))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }

            context.Response.Redirect(TekSifreRequest.ErrorUrl(context.Request, ts, "erisim_yok"));
            return Task.CompletedTask;
        };

        cookie.Events.OnValidatePrincipal = async context =>
        {
            var principal = context.Principal;
            if (principal?.Identity?.IsAuthenticated != true)
            {
                return;
            }

            var sid = principal.FindFirst(TekSifreClaims.SessionId)?.Value;
            var sub = principal.FindFirst(TekSifreClaims.Subject)?.Value;
            await RejectIfSessionEndedAsync(context, ts, sid, sub);
        };
    }

    /// <summary>
    /// TekSifre oturumu kapatıldıysa (back-channel logout) ya da mutlak süresi dolduysa yerel oturumu düşürür.
    /// Düşürdüyse <c>true</c> döner.
    /// </summary>
    internal static async Task<bool> RejectIfSessionEndedAsync(CookieValidatePrincipalContext context, TekSifreClientOptions ts, string? sid, string? sub)
    {
        var services = context.HttpContext.RequestServices;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var store = services.GetRequiredService<ITekSifreSessionStore>();
        var loginTime = GetLoginTime(context.Properties) ?? context.Properties.IssuedUtc;

        string? reason = null;
        if (await store.IsRevokedAsync(sid, sub, loginTime, context.HttpContext.RequestAborted))
        {
            reason = "TekSifre bu oturumu kapattı (back-channel logout)";
        }
        else if (loginTime is not null && now - loginTime.Value > ts.SessionLifetime)
        {
            reason = "oturum süresi doldu";
        }

        if (reason is null)
        {
            return false;
        }

        services.GetRequiredService<ILoggerFactory>().CreateLogger("TekSifre.Client")
            .LogInformation("Yerel oturum kapatıldı: {Reason}. sid: {Sid}", reason, LogText.Clean(sid));
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
        return true;
    }

    internal static void ConfigureOidc(OpenIdConnectOptions oidc, TekSifreClientOptions ts, string signInScheme, bool identityMode)
    {
        oidc.SignInScheme = signInScheme;
        oidc.Authority = ts.NormalizedAuthority;
        oidc.ClientId = ts.ClientId;
        oidc.ClientSecret = string.IsNullOrEmpty(ts.ClientSecret) ? null : ts.ClientSecret;
        oidc.RequireHttpsMetadata = !ts.IsLoopbackHttpAuthority;

        oidc.ResponseType = OpenIdConnectResponseType.Code;
        oidc.ResponseMode = OpenIdConnectResponseMode.Query;
        oidc.UsePkce = true;

        oidc.Scope.Clear();
        foreach (var scope in (ts.Scope ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal))
        {
            oidc.Scope.Add(scope);
        }

        if (!oidc.Scope.Contains("openid"))
        {
            oidc.Scope.Add("openid");
        }

        oidc.SaveTokens = true; // çıkışta id_token_hint için; OnTicketReceived içinde yalnızca id_token bırakılır
        oidc.GetClaimsFromUserInfoEndpoint = true;
        oidc.MapInboundClaims = false; // claim adları TekSifre'nin gönderdiği gibi kalır (sub, name, role ...)
        oidc.TokenValidationParameters.NameClaimType = TekSifreClaims.Name;
        oidc.TokenValidationParameters.RoleClaimType = TekSifreClaims.Role;

        oidc.CallbackPath = ts.CallbackPath;
        oidc.SignedOutCallbackPath = ts.SignedOutCallbackPath;
        oidc.SignedOutRedirectUri = LocalUrl.Safe(ts.AfterLogoutPath, "/");

        // Yanıt modu "query": dönüş üst düzey GET'tir, Lax çerezler gönderilir (HTTP'de SameSite=None kabul edilmez).
        oidc.NonceCookie.Name = ts.EffectiveCookieName + ".Nonce.";
        oidc.NonceCookie.SameSite = SameSiteMode.Lax;
        oidc.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        oidc.CorrelationCookie.Name = ts.EffectiveCookieName + ".Correlation.";
        oidc.CorrelationCookie.SameSite = SameSiteMode.Lax;
        oidc.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        foreach (var key in new[]
                 {
                     TekSifreClaims.PreferredUserName, TekSifreClaims.UserType, TekSifreClaims.Title,
                     TekSifreClaims.StudentNo, TekSifreClaims.PersonnelNo, TekSifreClaims.Department,
                 })
        {
            oidc.ClaimActions.MapUniqueJsonKey(key, key);
        }

        oidc.ClaimActions.Add(new UniqueJsonClaimAction(TekSifreClaims.EmailVerified));
        oidc.ClaimActions.Add(new UniqueJsonClaimAction(TekSifreClaims.Role));

        oidc.Events.OnTicketReceived = context => OnTicketReceivedAsync(context, ts, identityMode);

        // Identity modunda çıkış anında yerel oturum çoktan kapatılmıştır; id_token_hint çıkış ucundan parametreyle gelir.
        oidc.Events.OnRedirectToIdentityProviderForSignOut = context =>
        {
            var idToken = context.Properties?.GetParameter<string>(TekSifreDefaults.IdTokenParameter);
            if (!string.IsNullOrEmpty(idToken))
            {
                context.ProtocolMessage.IdTokenHint = idToken;
            }

            return Task.CompletedTask;
        };
        oidc.Events.OnRemoteFailure = context =>
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("TekSifre.Client");
            logger.LogWarning("TekSifre girişi tamamlanamadı: {Message}", LogText.Clean(context.Failure?.Message));

            var code = context.Failure?.Data["error"] as string;
            context.Response.Redirect(TekSifreRequest.ErrorUrl(context.Request, ts, string.IsNullOrEmpty(code) ? "dogrulanamadi" : code));
            context.HandleResponse();
            return Task.CompletedTask;
        };
    }

    private static async Task OnTicketReceivedAsync(TicketReceivedContext context, TekSifreClientOptions ts, bool identityMode)
    {
        if (context.Principal?.Identity is not ClaimsIdentity identity || context.Properties is null)
        {
            return;
        }

        // TekSifre rolleri "role" claim'inden "teksifre_role"e taşınır: "role" yalnızca UYGULAMANIN verdiği rolleri taşır.
        // Böylece uygulamada TekSifre rolüyle aynı adı taşıyan bir rol (ör. BolumBaskani) kendiliğinden yetki kazanmaz.
        var teksifreRoles = RoleClaims.MoveToTekSifreRoles(identity);

        if (!identityMode)
        {
            foreach (var appRole in RoleMapper.Map(teksifreRoles, ts.RoleMap))
            {
                identity.AddClaim(new Claim(TekSifreClaims.Role, appRole));
            }
        }

        if (!identityMode && ts.OnSignedIn is not null)
        {
            var signIn = new TekSifreSignInContext(context.HttpContext, identity, TekSifreUser.FromPrincipal(context.Principal)!);
            await ts.OnSignedIn(signIn);
            if (signIn.RejectReason is not null)
            {
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("TekSifre.Client")
                    .LogWarning("Giriş uygulama tarafından reddedildi: {Reason}. sub: {Sub}", LogText.Clean(signIn.RejectReason), LogText.Clean(signIn.User.Subject));
                context.Response.Redirect(TekSifreRequest.ErrorUrl(context.Request, ts, signIn.RejectCode));
                context.HandleResponse();
                return;
            }
        }

        // Çerez küçük kalsın: yalnızca çıkışta gereken id_token saklanır (access token kullanılmaz).
        var idToken = context.Properties.GetTokenValue("id_token");
        context.Properties.StoreTokens(idToken is null
            ? Array.Empty<AuthenticationToken>()
            : new[] { new AuthenticationToken { Name = "id_token", Value = idToken } });

        var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        context.Properties.Items[TekSifreDefaults.LoginTimeKey] = now.ToString("o", CultureInfo.InvariantCulture);
    }

    internal static DateTimeOffset? GetLoginTime(AuthenticationProperties properties) =>
        properties.Items.TryGetValue(TekSifreDefaults.LoginTimeKey, out var value)
        && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : null;
}

public static class TekSifreApplicationBuilderExtensions
{
    /// <summary>
    /// <c>UseAuthentication</c> + API CSRF denetimi + <c>UseAuthorization</c>. <c>UseRouting</c>'den sonra çağrılır.
    /// </summary>
    public static IApplicationBuilder UseTekSifre(this IApplicationBuilder app)
    {
        var ts = app.ApplicationServices.GetRequiredService<IOptions<TekSifreClientOptions>>().Value;

        app.UseAuthentication();
        app.Use(async (context, next) =>
        {
            if (ts.RequireCsrfHeader
                && !HttpMethods.IsGet(context.Request.Method)
                && !HttpMethods.IsHead(context.Request.Method)
                && !HttpMethods.IsOptions(context.Request.Method)
                && TekSifreRequest.IsApi(context.Request, ts)
                && !TekSifreRequest.IsPackageEndpoint(context.Request, ts)
                && context.User.Identity?.IsAuthenticated == true
                && !context.Request.Headers.ContainsKey(ts.CsrfHeaderName))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "csrf",
                    error_description = $"Yazma isteklerinde '{ts.CsrfHeaderName}' başlığı gönderilmelidir.",
                });
                return;
            }

            await next();
        });
        app.UseAuthorization();
        return app;
    }

    /// <summary>
    /// <c>GET {prefix}/login?returnUrl=</c>, <c>POST {prefix}/logout</c>, <c>GET {prefix}/me</c> ve
    /// <c>POST {prefix}/backchannel-logout</c> uçlarını ekler (prefix: <see cref="TekSifreClientOptions.EndpointPrefix"/>).
    /// </summary>
    public static RouteGroupBuilder MapTekSifreEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var ts = endpoints.ServiceProvider.GetRequiredService<IOptions<TekSifreClientOptions>>().Value;
        var group = endpoints.MapGroup(ts.NormalizedPrefix);

        // Tarayıcıyı TekSifre giriş sayfasına gönderir; giriş bitince returnUrl'e (yalnızca bu sitedeki bir yol) döner.
        group.MapGet("/login", (string? returnUrl) =>
                Results.Challenge(new AuthenticationProperties { RedirectUri = LocalUrl.Safe(returnUrl, "/") }, new[] { TekSifreDefaults.OidcScheme }))
            .AllowAnonymous();

        // Yerel oturumu kapatır ve TekSifre'den de çıkış yapar. Düz bir HTML form POST'u ile çağrılır (fetch değil),
        // çünkü yanıt TekSifre'ye yönlendirmedir.
        // TekSifre ile açılmamış (sub taşımayan) oturum, ör. kurum dışı kullanıcının yerel parola girişi, yalnızca yerelden
        // kapatılır: TekSifre'de oturumu olmayan kişi TekSifre çıkışına gönderilmez.
        group.MapPost("/logout", async (HttpContext context) =>
            {
                var after = LocalUrl.Safe(ts.AfterLogoutPath, "/");
                if (context.User.Identity?.IsAuthenticated != true)
                {
                    return Results.LocalRedirect(after);
                }

                if (string.IsNullOrEmpty(context.User.GetTekSifreSubject()))
                {
                    await context.SignOutAsync(TekSifreDefaults.CookieScheme);
                    return Results.LocalRedirect(after);
                }

                return Results.SignOut(
                    new AuthenticationProperties { RedirectUri = after },
                    new[] { TekSifreDefaults.CookieScheme, TekSifreDefaults.OidcScheme });
            })
            .AllowAnonymous()
            .DisableAntiforgery();

        // Arayüzün (SPA) oturumu öğrenmesi için: oturum varsa kullanıcı bilgileri, yoksa 401.
        group.MapGet("/me", (HttpContext context) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                var user = context.User.GetTekSifreUser();
                return user is null
                    ? Results.Json(new { error = "oturum_yok" }, statusCode: StatusCodes.Status401Unauthorized)
                    : Results.Json(user);
            })
            .AllowAnonymous();

        // Bu adresi tarayıcı değil TekSifre sunucusu çağırır; güvenlik logout_token imzasına dayanır.
        group.MapPost("/backchannel-logout", HandleBackChannelLogoutAsync)
            .AllowAnonymous()
            .DisableAntiforgery();

        // TekSifre ana ekranı için rol sorgusu; bunu da tarayıcı değil TekSifre sunucusu çağırır.
        group.MapPost("/roles", HandleRoleQueryAsync)
            .AllowAnonymous()
            .DisableAntiforgery();

        return group;
    }

    internal static async Task<IResult> HandleRoleQueryAsync(
        HttpContext context, RoleQueryTokenValidator validator, IOptions<TekSifreClientOptions> options, ILoggerFactory loggers)
    {
        context.Response.Headers.CacheControl = "no-store";
        var callback = options.Value.OnRoleQuery;
        if (callback is null)
        {
            return Results.NotFound();
        }

        if (!context.Request.HasFormContentType)
        {
            return Invalid("istek application/x-www-form-urlencoded olmalı");
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var result = await validator.ValidateAsync(form["role_query_token"].ToString(), context.RequestAborted);
        if (!result.IsValid)
        {
            loggers.CreateLogger("TekSifre.Client").LogWarning("Rol sorgusu reddedildi: {Reason}", result.Error);
            return Invalid(result.Error ?? "token doğrulanamadı");
        }

        var query = new TekSifreRoleQueryContext(context, result.Subject!);
        await callback(query);

        // Uygulama karar vermediyse yanıt gövdesizdir: TekSifre bunu "bilinmiyor" sayar.
        return query.HasAccess is null
            ? Results.NoContent()
            : Results.Json(new Dictionary<string, object> { ["erisim"] = query.HasAccess.Value, ["roller"] = query.RoleNames });

        static IResult Invalid(string description) =>
            Results.Json(new { error = "invalid_request", error_description = description }, statusCode: StatusCodes.Status400BadRequest);
    }

    internal static async Task<IResult> HandleBackChannelLogoutAsync(
        HttpContext context, LogoutTokenValidator validator, ITekSifreSessionStore store, TimeProvider time, ILoggerFactory loggers)
    {
        context.Response.Headers.CacheControl = "no-store";
        var logger = loggers.CreateLogger("TekSifre.Client");
        var cancellationToken = context.RequestAborted;

        if (!context.Request.HasFormContentType)
        {
            return Invalid("istek application/x-www-form-urlencoded olmalı");
        }

        var form = await context.Request.ReadFormAsync(cancellationToken);
        var result = await validator.ValidateAsync(form["logout_token"].ToString(), cancellationToken);
        if (!result.IsValid)
        {
            logger.LogWarning("Back-channel logout reddedildi: {Reason}", result.Error);
            return Invalid(result.Error ?? "token doğrulanamadı");
        }

        if (string.IsNullOrEmpty(result.TokenId) || !await store.TryRegisterTokenIdAsync(result.TokenId, result.ExpiresAt, cancellationToken))
        {
            logger.LogWarning("Back-channel logout reddedildi: logout_token daha önce işlendi.");
            return Invalid("logout_token daha önce işlendi (jti)");
        }

        if (!string.IsNullOrEmpty(result.SessionId))
        {
            await store.RevokeSessionAsync(result.SessionId, cancellationToken);
        }
        else
        {
            await store.RevokeSubjectAsync(result.Subject!, time.GetUtcNow(), cancellationToken);
        }

        logger.LogInformation("Back-channel logout alındı. sid: {Sid}", LogText.Clean(result.SessionId ?? "(yok; kullanıcı düzeyinde)"));
        return Results.Ok();

        static IResult Invalid(string description) =>
            Results.Json(new { error = "invalid_request", error_description = description }, statusCode: StatusCodes.Status400BadRequest);
    }
}

internal static class TekSifreRequest
{
    private static readonly string[] PackageRoutes = { "/login", "/logout", "/me", "/backchannel-logout", "/roles" };

    /// <summary>
    /// Paketin kendi uçlarından biri mi? CSRF başlığı yalnızca bunlardan istenmez; aynı ön eki (ör. <c>/api/auth</c>)
    /// paylaşan uygulama uçları (profil güncelleme, şifre değiştirme ...) denetime tabidir.
    /// </summary>
    public static bool IsPackageEndpoint(HttpRequest request, TekSifreClientOptions ts)
    {
        foreach (var route in PackageRoutes)
        {
            if (request.Path.Equals(ts.NormalizedPrefix + route, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsApi(HttpRequest request, TekSifreClientOptions ts) =>
        !string.IsNullOrWhiteSpace(ts.ApiPathPrefix) && request.Path.StartsWithSegments("/" + ts.ApiPathPrefix.Trim().Trim('/'));

    public static string ErrorUrl(HttpRequest request, TekSifreClientOptions ts, string code) =>
        QueryHelpers.AddQueryString(request.PathBase + LocalUrl.Safe(ts.ErrorPath, "/"), "teksifre_hata", code);
}
