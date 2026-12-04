using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;

namespace TekSifre.Client.AspNetCore;

/// <summary>
/// Dışarıdan gelen metni (dönüş adresindeki <c>error</c>, logout_token hatası ...) günlüğe yazmadan önce temizler:
/// satır sonu içeren bir değer günlükte sahte satır üretebilir (log enjeksiyonu, CWE-117).
/// </summary>
internal static class LogText
{
    public static string Clean(string? value, int maxLength = 300)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        var builder = new StringBuilder(Math.Min(value.Length, maxLength) + 1);
        foreach (var c in value)
        {
            if (builder.Length >= maxLength)
            {
                builder.Append('…');
                break;
            }

            builder.Append(char.IsControl(c) || c == (char)0x2028 || c == (char)0x2029 ? ' ' : c);
        }

        return builder.ToString();
    }
}

/// <summary>
/// UserInfo yanıtındaki bir claim'i kimliğe ekler; ID token'dan aynı değer geldiyse ikinci kez eklemez.
/// Hazır <c>MapUniqueJsonKey</c> dizi (<c>role</c>) ve mantıksal (<c>email_verified</c>) değerlerde doğru çalışmaz.
/// </summary>
internal sealed class UniqueJsonClaimAction : ClaimAction
{
    public UniqueJsonClaimAction(string claimType) : base(claimType, ClaimValueTypes.String)
    {
    }

    public override void Run(JsonElement userData, ClaimsIdentity identity, string issuer)
    {
        if (userData.ValueKind != JsonValueKind.Object || !userData.TryGetProperty(ClaimType, out var value))
        {
            return;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                Add(identity, item, issuer);
            }
        }
        else
        {
            Add(identity, value, issuer);
        }
    }

    private void Add(ClaimsIdentity identity, JsonElement item, string issuer)
    {
        var (text, valueType) = item.ValueKind switch
        {
            JsonValueKind.String => (item.GetString(), ClaimValueTypes.String),
            JsonValueKind.True => ("true", ClaimValueTypes.Boolean),
            JsonValueKind.False => ("false", ClaimValueTypes.Boolean),
            JsonValueKind.Number => (item.GetRawText(), ClaimValueTypes.String),
            _ => (null, ClaimValueTypes.String),
        };

        var comparison = valueType == ClaimValueTypes.Boolean ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!string.IsNullOrEmpty(text) && !identity.HasClaim(c => c.Type == ClaimType && string.Equals(c.Value, text, comparison)))
        {
            identity.AddClaim(new Claim(ClaimType, text, valueType, issuer));
        }
    }
}

internal static class RoleMapper
{
    /// <summary>TekSifre rollerinden uygulama rollerini türetir (bir uygulama rolü, listesindeki rollerden herhangi biriyle verilir).</summary>
    public static IReadOnlyList<string> Map(IEnumerable<string> teksifreRoles, IReadOnlyDictionary<string, string[]> roleMap)
    {
        var have = new HashSet<string>(teksifreRoles, StringComparer.Ordinal);
        return roleMap
            .Where(entry => entry.Value is not null && entry.Value.Any(have.Contains))
            .Select(entry => entry.Key)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToArray();
    }
}

internal static class RoleClaims
{
    /// <summary>
    /// TekSifre'den gelen <c>role</c> claim'lerini <c>teksifre_role</c> adına taşır ve değerlerini döndürür.
    /// </summary>
    public static string[] MoveToTekSifreRoles(ClaimsIdentity identity)
    {
        var incoming = identity.FindAll(TekSifreClaims.Role).ToArray();
        foreach (var claim in incoming)
        {
            identity.RemoveClaim(claim);
            if (!identity.HasClaim(TekSifreClaims.TekSifreRole, claim.Value))
            {
                identity.AddClaim(new Claim(TekSifreClaims.TekSifreRole, claim.Value, claim.ValueType, claim.Issuer));
            }
        }

        return incoming.Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray();
    }
}

internal static class RejectCodes
{
    public const string Default = "reddedildi";

    /// <summary>Kod adres çubuğuna yazıldığı için dar tutulur: a-z, 0-9, alt çizgi; en çok 40 karakter.</summary>
    public static string Normalize(string? code) =>
        !string.IsNullOrEmpty(code) && code.Length <= 40 && code.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')
            ? code
            : Default;
}

internal static class LocalUrl
{
    /// <summary>Açık yönlendirmeyi önler: yalnızca bu sitedeki yollar ("/..." ama "//" veya "/\" değil).</summary>
    public static string Safe(string? url, string fallback)
    {
        if (string.IsNullOrEmpty(url) || url[0] != '/')
        {
            return fallback;
        }

        if (url.Length > 1 && (url[1] == '/' || url[1] == '\\'))
        {
            return fallback;
        }

        return url.Any(char.IsControl) ? fallback : url;
    }
}
