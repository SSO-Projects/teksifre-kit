using System.Security.Claims;

namespace TekSifre.Client.AspNetCore;

/// <summary>TekSifre'nin gönderdiği claim adları.</summary>
public static class TekSifreClaims
{
    public const string Subject = "sub";
    public const string SessionId = "sid";
    public const string Name = "name";
    public const string GivenName = "given_name";
    public const string FamilyName = "family_name";
    public const string PreferredUserName = "preferred_username";
    public const string Email = "email";
    public const string EmailVerified = "email_verified";
    public const string Role = "role";
    public const string UserType = "user_type";
    public const string Title = "title";
    public const string StudentNo = "student_no";
    public const string PersonnelNo = "personnel_no";
    public const string Department = "department";

    /// <summary>
    /// Oturum çerezinde TekSifre rollerinin taşındığı claim. Giriş tamamlanırken TekSifre'nin gönderdiği <c>role</c>
    /// değerleri bu ada taşınır; çerezdeki <c>role</c> claim'i yalnızca uygulamanın verdiği rolleri taşır.
    /// </summary>
    public const string TekSifreRole = "teksifre_role";
}

/// <summary>TekSifre'nin yerleşik rolleri. Kuruma özgü roller (ör. <c>BolumBaskani</c>) panelden eklenir.</summary>
public static class TekSifreRoles
{
    public const string Ogrenci = "Ogrenci";
    public const string AkademikPersonel = "AkademikPersonel";
    public const string IdariPersonel = "IdariPersonel";
    public const string SistemYoneticisi = "SistemYoneticisi";
}

/// <summary>Oturum açmış kullanıcının TekSifre bilgileri.</summary>
/// <param name="Roles">TekSifre rolleri (birden fazla olabilir). Yetki denetimlerinde (<c>IsInRole</c>) görünmezler.</param>
/// <param name="AppRoles">Uygulama rolleri: <see cref="TekSifreClientOptions.RoleMap"/> ile türetilenler ve uygulamanın girişte eklediği roller.</param>
/// <param name="Title">Unvan (ör. "Prof. Dr."). Rol değildir, yetki için kullanılmaz.</param>
/// <param name="Department">Bölümün ADI (ör. "Bilgisayar Mühendisliği"), kodu değil.</param>
public sealed record TekSifreUser(
    string Subject,
    string? SessionId,
    string? Name,
    string? GivenName,
    string? FamilyName,
    string? UserName,
    string? Email,
    string? Title,
    string? UserType,
    string? StudentNo,
    string? PersonnelNo,
    string? Department,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> AppRoles)
{
    /// <summary>
    /// TekSifre e-posta adresini doğrulanmış sayıyor mu (<c>email_verified</c>)? Yerel bir kaydı e-postayla eşleştirmeden
    /// önce buna bakın: doğrulanmamış adresle eşleştirme hesap ele geçirmeye açıktır.
    /// </summary>
    public bool EmailVerified { get; init; }

    /// <summary>Ekranda gösterilecek ad: unvan + ad soyad.</summary>
    public string DisplayName => string.Join(' ', new[] { Title, Name ?? UserName ?? Subject }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public bool HasRole(string role) => Roles.Contains(role, StringComparer.Ordinal);

    public bool HasAppRole(string role) => AppRoles.Contains(role, StringComparer.Ordinal);

    public static TekSifreUser? FromPrincipal(ClaimsPrincipal? principal)
    {
        var sub = principal?.FindFirst(TekSifreClaims.Subject)?.Value;
        if (principal?.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(sub))
        {
            return null;
        }

        var roles = Values(principal, TekSifreClaims.TekSifreRole);
        var appRoles = Values(principal, TekSifreClaims.Role);

        return new TekSifreUser(
            sub,
            Value(principal, TekSifreClaims.SessionId),
            Value(principal, TekSifreClaims.Name),
            Value(principal, TekSifreClaims.GivenName),
            Value(principal, TekSifreClaims.FamilyName),
            Value(principal, TekSifreClaims.PreferredUserName),
            Value(principal, TekSifreClaims.Email),
            Value(principal, TekSifreClaims.Title),
            Value(principal, TekSifreClaims.UserType),
            Value(principal, TekSifreClaims.StudentNo),
            Value(principal, TekSifreClaims.PersonnelNo),
            Value(principal, TekSifreClaims.Department),
            roles,
            appRoles)
        {
            EmailVerified = string.Equals(Value(principal, TekSifreClaims.EmailVerified), "true", StringComparison.OrdinalIgnoreCase),
        };
    }

    private static string? Value(ClaimsPrincipal principal, string type)
    {
        var value = principal.FindFirst(type)?.Value;
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static string[] Values(ClaimsPrincipal principal, string type) =>
        principal.FindAll(type).Select(c => c.Value).Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
}

public static class TekSifreClaimsPrincipalExtensions
{
    /// <summary>Oturum açmış kullanıcının TekSifre bilgileri; oturum yoksa <c>null</c>.</summary>
    public static TekSifreUser? GetTekSifreUser(this ClaimsPrincipal principal) => TekSifreUser.FromPrincipal(principal);

    /// <summary>Kullanıcının değişmeyen TekSifre kimliği (<c>sub</c>). Yerel kullanıcıyı bununla eşleştirin.</summary>
    public static string? GetTekSifreSubject(this ClaimsPrincipal principal) => principal.FindFirst(TekSifreClaims.Subject)?.Value;
}
