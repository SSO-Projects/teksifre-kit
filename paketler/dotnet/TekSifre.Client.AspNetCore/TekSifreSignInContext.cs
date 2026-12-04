using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace TekSifre.Client.AspNetCore;

/// <summary>
/// <see cref="TekSifreClientOptions.OnSignedIn"/> çağrısının bağlamı. Örnek (JIT kullanıcı):
/// <code>
/// o.OnSignedIn = async ctx =&gt;
/// {
///     var db = ctx.HttpContext.RequestServices.GetRequiredService&lt;AppDbContext&gt;();
///     var user = await db.Users.FirstOrDefaultAsync(u =&gt; u.ExternalSubject == ctx.User.Subject)
///                ?? /* personnel_no / email ile bul ve bağla, yoksa oluştur */;
///     ctx.AddClaim("local_user_id", user.Id.ToString());
/// };
/// </code>
/// </summary>
public sealed class TekSifreSignInContext
{
    private readonly ClaimsIdentity _identity;

    internal TekSifreSignInContext(HttpContext httpContext, ClaimsIdentity identity, TekSifreUser user)
    {
        HttpContext = httpContext;
        _identity = identity;
        User = user;
    }

    public HttpContext HttpContext { get; }

    /// <summary>TekSifre'den gelen kullanıcı bilgileri (<c>RoleMap</c> ile eşlenen uygulama rolleri dahil).</summary>
    public TekSifreUser User { get; }

    internal string? RejectReason { get; private set; }

    internal string RejectCode { get; private set; } = RejectCodes.Default;

    /// <summary>
    /// Oturum çerezine ek claim yazar (ör. yerel kullanıcı kimliği). Çerezde taşındığı için küçük tutun.
    /// Uygulama rolü vermek için <see cref="AddRole"/> kullanın.
    /// </summary>
    public void AddClaim(string type, string value) => _identity.AddClaim(new Claim(type, value));

    /// <summary>
    /// Kullanıcıya uygulama rolü verir (ör. uygulamanın kendi veritabanından okunan rol).
    /// <c>[Authorize(Roles = "...")]</c> ve <c>User.IsInRole</c> bu rolü görür.
    /// </summary>
    public void AddRole(string role)
    {
        if (!string.IsNullOrWhiteSpace(role) && !_identity.HasClaim(TekSifreClaims.Role, role))
        {
            _identity.AddClaim(new Claim(TekSifreClaims.Role, role));
        }
    }

    /// <summary>
    /// Girişi reddeder; kullanıcı <see cref="TekSifreClientOptions.ErrorPath"/> adresine
    /// <c>teksifre_hata=&lt;code&gt;</c> ile yönlendirilir. Gerekçe yalnızca günlüğe yazılır; sayfada gösterilecek
    /// iletiyi uygulama <paramref name="code"/> değerine göre seçer (ör. <c>yetki_yok</c>).
    /// </summary>
    /// <param name="code">Küçük harf, rakam ve alt çizgiden oluşur; başka karakter verilirse <c>reddedildi</c> kullanılır.</param>
    public void Reject(string reason, string code = RejectCodes.Default)
    {
        RejectReason = string.IsNullOrWhiteSpace(reason) ? RejectCodes.Default : reason;
        RejectCode = RejectCodes.Normalize(code);
    }
}
