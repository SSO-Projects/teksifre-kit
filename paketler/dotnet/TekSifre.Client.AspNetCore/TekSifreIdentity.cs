using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TekSifre.Client.AspNetCore;

/// <summary>
/// ASP.NET Identity kullanan uygulamalarda TekSifre girişinin bağlamı: TekSifre'den gelen kişi hangi yerel
/// kullanıcıdır? Örnek:
/// <code>
/// builder.Services.AddTekSifreIdentity&lt;AppUser&gt;(builder.Configuration, async ctx =&gt;
/// {
///     var t = ctx.TekSifre;
///     var user = ctx.LinkedUser ?? await ctx.Users.FindByNameAsync(t.StudentNo ?? t.PersonnelNo ?? "");
///     if (user is null &amp;&amp; t.HasRole(TekSifreRoles.Ogrenci))
///     {
///         user = new AppUser { UserName = t.StudentNo };
///         await ctx.Users.CreateAsync(user);          // parolasız
///         await ctx.Users.AddToRoleAsync(user, "Ogrenci");
///     }
///     if (user is null) ctx.Reject("uygulamada kaydı yok", "yetki_yok");
///     return user;
/// });
/// </code>
/// </summary>
public sealed class TekSifreIdentitySignInContext<TUser> where TUser : class
{
    internal TekSifreIdentitySignInContext(HttpContext httpContext, TekSifreUser tekSifre, TUser? linkedUser, UserManager<TUser> users)
    {
        HttpContext = httpContext;
        TekSifre = tekSifre;
        LinkedUser = linkedUser;
        Users = users;
    }

    public HttpContext HttpContext { get; }

    /// <summary>TekSifre'den gelen kullanıcı bilgileri (numara, ad, bölüm, TekSifre rolleri).</summary>
    public TekSifreUser TekSifre { get; }

    /// <summary>
    /// Bu TekSifre hesabına (<c>sub</c>) daha önce bağlanmış yerel kullanıcı; ilk girişte <c>null</c>.
    /// Bağlantıyı paket kurar (<c>AspNetUserLogins</c>): döndürdüğünüz kullanıcı sonraki girişlerde burada gelir.
    /// </summary>
    public TUser? LinkedUser { get; }

    public UserManager<TUser> Users { get; }

    internal string? RejectReason { get; private set; }

    internal string RejectCode { get; private set; } = RejectCodes.Default;

    /// <summary>
    /// Girişi reddeder; kullanıcı <see cref="TekSifreClientOptions.ErrorPath"/> adresine
    /// <c>teksifre_hata=&lt;code&gt;</c> ile yönlendirilir. Gerekçe yalnızca günlüğe yazılır.
    /// </summary>
    public void Reject(string reason, string code = RejectCodes.Default)
    {
        RejectReason = string.IsNullOrWhiteSpace(reason) ? RejectCodes.Default : reason;
        RejectCode = RejectCodes.Normalize(code);
    }
}

internal sealed class TekSifreIdentityResolver<TUser> where TUser : class
{
    public TekSifreIdentityResolver(Func<TekSifreIdentitySignInContext<TUser>, Task<TUser?>> resolve) => Resolve = resolve;

    public Func<TekSifreIdentitySignInContext<TUser>, Task<TUser?>> Resolve { get; }
}

public static class TekSifreIdentityExtensions
{
    /// <summary>Yerel kullanıcıyı TekSifre hesabına bağlayan dış giriş kaydının sağlayıcı adı (<c>AspNetUserLogins.LoginProvider</c>).</summary>
    public const string LoginProvider = "TekSifre";

    /// <summary>
    /// ASP.NET Identity kullanan uygulamaya TekSifre'yi <b>dış giriş sağlayıcısı</b> olarak ekler.
    /// <c>AddIdentity</c> / <c>AddDefaultIdentity</c> kurulumu, oturum çerezi, roller, politikalar ve güvenlik damgası
    /// olduğu gibi kalır; yalnızca parola sorma adımının yerini TekSifre alır.
    /// <para>
    /// <paramref name="resolveUser"/> TekSifre'den gelen kişinin hangi yerel kullanıcı olduğunu döndürür
    /// (yoksa oluşturur); <c>null</c> dönerse giriş reddedilir. Rollerin TekSifre'ye eşitlenmesi de burada yapılır.
    /// </para>
    /// </summary>
    public static AuthenticationBuilder AddTekSifreIdentity<TUser>(
        this IServiceCollection services,
        IConfiguration configuration,
        Func<TekSifreIdentitySignInContext<TUser>, Task<TUser?>> resolveUser,
        Action<TekSifreClientOptions>? configure = null)
        where TUser : class
    {
        ArgumentNullException.ThrowIfNull(resolveUser);

        TekSifreServiceCollectionExtensions.AddTekSifreCore(services, configuration, configure);
        services.AddSingleton(new TekSifreIdentityResolver<TUser>(resolveUser));

        services.AddOptions<OpenIdConnectOptions>(TekSifreDefaults.OidcScheme)
            .Configure<IOptions<TekSifreClientOptions>>((oidc, ts) =>
                TekSifreServiceCollectionExtensions.ConfigureOidc(oidc, ts.Value, IdentityConstants.ExternalScheme, identityMode: true));

        // Identity'nin oturum çerezi: önce TekSifre oturumu (back-channel logout, 8 saatlik mutlak süre) denetlenir,
        // sonra uygulamanın kendi denetimi (güvenlik damgası) çalışır. PostConfigure: uygulamanın çerez ayarlarından sonra sarar.
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .PostConfigure<IOptions<TekSifreClientOptions>>((cookie, ts) =>
            {
                var previous = cookie.Events.OnValidatePrincipal;
                cookie.Events.OnValidatePrincipal = async context =>
                {
                    if (context.Properties.Items.TryGetValue(TekSifreDefaults.SubjectKey, out var sub))
                    {
                        context.Properties.Items.TryGetValue(TekSifreDefaults.SessionIdKey, out var sid);
                        if (await TekSifreServiceCollectionExtensions.RejectIfSessionEndedAsync(context, ts.Value, sid, sub))
                        {
                            return;
                        }
                    }

                    await previous(context);
                };
            });

        // Varsayılan şemalara dokunulmaz: onları Identity belirler.
        return services.AddAuthentication().AddOpenIdConnect(TekSifreDefaults.OidcScheme, "TekSifre", _ => { });
    }

