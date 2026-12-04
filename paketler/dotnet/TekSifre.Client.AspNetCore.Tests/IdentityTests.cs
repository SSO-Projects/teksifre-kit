using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace TekSifre.Client.AspNetCore.Tests;

public sealed class TestDb : IdentityDbContext<IdentityUser>
{
    public TestDb(DbContextOptions<TestDb> options) : base(options)
    {
    }
}

/// <summary>
/// Identity modu: uygulamanın ASP.NET Identity kurulumu yerinde kalır, TekSifre dış giriş sağlayıcısıdır.
/// TekSifre dönüşü, OIDC ara katmanının yazdığı geçici (dış giriş) çerezi taklit edilerek sınanır.
/// </summary>
public sealed class IdentityTests : IAsyncLifetime
{
    private readonly FakeIdp _idp = new();
    private readonly FakeTime _time = new(DateTimeOffset.UtcNow);
    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);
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
            ["TekSifre:ErrorPath"] = "/yetki-yok",
        });

        var dbName = Guid.NewGuid().ToString("N");
        builder.Services.AddDbContext<TestDb>(o => o.UseInMemoryDatabase(dbName));
        builder.Services.AddIdentity<IdentityUser, IdentityRole>().AddEntityFrameworkStores<TestDb>();

        // Uygulamanın eşlemesi: bağlıysa o kullanıcı; değilse numarayla önceden eklenmiş kullanıcı; öğrenci ilk girişte oluşur.
        builder.Services.AddTekSifreIdentity<IdentityUser>(builder.Configuration, async ctx =>
        {
            var t = ctx.TekSifre;
            var number = t.StudentNo ?? t.PersonnelNo;
            var user = ctx.LinkedUser ?? (number is null ? null : await ctx.Users.FindByNameAsync(number));
            if (ctx.HttpContext.Request.Query.ContainsKey("baglantiyiYokSay") && number is not null)
            {
                user = await ctx.Users.FindByNameAsync(number); // hatalı yazılmış bir eşleme: bağlı kullanıcıyı görmezden gelir
            }

            if (user is null && t.HasRole(TekSifreRoles.Ogrenci) && number is not null)
            {
                user = new IdentityUser { UserName = number };
                await ctx.Users.CreateAsync(user);
                await ctx.Users.AddToRoleAsync(user, "Ogrenci");
            }

            if (user is null)
            {
                ctx.Reject("uygulamada kaydı yok", "yetki_yok");
            }

            return user;
        });

        builder.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_time));
        builder.Services.PostConfigure<OpenIdConnectOptions>(TekSifreDefaults.OidcScheme, o =>
        {
            o.Configuration = _idp.Configuration;
            o.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(_idp.Configuration);
        });
        builder.Services.AddAuthorization();

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapTekSifreIdentityEndpoints<IdentityUser>();
        _app.MapGet("/panel", (ClaimsPrincipal user) => user.Identity!.Name).RequireAuthorization();
        _app.MapGet("/mufredat", () => "mufredat").RequireAuthorization(p => p.RequireRole("BolumBaskani"));

        // Yalnızca test: TekSifre'den dönülmüş gibi geçici dış giriş çerezi yazar (OIDC ara katmanının yaptığı iş).
        _app.MapGet("/test/teksifre-donusu", async (HttpContext context, string sub, string sid, string? ogrenciNo, string? sicilNo, string? rol) =>
        {
            var claims = new List<Claim> { new("sub", sub), new("sid", sid), new("name", "Test Kullanıcı") };
            if (ogrenciNo is not null) claims.Add(new Claim("student_no", ogrenciNo));
            if (sicilNo is not null) claims.Add(new Claim("personnel_no", sicilNo));
            claims.AddRange((rol ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(r => new Claim("teksifre_role", r)));

            var properties = new AuthenticationProperties();
            properties.StoreTokens(new[] { new AuthenticationToken { Name = "id_token", Value = "kimlik-tokeni" } });
            await context.SignInAsync(IdentityConstants.ExternalScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, TekSifreDefaults.OidcScheme, "name", "role")), properties);
        });

        // Yalnızca test: parolayla (TekSifre'siz) girmiş yerel kullanıcı, ör. kurum dışı hesap.
        _app.MapGet("/test/parola-girisi", async (string ad, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn) =>
        {
            var user = new IdentityUser { UserName = ad };
            await users.CreateAsync(user);
            await signIn.SignInAsync(user, isPersistent: false);
        });

        await _app.StartAsync();
        using (var scope = _app.Services.CreateScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var role in new[] { "Ogrenci", "KomisyonUyesi", "BolumBaskani" })
            {
                await roles.CreateAsync(new IdentityRole(role));
            }
        }

        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _idp.Dispose();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        if (_cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(c => c.Key + "=" + c.Value)));
        }

        var response = await _client.SendAsync(request);
        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var pair in setCookies.Select(c => c.Split(';')[0]))
            {
                var index = pair.IndexOf('=');
                var (name, value) = (pair[..index], pair[(index + 1)..]);
                if (value.Length == 0) _cookies.Remove(name);
                else _cookies[name] = value;
            }
        }

        return response;
    }

    private Task<HttpResponseMessage> GetAsync(string url) => SendAsync(HttpMethod.Get, url);

    /// <summary>TekSifre dönüşü + /auth/complete. Dönen yanıt /complete'in yanıtıdır.</summary>
    private async Task<HttpResponseMessage> TekSifreGirisiAsync(string sub, string query, string sid = "oturum-1")
    {
        (await GetAsync($"/test/teksifre-donusu?sub={sub}&sid={sid}&{query}")).EnsureSuccessStatusCode();
        return await GetAsync("/auth/complete?returnUrl=%2Fpanel");
    }

    private async Task<IdentityUser> KullaniciEkleAsync(string userName, string? role = null, bool locked = false)
    {
        using var scope = _app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var user = new IdentityUser { UserName = userName };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        if (role is not null) await users.AddToRoleAsync(user, role);
        if (locked) await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(10));
        return user;
    }

    private async Task<JsonElement> MeAsync()
    {
        var me = await GetAsync("/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var json = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }

    [Fact]
    public async Task Giris_ucu_TekSifreye_gonderir_ve_varsayilan_semalar_Identityde_kalir()
    {
        var login = await GetAsync("/auth/login?returnUrl=/panel");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.StartsWith(FakeIdp.Issuer + "/connect/authorize?", login.Headers.Location!.ToString());

        // Korunan sayfa Identity'nin kendi giriş yoluna yönlendirir (paket varsayılan şemaları değiştirmez).
        _cookies.Clear();
        var page = await GetAsync("/panel");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith("/Account/Login", page.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Ogrenci_ilk_giriste_olusur_baglanir_ve_sonraki_giriste_ayni_kullanici_gelir()
    {
        var first = await TekSifreGirisiAsync("sub-ogr", "ogrenciNo=231101001&rol=Ogrenci");
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/panel", first.Headers.Location!.OriginalString);
        Assert.DoesNotContain(_cookies.Keys, k => k.Contains("External", StringComparison.Ordinal));

        Assert.Equal("231101001", await (await GetAsync("/panel")).Content.ReadAsStringAsync());
        var me = await MeAsync();
        Assert.Equal("sub-ogr", me.GetProperty("subject").GetString());
        Assert.Equal("Ogrenci", me.GetProperty("roles")[0].GetString());

        // İkinci giriş: numara claim'i olmasa da sub bağlantısıyla aynı kullanıcı bulunur, yenisi oluşmaz.
        _cookies.Clear();
        Assert.Equal("/panel", (await TekSifreGirisiAsync("sub-ogr", "rol=Ogrenci")).Headers.Location!.OriginalString);
        using var scope = _app.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<TestDb>().Users.CountAsync());
    }

    [Fact]
    public async Task Onceden_eklenen_personel_sicil_no_ile_baglanir_ve_rolunu_uygulamadan_alir()
    {
        await KullaniciEkleAsync("10001", "KomisyonUyesi");
        Assert.Equal("/panel", (await TekSifreGirisiAsync("sub-uye", "sicilNo=10001&rol=AkademikPersonel")).Headers.Location!.OriginalString);

        var me = await MeAsync();
        Assert.Equal(new[] { "KomisyonUyesi" }, me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToArray());
    }

    [Fact]
    public async Task Kaydi_olmayan_personel_reddedilir_ve_oturum_acilmaz()
    {
        var response = await TekSifreGirisiAsync("sub-yok", "sicilNo=99999&rol=AkademikPersonel");
        Assert.Equal("/yetki-yok?teksifre_hata=yetki_yok", response.Headers.Location!.OriginalString);
        Assert.Empty(_cookies);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task TekSifredeki_ayni_adli_rol_uygulamada_yetki_vermez()
    {
        // TekSifre'de BolumBaskani olan kişi uygulamada yalnızca komisyon üyesi: müfredat sayfasına giremez.
        await KullaniciEkleAsync("10002", "KomisyonUyesi");
        await TekSifreGirisiAsync("sub-baskan", "sicilNo=10002&rol=AkademikPersonel,BolumBaskani,SistemYoneticisi");

        Assert.Equal(HttpStatusCode.OK, (await GetAsync("/panel")).StatusCode);
        var denied = await GetAsync("/mufredat");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", denied.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Kilitli_hesap_TekSifre_ile_de_giremez()
    {
        await KullaniciEkleAsync("10003", "KomisyonUyesi", locked: true);
        var response = await TekSifreGirisiAsync("sub-kilitli", "sicilNo=10003&rol=AkademikPersonel");
        Assert.Equal("/yetki-yok?teksifre_hata=hesap_kapali", response.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Bagli_TekSifre_hesabi_baska_yerel_kullaniciya_tasinamaz()
    {
        await KullaniciEkleAsync("10004");
        await KullaniciEkleAsync("10005");
        Assert.Equal("/panel", (await TekSifreGirisiAsync("sub-a", "sicilNo=10004&rol=AkademikPersonel")).Headers.Location!.OriginalString);
        _cookies.Clear();

        // Bağlantı numaradan önce gelir: sicil no claim'i değişse de sub-a yine 10004'tür.
        await TekSifreGirisiAsync("sub-a", "sicilNo=10005&rol=AkademikPersonel");
        Assert.Equal("10004", await (await GetAsync("/panel")).Content.ReadAsStringAsync());
        _cookies.Clear();

        // Eşleme bağlı kullanıcı yerine başkasını döndürürse giriş reddedilir.
        (await GetAsync("/test/teksifre-donusu?sub=sub-a&sid=s&sicilNo=10005&rol=AkademikPersonel")).EnsureSuccessStatusCode();
        var response = await GetAsync("/auth/complete?returnUrl=%2Fpanel&baglantiyiYokSay=1");
        Assert.Equal("/yetki-yok?teksifre_hata=hesap_cakismasi", response.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Back_channel_logout_Identity_oturumunu_hemen_kapatir_damga_yenilemesinden_sonra_da()
    {
        await TekSifreGirisiAsync("sub-1", "ogrenciNo=231101002&rol=Ogrenci", sid: "oturum-9");

        // Identity 30 dakikada bir kullanıcıyı yeniden doğrular ve kimliği baştan üretir; TekSifre oturum bilgisi kaybolmamalı.
        _time.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync("/panel")).StatusCode);
        Assert.Equal("sub-1", (await MeAsync()).GetProperty("subject").GetString());

        var token = _idp.Sign(_idp.LogoutClaims(_time.GetUtcNow(), sid: "oturum-9", sub: "sub-1"));
        var backChannel = await _client.PostAsync("/auth/backchannel-logout", new FormUrlEncodedContent(new Dictionary<string, string> { ["logout_token"] = token }));
        Assert.Equal(HttpStatusCode.OK, backChannel.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task TekSifre_oturumu_8_saat_sonra_kapanir()
    {
        await TekSifreGirisiAsync("sub-2", "ogrenciNo=231101003&rol=Ogrenci");
        _time.Advance(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Cikis_TekSifreden_de_cikarir_parolayla_giren_yalnizca_yerelden_cikar()
    {
        await TekSifreGirisiAsync("sub-3", "ogrenciNo=231101004&rol=Ogrenci");
        var logout = await SendAsync(HttpMethod.Post, "/auth/logout");
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.StartsWith(FakeIdp.Issuer + "/connect/endsession", logout.Headers.Location!.ToString());
        Assert.Contains("id_token_hint=kimlik-tokeni", logout.Headers.Location!.Query);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/auth/me")).StatusCode);

        _cookies.Clear();
        (await GetAsync("/test/parola-girisi?ad=isyeri1")).EnsureSuccessStatusCode();
        Assert.False((await MeAsync()).GetProperty("viaTekSifre").GetBoolean());
        var local = await SendAsync(HttpMethod.Post, "/auth/logout");
        Assert.Equal("/", local.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Dis_giris_cerezi_olmadan_complete_oturum_acmaz()
    {
        var response = await GetAsync("/auth/complete?returnUrl=%2Fpanel");
        Assert.Equal("/yetki-yok?teksifre_hata=dogrulanamadi", response.Headers.Location!.OriginalString);
        Assert.Empty(_cookies);
    }
}
