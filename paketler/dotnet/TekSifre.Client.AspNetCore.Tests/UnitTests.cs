using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace TekSifre.Client.AspNetCore.Tests;

public sealed class LogoutTokenValidatorTests : IDisposable
{
    private readonly FakeIdp _idp = new();
    private readonly FakeTime _time = new(DateTimeOffset.UtcNow);
    private readonly LogoutTokenValidator _validator;

    public LogoutTokenValidatorTests()
    {
        var manager = new StaticConfigurationManager<OpenIdConnectConfiguration>(_idp.Configuration);
        _validator = new LogoutTokenValidator(() => manager, FakeIdp.ClientId, _time);
    }

    public void Dispose() => _idp.Dispose();

    private Task<LogoutTokenResult> Validate(Action<Dictionary<string, object?>>? change = null, string typ = "logout+jwt", RSA? key = null)
    {
        var claims = _idp.LogoutClaims(_time.GetUtcNow());
        change?.Invoke(claims);
        return _validator.ValidateAsync(_idp.Sign(claims, typ, key), CancellationToken.None);
    }

    [Fact]
    public async Task Gecerli_token_kabul_edilir()
    {
        var result = await Validate();
        Assert.True(result.IsValid, result.Error);
        Assert.Equal("oturum-1", result.SessionId);
        Assert.Equal("kullanici-1", result.Subject);
        Assert.False(string.IsNullOrEmpty(result.TokenId));
    }

    [Theory]
    [InlineData("jti")]
    [InlineData("events")]
    [InlineData("iat")]
    public async Task Zorunlu_alan_yoksa_reddedilir(string claim)
    {
        Assert.False((await Validate(c => c[claim] = null)).IsValid);
    }

    [Fact]
    public async Task Sid_ve_sub_ikisi_de_yoksa_reddedilir()
    {
        Assert.False((await Validate(c => { c["sid"] = null; c["sub"] = null; })).IsValid);
    }

    [Fact]
    public async Task Nonce_iceren_token_reddedilir()
    {
        Assert.False((await Validate(c => c["nonce"] = "n")).IsValid);
    }

    [Fact]
    public async Task Baska_istemciye_veya_baska_saglayiciya_ait_token_reddedilir()
    {
        Assert.Equal("aud bu istemci değil", (await Validate(c => c["aud"] = "baska-uygulama")).Error);
        Assert.Equal("iss beklenen TekSifre adresi değil", (await Validate(c => c["iss"] = "http://sahte")).Error);
    }

