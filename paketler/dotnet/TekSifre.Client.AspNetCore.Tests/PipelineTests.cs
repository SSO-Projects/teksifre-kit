using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace TekSifre.Client.AspNetCore.Tests;

/// <summary>Paketi kullanan küçük bir uygulama (TestServer) üzerinde uçların ve oturum denetimlerinin davranışı.</summary>
public sealed class PipelineTests : IAsyncLifetime
{
    private readonly FakeIdp _idp = new();
    private readonly FakeTime _time = new(DateTimeOffset.UtcNow);
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TekSifre:Authority"] = FakeIdp.Issuer,
            ["TekSifre:ClientId"] = FakeIdp.ClientId,
            ["TekSifre:ClientSecret"] = "gizli",
            ["TekSifre:EndpointPrefix"] = "/api/auth",
            ["TekSifre:RoleMap:Instructor:0"] = "AkademikPersonel",
            ["TekSifre:RoleMap:Admin:0"] = "SdsYoneticisi",
        });

        builder.Services.AddTekSifre(builder.Configuration, o => o.OnRoleQuery = query =>
        {
            switch (query.Subject)
            {
                case "yonetici-1": query.Grant("Yönetici", " Komisyon üyesi ", "Yönetici", ""); break;
                case "kayitsiz-1": query.Deny(); break;
            }

            return Task.CompletedTask;
        });
        builder.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_time));
        builder.Services.PostConfigure<OpenIdConnectOptions>(TekSifreDefaults.OidcScheme, o =>
        {
            o.Configuration = _idp.Configuration;
            o.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(_idp.Configuration);
        });
        builder.Services.AddAuthorization();

        _app = builder.Build();
        _app.UseTekSifre();
        _app.MapTekSifreEndpoints();
        _app.MapGet("/api/notlar", () => "notlar").RequireAuthorization();
        _app.MapPost("/api/notlar", () => "kaydedildi").RequireAuthorization();
        _app.MapGet("/api/yonetim", () => "yonetim").RequireAuthorization(p => p.RequireRole("Admin"));
        _app.MapGet("/sayfa", () => "sayfa").RequireAuthorization();

        // Yalnızca test: TekSifre girişi yapılmış gibi yerel oturum çerezi yazar.
        _app.MapGet("/test/giris", async (HttpContext context, string sid) =>
        {
            var identity = new ClaimsIdentity(
                new[] { new Claim("sub", "kullanici-1"), new Claim("sid", sid), new Claim("name", "Test"), new Claim("teksifre_role", "AkademikPersonel") },
                TekSifreDefaults.CookieScheme, "name", "role");
            var properties = new AuthenticationProperties();
            properties.Items[TekSifreDefaults.LoginTimeKey] = _time.GetUtcNow().ToString("o", CultureInfo.InvariantCulture);
            await context.SignInAsync(TekSifreDefaults.CookieScheme, new ClaimsPrincipal(identity), properties);
        });

        // Karma giriş (kurum dışı kullanıcı): uygulamanın kendi parola girişi aynı çerez şemasına TekSifre bilgisi
        // (sub, sid) OLMADAN oturum yazar; çıkışı da yalnızca yerel çerezi siler.
        _app.MapGet("/test/yerel-giris", async (HttpContext context) =>
        {
            var identity = new ClaimsIdentity(
                new[] { new Claim("local_user_id", "42"), new Claim("name", "Kurum Dışı"), new Claim("role", "Basvuran") },
                TekSifreDefaults.CookieScheme, "name", "role");
            await context.SignInAsync(TekSifreDefaults.CookieScheme, new ClaimsPrincipal(identity));
        });
        _app.MapGet("/api/basvurular", () => "basvurular").RequireAuthorization(p => p.RequireRole("Basvuran"));
        // Uygulamanın, paketle aynı ön eki paylaşan kendi ucu.
        _app.MapPost("/api/auth/sifre-degistir", () => "degisti").RequireAuthorization();

        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _idp.Dispose();
    }

    private async Task<string> LoginAsync(string sid = "oturum-1")
    {
        var response = await _client.GetAsync($"/test/giris?sid={sid}");
        response.EnsureSuccessStatusCode();
        return response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(FakeIdp.ClientId + ".Oturum=", StringComparison.Ordinal)).Split(';')[0];
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? cookie, bool csrf = false)
    {
        var request = new HttpRequestMessage(method, url);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (csrf)
        {
            request.Headers.Add("X-Requested-With", "fetch");
        }

        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> BackChannelAsync(string token) =>
        _client.PostAsync("/api/auth/backchannel-logout", new FormUrlEncodedContent(new Dictionary<string, string> { ["logout_token"] = token }));

    private Task<HttpResponseMessage> RoleQueryAsync(string token) =>
        _client.PostAsync("/api/auth/roles", new FormUrlEncodedContent(new Dictionary<string, string> { ["role_query_token"] = token }));

    [Fact]
    public async Task Rol_sorgusu_uygulamanin_verdigi_rolleri_ya_da_erisim_yok_yanitini_doner()
    {
        var now = _time.GetUtcNow();

        var granted = await RoleQueryAsync(_idp.Sign(_idp.RoleQueryClaims(now, "yonetici-1"), RoleQueryTokenValidator.TokenType));
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        Assert.Equal("no-store", granted.Headers.CacheControl?.ToString());
        using var grantedJson = JsonDocument.Parse(await granted.Content.ReadAsStringAsync());
        Assert.True(grantedJson.RootElement.GetProperty("erisim").GetBoolean());
        Assert.Equal(new[] { "Yönetici", "Komisyon üyesi" }, grantedJson.RootElement.GetProperty("roller").EnumerateArray().Select(r => r.GetString()).ToArray());

        var denied = await RoleQueryAsync(_idp.Sign(_idp.RoleQueryClaims(now, "kayitsiz-1"), RoleQueryTokenValidator.TokenType));
        using var deniedJson = JsonDocument.Parse(await denied.Content.ReadAsStringAsync());
        Assert.False(deniedJson.RootElement.GetProperty("erisim").GetBoolean());
        Assert.Empty(deniedJson.RootElement.GetProperty("roller").EnumerateArray());

        // Uygulama karar vermediyse gövdesiz yanıt: TekSifre "bilinmiyor" sayar.
        var unknown = await RoleQueryAsync(_idp.Sign(_idp.RoleQueryClaims(now, "baska-1"), RoleQueryTokenValidator.TokenType));
        Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);
    }

    [Fact]
    public async Task Rol_sorgusu_yalnizca_TekSifrenin_bu_uygulama_icin_imzaladigi_rol_sorgusu_belirtecini_kabul_eder()
    {
        var now = _time.GetUtcNow();
        using var foreignKey = System.Security.Cryptography.RSA.Create(2048);
        Dictionary<string, object?> Claims(Action<Dictionary<string, object?>> change)
        {
            var claims = _idp.RoleQueryClaims(now, "yonetici-1");
            change(claims);
            return claims;
        }

        var rejected = new[]
        {
            _idp.Sign(_idp.RoleQueryClaims(now, "yonetici-1"), "JWT"),                              // ID token türü
            _idp.Sign(_idp.LogoutClaims(now, sub: "yonetici-1"), "logout+jwt"),                     // çıkış bildirimi
            _idp.Sign(Claims(c => c["aud"] = FakeIdp.ClientId), RoleQueryTokenValidator.TokenType),  // aud = client_id (ID token hedefi)
            _idp.Sign(Claims(c => c["aud"] = RoleQueryTokenValidator.AudiencePrefix + "baska-uygulama"), RoleQueryTokenValidator.TokenType),
            _idp.Sign(Claims(c => c["iss"] = "http://sahte"), RoleQueryTokenValidator.TokenType),
            _idp.Sign(Claims(c => c["exp"] = now.ToUnixTimeSeconds() - 600), RoleQueryTokenValidator.TokenType),
            _idp.Sign(Claims(c => c["sub"] = null), RoleQueryTokenValidator.TokenType),
            _idp.Sign(_idp.RoleQueryClaims(now, "yonetici-1"), RoleQueryTokenValidator.TokenType, foreignKey),
            "bozuk",
        };
        foreach (var token in rejected)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await RoleQueryAsync(token)).StatusCode);
        }

        // Tersi: rol sorgusu belirteci çıkış bildirimi olarak kullanılamaz.
        var asLogout = await BackChannelAsync(_idp.Sign(_idp.RoleQueryClaims(now, "yonetici-1"), RoleQueryTokenValidator.TokenType));
        Assert.Equal(HttpStatusCode.BadRequest, asLogout.StatusCode);
    }

    [Fact]
    public async Task Oturumsuz_API_istegi_401_sayfa_istegi_giris_ucuna_yonlendirilir()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/notlar", null)).StatusCode);

        var page = await SendAsync(HttpMethod.Get, "/sayfa?x=1", null);
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/api/auth/login?returnUrl=%2Fsayfa%3Fx%3D1", page.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Giris_ucu_PKCE_ile_TekSifreye_yonlendirir_ve_dis_donus_adresini_kabul_etmez()
    {
        var response = await SendAsync(HttpMethod.Get, "/api/auth/login?returnUrl=//kotu.site", null);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var location = response.Headers.Location!;
        Assert.StartsWith(FakeIdp.Issuer + "/connect/authorize?", location.ToString());
        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal(FakeIdp.ClientId, query["client_id"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("openid profile email roles kurum", query["scope"]);
        Assert.Equal("http://localhost/signin-oidc", query["redirect_uri"]);
    }

    [Fact]
    public async Task Me_ucu_oturumu_ve_rolleri_dondurur()
    {
        var anonymous = await SendAsync(HttpMethod.Get, "/api/auth/me", null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var cookie = await LoginAsync();
        var me = await SendAsync(HttpMethod.Get, "/api/auth/me", cookie);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var json = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        Assert.Equal("kullanici-1", json.RootElement.GetProperty("subject").GetString());
        Assert.Equal("AkademikPersonel", json.RootElement.GetProperty("roles")[0].GetString());
    }

    [Fact]
    public async Task Giris_tamamlanirken_TekSifre_rolleri_ayrilir_ve_yalnizca_uygulama_rolleri_yetki_verir()
    {
        // TekSifre'den dönen kimlik: uygulamada "BolumBaskani" adında bir rol olsa bile TekSifre'deki aynı adlı rol onu vermez.
        var identity = new ClaimsIdentity(
            new[] { new Claim("sub", "u1"), new Claim("role", "AkademikPersonel"), new Claim("role", "BolumBaskani"), new Claim("role", "SdsYoneticisi") },
            TekSifreDefaults.OidcScheme, "name", "role");
        var principal = new ClaimsPrincipal(identity);

        using var scope = _app.Services.CreateScope();
        var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var oidc = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<OpenIdConnectOptions>>().Get(TekSifreDefaults.OidcScheme);
        var scheme = new AuthenticationScheme(TekSifreDefaults.OidcScheme, null, typeof(OpenIdConnectHandler));
        var context = new TicketReceivedContext(httpContext, scheme, oidc, new AuthenticationTicket(principal, new AuthenticationProperties(), scheme.Name));

        await oidc.Events.TicketReceived(context);

        Assert.False(principal.IsInRole("BolumBaskani"));
        Assert.False(principal.IsInRole("AkademikPersonel"));
        Assert.True(principal.IsInRole("Instructor"));
        Assert.True(principal.IsInRole("Admin"));

        var user = principal.GetTekSifreUser()!;
        Assert.Equal(new[] { "AkademikPersonel", "BolumBaskani", "SdsYoneticisi" }, user.Roles);
        Assert.Equal(new[] { "Admin", "Instructor" }, user.AppRoles);
    }

    [Fact]
    public async Task Rol_gerektiren_API_yetkisiz_kullaniciya_403_doner()
    {
        var cookie = await LoginAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/api/yonetim", cookie)).StatusCode);
    }

    [Fact]
    public async Task Cerezle_yazma_istegi_CSRF_basligi_ister()
    {
        var cookie = await LoginAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, "/api/notlar", cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/api/notlar", cookie, csrf: true)).StatusCode);
    }

    [Fact]
    public async Task Paketle_ayni_on_eki_paylasan_uygulama_ucu_da_CSRF_basligi_ister()
    {
        var cookie = await LoginAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, "/api/auth/sifre-degistir", cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/api/auth/sifre-degistir", cookie, csrf: true)).StatusCode);
    }

    [Fact]
    public async Task Yerel_oturumun_cikisi_TekSifreye_yonlendirmez()
    {
        var giris = await _client.GetAsync("/test/yerel-giris");
        var cookie = giris.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(FakeIdp.ClientId + ".Oturum=", StringComparison.Ordinal)).Split(';')[0];

        var response = await SendAsync(HttpMethod.Post, "/api/auth/logout", cookie);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location!.ToString());
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(FakeIdp.ClientId + ".Oturum=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Back_channel_logout_oturumu_kapatir_ve_ayni_token_ikinci_kez_kabul_edilmez()
    {
        var cookie = await LoginAsync("oturum-1");
        var other = await LoginAsync("oturum-2");

        var token = _idp.Sign(_idp.LogoutClaims(_time.GetUtcNow(), sid: "oturum-1"));
        Assert.Equal(HttpStatusCode.OK, (await BackChannelAsync(token)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/notlar", cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/notlar", other)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await BackChannelAsync(token)).StatusCode);
    }

    [Fact]
    public async Task Gecersiz_logout_token_400_doner()
    {
        var claims = _idp.LogoutClaims(_time.GetUtcNow());
        claims["aud"] = "baska-uygulama";
        var response = await BackChannelAsync(_idp.Sign(claims));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_request", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Oturum_8_saat_sonra_kapanir()
    {
        var cookie = await LoginAsync();
        _time.Advance(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/notlar", cookie)).StatusCode);
    }

    [Fact]
    public async Task Cikis_ucu_oturumu_kapatip_TekSifre_cikisina_yonlendirir()
    {
        var cookie = await LoginAsync();
        var response = await SendAsync(HttpMethod.Post, "/api/auth/logout", cookie);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(FakeIdp.Issuer + "/connect/endsession", response.Headers.Location!.ToString());
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith(FakeIdp.ClientId + ".Oturum=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Yerel_parola_girisi_ayni_cerezle_calisir_ve_TekSifre_cikisindan_etkilenmez()
    {
        var response = await _client.GetAsync("/test/yerel-giris");
        response.EnsureSuccessStatusCode();
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(FakeIdp.ClientId + ".Oturum=", StringComparison.Ordinal)).Split(';')[0];

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/notlar", cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/basvurular", cookie)).StatusCode);

        // TekSifre rolü taşımadığı için TekSifre'den gelen role bağlı yetkiyi alamaz.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/api/yonetim", cookie)).StatusCode);

        // /me yalnızca TekSifre oturumlarını tanır: yerel kullanıcı için uygulama kendi ucunu yazar.
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/auth/me", cookie)).StatusCode);

        // Başka birinin TekSifre çıkışı yerel oturumu düşürmez.
        var token = _idp.Sign(_idp.LogoutClaims(_time.GetUtcNow(), sid: "oturum-1"));
        Assert.Equal(HttpStatusCode.OK, (await BackChannelAsync(token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/notlar", cookie)).StatusCode);

        // Mutlak oturum süresi yerel girişte de geçerlidir.
        _time.Advance(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/notlar", cookie)).StatusCode);
    }
}
