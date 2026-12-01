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

    /// <summary>TekSifre'den gelen kullanıcı bilgileri (uygulama rolleri eşlenmiş olarak).</summary>
    public TekSifreUser User { get; }

    internal string? RejectReason { get; private set; }

    /// <summary>Oturum çerezine ek claim yazar (ör. yerel kullanıcı kimliği). Çerezde taşındığı için küçük tutun.</summary>
    public void AddClaim(string type, string value) => _identity.AddClaim(new Claim(type, value));

    /// <summary>
    /// Girişi reddeder; kullanıcı <see cref="TekSifreClientOptions.ErrorPath"/> adresine
    /// <c>teksifre_hata=reddedildi</c> ile yönlendirilir. Gerekçe yalnızca günlüğe yazılır.
    /// </summary>
    public void Reject(string reason) => RejectReason = string.IsNullOrWhiteSpace(reason) ? "reddedildi" : reason;
}