    /// <summary>
    /// Identity modunun uçları (ön ek: <see cref="TekSifreClientOptions.EndpointPrefix"/>):
    /// <c>GET /login?returnUrl=</c>, <c>GET /complete</c> (TekSifre dönüşünden sonra oturumu açar), <c>POST /logout</c>,
    /// <c>GET /me</c>, <c>POST /backchannel-logout</c>. Uygulamanın <c>UseAuthentication</c> / <c>UseAuthorization</c>
    /// çağrıları değişmez.
    /// </summary>
    public static RouteGroupBuilder MapTekSifreIdentityEndpoints<TUser>(this IEndpointRouteBuilder endpoints) where TUser : class
    {
        var services = endpoints.ServiceProvider;
        if (services.GetService<TekSifreIdentityResolver<TUser>>() is null)
        {
            throw new InvalidOperationException(
                $"MapTekSifreIdentityEndpoints<{typeof(TUser).Name}> için önce services.AddTekSifreIdentity<{typeof(TUser).Name}>(...) çağrılmalıdır.");
        }

        if (services.GetService<IServiceProviderIsService>()?.IsService(typeof(SignInManager<TUser>)) == false)
        {
            throw new InvalidOperationException(
                $"TekSifre Identity modu SignInManager<{typeof(TUser).Name}> ister: AddIdentity / AddDefaultIdentity kurulumu kaldırılmamalıdır.");
        }

        var ts = services.GetRequiredService<IOptions<TekSifreClientOptions>>().Value;
        var group = endpoints.MapGroup(ts.NormalizedPrefix);

        // TekSifre'ye gönderir; dönüşte önce OIDC ara katmanı kimliği doğrular, sonra /complete yerel oturumu açar.
        group.MapGet("/login", (HttpContext context, string? returnUrl) =>
            {
                var complete = QueryHelpers.AddQueryString(context.Request.PathBase + ts.NormalizedPrefix + "/complete", "returnUrl", LocalUrl.Safe(returnUrl, "/"));
                return Results.Challenge(new AuthenticationProperties { RedirectUri = complete }, new[] { TekSifreDefaults.OidcScheme });
            })
            .AllowAnonymous();

        group.MapGet("/complete", CompleteAsync<TUser>).AllowAnonymous();

        // Düz bir HTML form POST'u ile çağrılır. Parolayla (TekSifre'siz) girmiş kullanıcı yalnızca yerelden çıkar.
        group.MapPost("/logout", async (HttpContext context, SignInManager<TUser> signInManager) =>
            {
                var after = LocalUrl.Safe(ts.AfterLogoutPath, "/");
                var session = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
                var viaTekSifre = session.Succeeded && session.Properties?.Items.ContainsKey(TekSifreDefaults.SubjectKey) == true;
                var idToken = session.Properties?.GetTokenValue("id_token");

                await signInManager.SignOutAsync();
                if (!viaTekSifre)
                {
                    return Results.LocalRedirect(after);
                }

                var properties = new AuthenticationProperties { RedirectUri = after };
                properties.SetParameter(TekSifreDefaults.IdTokenParameter, idToken);
                return Results.SignOut(properties, new[] { TekSifreDefaults.OidcScheme });
            })
            .AllowAnonymous()
            .DisableAntiforgery();

        // Oturum varsa kısa bir özet, yoksa 401. Roller uygulamanın kendi rolleridir (Identity'nin ürettiği kimlikten).
        group.MapGet("/me", async (HttpContext context) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                var session = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
                if (!session.Succeeded || session.Principal?.Identity is not ClaimsIdentity identity)
                {
                    return Results.Json(new { error = "oturum_yok" }, statusCode: StatusCodes.Status401Unauthorized);
                }

                string? subject = null;
                session.Properties?.Items.TryGetValue(TekSifreDefaults.SubjectKey, out subject);
                return Results.Json(new
                {
                    subject,
                    userName = identity.Name,
                    roles = identity.FindAll(identity.RoleClaimType).Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray(),
                    viaTekSifre = subject is not null,
                });
            })
            .AllowAnonymous();