    [Fact]
    public async Task Suresi_dolmus_token_reddedilir()
    {
        var result = await Validate(c => c["exp"] = _time.GetUtcNow().AddMinutes(-10).ToUnixTimeSeconds());
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Baska_anahtarla_imzali_token_reddedilir()
    {
        using var other = RSA.Create(2048);
        Assert.False((await Validate(key: other)).IsValid);
    }

    [Fact]
    public async Task Id_token_logout_token_yerine_kullanilamaz()
    {
        Assert.False((await Validate(typ: "at+jwt")).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bu-bir-jwt-degil")]
    public async Task Bicimsiz_girdi_reddedilir(string? token)
    {
        Assert.False((await _validator.ValidateAsync(token, CancellationToken.None)).IsValid);
    }
}

public sealed class SessionStoreTests
{
    private readonly FakeTime _time = new(DateTimeOffset.UtcNow);
    private readonly MemoryTekSifreSessionStore _store;

    public SessionStoreTests() =>
        _store = new MemoryTekSifreSessionStore(Options.Create(new TekSifreClientOptions { ClientId = "x" }), _time);

    [Fact]
    public async Task Kapatilan_sid_reddedilir_digerleri_etkilenmez()
    {
        await _store.RevokeSessionAsync("s1", default);
        Assert.True(await _store.IsRevokedAsync("s1", "u1", _time.GetUtcNow(), default));
        Assert.False(await _store.IsRevokedAsync("s2", "u1", _time.GetUtcNow(), default));
    }

    [Fact]
    public async Task Kullanici_duzeyinde_iptal_yalnizca_onceki_oturumlari_kapsar()
    {
        var before = _time.GetUtcNow();
        _time.Advance(TimeSpan.FromMinutes(1));
        await _store.RevokeSubjectAsync("u1", _time.GetUtcNow(), default);
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.True(await _store.IsRevokedAsync(null, "u1", before, default));
        Assert.False(await _store.IsRevokedAsync(null, "u1", _time.GetUtcNow(), default));
    }

    [Fact]
    public async Task Ayni_jti_ikinci_kez_kabul_edilmez()
    {
        Assert.True(await _store.TryRegisterTokenIdAsync("j1", _time.GetUtcNow().AddMinutes(2), default));
        Assert.False(await _store.TryRegisterTokenIdAsync("j1", _time.GetUtcNow().AddMinutes(2), default));
    }
}

public sealed class HelperTests
{
    [Fact]
    public void Rol_esleme_herhangi_bir_rol_yeterli_ve_cok_rollu_kullanici_birden_fazla_uygulama_rolu_alir()
    {
        var map = new Dictionary<string, string[]>
        {
            ["Instructor"] = new[] { "AkademikPersonel" },
            ["Admin"] = new[] { "SdsYoneticisi", "BolumBaskani" },
            ["Rapor"] = new[] { "IdariPersonel" },
        };

        Assert.Equal(new[] { "Admin", "Instructor" }, RoleMapper.Map(new[] { "AkademikPersonel", "BolumBaskani" }, map));
        Assert.Equal(new[] { "Instructor" }, RoleMapper.Map(new[] { "AkademikPersonel" }, map));
        Assert.Empty(RoleMapper.Map(new[] { "Ogrenci" }, map));
    }

    [Fact]
    public void TekSifre_rolleri_role_claiminden_ayrilir()
    {
        var identity = new ClaimsIdentity(
            new[] { new Claim("sub", "u1"), new Claim("role", "AkademikPersonel"), new Claim("role", "BolumBaskani"), new Claim("role", "BolumBaskani") },
            "test", "name", "role");

        Assert.Equal(new[] { "AkademikPersonel", "BolumBaskani" }, RoleClaims.MoveToTekSifreRoles(identity));
        Assert.Empty(identity.FindAll("role"));
        Assert.Equal(new[] { "AkademikPersonel", "BolumBaskani" }, identity.FindAll("teksifre_role").Select(c => c.Value));
    }

    [Theory]
    [InlineData("yetki_yok", "yetki_yok")]
    [InlineData("Yetki Yok", "reddedildi")]
    [InlineData("a&b=c", "reddedildi")]
    [InlineData("", "reddedildi")]
    public void Ret_kodu_dar_tutulur(string input, string expected)
    {
        Assert.Equal(expected, RejectCodes.Normalize(input));
    }

    [Theory]
    [InlineData("/dersler?id=3", "/dersler?id=3")]
    [InlineData("//kotu.site", "/")]
    [InlineData("/\\kotu.site", "/")]
    [InlineData("https://kotu.site", "/")]
    [InlineData(null, "/")]
    public void Donus_adresi_yalnizca_bu_sitede_olabilir(string? input, string expected)
    {
        Assert.Equal(expected, LocalUrl.Safe(input, "/"));
    }

    [Fact]
    public void Kullanici_bilgileri_claimlerden_okunur_unvan_rol_degildir()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[]
            {
                new Claim("sub", "u1"), new Claim("name", "Hakan Arslan"), new Claim("title", "Prof. Dr."),
                new Claim("teksifre_role", "AkademikPersonel"), new Claim("teksifre_role", "BolumBaskani"),
                new Claim("role", "Admin"),
                new Claim("department", "Bilgisayar Mühendisliği"),
            },
            "test", "name", "role"));

        var user = principal.GetTekSifreUser()!;
        Assert.Equal("Prof. Dr. Hakan Arslan", user.DisplayName);
        Assert.Equal(new[] { "AkademikPersonel", "BolumBaskani" }, user.Roles);
        Assert.Equal(new[] { "Admin" }, user.AppRoles);
        Assert.True(principal.IsInRole("Admin"));
        Assert.False(principal.IsInRole("BolumBaskani"));
        Assert.Equal("Bilgisayar Mühendisliği", user.Department);
    }
}

public sealed class TekSifreUserTests
{
    private static ClaimsPrincipal Principal(params Claim[] extra) =>
        new(new ClaimsIdentity(new[] { new Claim("sub", "kullanici-1") }.Concat(extra), "test", "name", "role"));

    [Fact]
    public void EmailVerified_yalnizca_claim_true_iken_dogrudur()
    {
        Assert.True(TekSifreUser.FromPrincipal(Principal(new Claim("email_verified", "true", ClaimValueTypes.Boolean)))!.EmailVerified);
        Assert.False(TekSifreUser.FromPrincipal(Principal(new Claim("email_verified", "false", ClaimValueTypes.Boolean)))!.EmailVerified);
        Assert.False(TekSifreUser.FromPrincipal(Principal())!.EmailVerified);
    }
}
