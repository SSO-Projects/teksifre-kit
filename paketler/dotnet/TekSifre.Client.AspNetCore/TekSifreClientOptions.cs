namespace TekSifre.Client.AspNetCore;

/// <summary>
/// TekSifre bağlantı ayarları. <c>appsettings.json</c> içindeki <c>TekSifre</c> bölümünden ya da ortam
/// değişkenlerinden (<c>TekSifre__ClientSecret</c> gibi) okunur; kodda <c>AddTekSifre(..., o =&gt; ...)</c> ile de verilebilir.
/// </summary>
public sealed class TekSifreClientOptions
{
    public const string SectionName = "TekSifre";

    /// <summary>TekSifre adresi (issuer). Sonda <c>/</c> olmaz. http yalnızca localhost için kabul edilir.</summary>
    public string Authority { get; set; } = "http://localhost:5000";

    /// <summary>TekSifre yönetim panelinde kayıtlı istemci kimliği (ör. <c>selcuk-sds</c>).</summary>
    public string ClientId { get; set; } = "";

    /// <summary>Gizli istemci sırrı. Kaynak koda / ayar dosyasına yazılmaz: user-secrets veya ortam değişkeni.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>İstenecek kapsamlar (boşlukla ayrılmış).</summary>
    public string Scope { get; set; } = "openid profile email roles kurum";

    /// <summary>Uygulamanın oturum çerezinin adı. Boşsa <c>{ClientId}.Oturum</c>.</summary>
    public string? CookieName { get; set; }

    /// <summary>
    /// Yerel oturumun mutlak ömrü. TekSifre oturumuyla aynı: 8 saat. Identity modunda TekSifre ile açılan oturumlar
    /// için üst sınırdır; uygulamanın kendi çerez süresi (ör. 30 dk, her istekte uzayan) ayrıca geçerlidir.
    /// </summary>
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromHours(8);

    /// <summary>
    /// Giriş / çıkış / me / back-channel uçlarının ön eki. Ör. <c>/api/auth</c> verilirse:
    /// <c>GET /api/auth/login</c>, <c>POST /api/auth/logout</c>, <c>GET /api/auth/me</c>, <c>POST /api/auth/backchannel-logout</c>.
    /// </summary>
    public string EndpointPrefix { get; set; } = "/auth";

    /// <summary>
    /// Bu ön ekle başlayan istekler API sayılır: girişe yönlendirilmez, 401 / 403 döner ve (açıksa) CSRF başlığı aranır.
    /// Boş bırakılırsa hiçbir yol API sayılmaz.
    /// </summary>
    public string? ApiPathPrefix { get; set; } = "/api";

    public string CallbackPath { get; set; } = "/signin-oidc";

    public string SignedOutCallbackPath { get; set; } = "/signout-callback-oidc";

    /// <summary>Çıkış tamamlanınca dönülecek yerel adres.</summary>
    public string AfterLogoutPath { get; set; } = "/";

    /// <summary>
    /// Giriş tamamlanamazsa (ör. kullanıcı onay vermedi, uygulama reddetti) yönlendirilecek yerel adres.
    /// Sorgu dizgisine <c>teksifre_hata=&lt;kod&gt;</c> eklenir.
    /// </summary>
    public string ErrorPath { get; set; } = "/";

    /// <summary>
    /// Oturum çereziyle yapılan API yazma isteklerinde (POST/PUT/PATCH/DELETE) <see cref="CsrfHeaderName"/> başlığı
    /// zorunlu olsun mu? Özel başlık, başka siteden gelen sahte isteklerin (CSRF) önünü keser.
    /// </summary>
    public bool RequireCsrfHeader { get; set; } = true;

    public string CsrfHeaderName { get; set; } = "X-Requested-With";

    /// <summary>
    /// Uygulama rolü → bu rolü veren TekSifre rolleri. Kullanıcı listedeki rollerden HERHANGİ birine sahipse
    /// uygulama rolünü alır. Ör. <c>"Instructor": ["AkademikPersonel"]</c>, <c>"Admin": ["SdsYoneticisi"]</c>.
    /// Uygulama rolleri <c>role</c> claim'i olarak eklenir: <c>[Authorize(Roles = "Admin")]</c> çalışır.
    /// TekSifre rollerinin kendisi yetki denetimlerinde görünmez (bkz. <see cref="TekSifreClaims.TekSifreRole"/>).
    /// Identity modunda (<c>AddTekSifreIdentity</c>) kullanılmaz: roller uygulamanın kendi tablosundan gelir.
    /// </summary>
    public Dictionary<string, string[]> RoleMap { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Giriş tamamlanırken (çerez yazılmadan hemen önce) çağrılır. Yerel kullanıcıyı <c>sub</c> ile bulup
    /// oluşturmak (JIT), yerel kimliği claim olarak eklemek, uygulama rolü vermek veya girişi reddetmek için kullanılır.
    /// Identity modunda kullanılmaz; yerine <c>AddTekSifreIdentity</c>'ye verilen işlev çalışır.
    /// </summary>
    public Func<TekSifreSignInContext, Task>? OnSignedIn { get; set; }

    /// <summary>
    /// TekSifre ana ekranı kullanıcının bu uygulamadaki rolünü sorduğunda çağrılır (<c>POST {prefix}/roles</c>;
    /// TekSifre kaydındaki "rol sorgu adresi" bu adrestir). Yerel kullanıcı <see cref="TekSifreRoleQueryContext.Subject"/>
    /// ile bulunur; kaydı varsa <c>Grant("Yönetici")</c>, yoksa <c>Deny()</c> çağrılır. Atanmazsa uç 404 döner ve
    /// TekSifre kartı rol bilgisi olmadan gösterir. Yalnızca gösterim içindir: yetki denetimi uygulamada kalır.
    /// Her iki modda (paketin kendi oturumu ve Identity) çalışır.
    /// </summary>
    public Func<TekSifreRoleQueryContext, Task>? OnRoleQuery { get; set; }

    internal string EffectiveCookieName => string.IsNullOrWhiteSpace(CookieName) ? $"{ClientId}.Oturum" : CookieName!;

    internal string NormalizedAuthority => (Authority ?? "").Trim().TrimEnd('/');

    internal string NormalizedPrefix => "/" + (EndpointPrefix ?? "").Trim().Trim('/');

    internal bool IsLoopbackHttpAuthority =>
        Uri.TryCreate(NormalizedAuthority, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
}