        group.MapPost("/backchannel-logout", TekSifreApplicationBuilderExtensions.HandleBackChannelLogoutAsync)
            .AllowAnonymous()
            .DisableAntiforgery();

        group.MapPost("/roles", TekSifreApplicationBuilderExtensions.HandleRoleQueryAsync)
            .AllowAnonymous()
            .DisableAntiforgery();

        return group;
    }

    private static async Task<IResult> CompleteAsync<TUser>(
        HttpContext context, string? returnUrl, UserManager<TUser> users, SignInManager<TUser> signInManager,
        TekSifreIdentityResolver<TUser> resolver, IOptions<TekSifreClientOptions> options, TimeProvider time, ILoggerFactory loggers)
        where TUser : class
    {
        var ts = options.Value;
        var logger = loggers.CreateLogger("TekSifre.Client");
        context.Response.Headers.CacheControl = "no-store";

        IResult Fail(string code) => Results.Redirect(TekSifreRequest.ErrorUrl(context.Request, ts, code));

        // OIDC ara katmanının doğrulayıp geçici (dış giriş) çerezine yazdığı kimlik. Yalnızca bu istekte kullanılır.
        var external = await context.AuthenticateAsync(IdentityConstants.ExternalScheme);
        var tekSifre = external.Succeeded ? TekSifreUser.FromPrincipal(external.Principal) : null;
        await context.SignOutAsync(IdentityConstants.ExternalScheme);
        if (tekSifre is null)
        {
            logger.LogWarning("TekSifre girişi tamamlanamadı: doğrulanmış TekSifre kimliği bulunamadı.");
            return Fail("dogrulanamadi");
        }

        var linked = await users.FindByLoginAsync(LoginProvider, tekSifre.Subject);
        var signIn = new TekSifreIdentitySignInContext<TUser>(context, tekSifre, linked, users);
        var user = await resolver.Resolve(signIn);
        if (user is null || signIn.RejectReason is not null)
        {
            logger.LogWarning("Giriş uygulama tarafından reddedildi: {Reason}. sub: {Sub}",
                LogText.Clean(signIn.RejectReason ?? "yerel kullanıcı bulunamadı"), LogText.Clean(tekSifre.Subject));
            return Fail(signIn.RejectCode);
        }

        var userId = await users.GetUserIdAsync(user);
        if (linked is not null && !string.Equals(await users.GetUserIdAsync(linked), userId, StringComparison.Ordinal))
        {
            // Bir TekSifre hesabı sessizce başka bir yerel kullanıcıya taşınamaz (hesap ele geçirmeye açık olurdu).
            logger.LogWarning("Giriş reddedildi: TekSifre hesabı başka bir yerel kullanıcıya bağlı. sub: {Sub}", LogText.Clean(tekSifre.Subject));
            return Fail("hesap_cakismasi");
        }

        if (linked is null)
        {
            var link = await users.AddLoginAsync(user, new UserLoginInfo(LoginProvider, tekSifre.Subject, LoginProvider));
            if (!link.Succeeded)
            {
                logger.LogWarning("Giriş reddedildi: yerel kullanıcı TekSifre hesabına bağlanamadı ({Errors}). sub: {Sub}",
                    LogText.Clean(string.Join(", ", link.Errors.Select(e => e.Code))), LogText.Clean(tekSifre.Subject));
                return Fail("hesap_cakismasi");
            }
        }

        if (!await signInManager.CanSignInAsync(user) || (users.SupportsUserLockout && await users.IsLockedOutAsync(user)))
        {
            logger.LogWarning("Giriş reddedildi: yerel hesap kilitli ya da girişe kapalı. sub: {Sub}", LogText.Clean(tekSifre.Subject));
            return Fail("hesap_kapali");
        }

        var properties = new AuthenticationProperties { IsPersistent = false };
        properties.Items[TekSifreDefaults.SubjectKey] = tekSifre.Subject;
        if (!string.IsNullOrEmpty(tekSifre.SessionId))
        {
            properties.Items[TekSifreDefaults.SessionIdKey] = tekSifre.SessionId;
        }

        properties.Items[TekSifreDefaults.LoginTimeKey] = time.GetUtcNow().ToString("o", CultureInfo.InvariantCulture);
        var idToken = external.Properties?.GetTokenValue("id_token");
        if (idToken is not null)
        {
            properties.StoreTokens(new[] { new AuthenticationToken { Name = "id_token", Value = idToken } });
        }

        await signInManager.SignInAsync(user, properties, LoginProvider);
        return Results.LocalRedirect(LocalUrl.Safe(returnUrl, "/"));
    }
}
