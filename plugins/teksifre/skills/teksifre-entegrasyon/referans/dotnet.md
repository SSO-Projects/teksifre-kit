# TekSifre.Client.AspNetCore

> Bu dosya `paketler/dotnet/TekSifre.Client.AspNetCore/README.md` kopyasıdır (scripts/referanslari-esitle.mjs). Elle düzenlemeyin.

## Kurulum (kit Release'inden)

```bash
mkdir teksifre-paketler
curl -L -o teksifre-paketler/TekSifre.Client.AspNetCore.0.1.0.nupkg https://github.com/SSO-Projects/teksifre-kit/releases/download/v0.1.0/TekSifre.Client.AspNetCore.0.1.0.nupkg
dotnet new nugetconfig   # yoksa
dotnet nuget add source ./teksifre-paketler --name teksifre --configfile nuget.config
dotnet add <Proje>.csproj package TekSifre.Client.AspNetCore --version 0.1.0
```

`teksifre-paketler/` ve `nuget.config` depoya eklenir (ekibin geri kalanı da derleyebilsin).


ASP.NET Core 8 uygulamalarını TekSifre'ye bağlayan paket. Kullanan projeler: **Selçuk SDS**, **Etik Kurul**.

Paket şunları sizin yerinize yapar:

- TekSifre ile giriş (OpenID Connect, Authorization Code + PKCE) ve yerel oturum çerezi (HttpOnly, 8 saat)
- TekSifre rol dizisini okuma, uygulama rollerine eşleme (`[Authorize(Roles = "Admin")]` çalışır)
- Çıkış (yerelden ve TekSifre'den) ve **back-channel logout**: başka uygulamadan çıkılınca bu uygulamanın oturumu da kapanır
- React/Vite gibi ayrı arayüzler için hazır uçlar: `login`, `logout`, `me`
- API'de oturumsuz istek → 401, yetkisiz → 403 (girişe yönlendirme yok); çerezli yazma isteklerinde CSRF başlığı denetimi

## 1. Projeye ekleme

Paket, TekSifre kitinin Releases sayfasında `.nupkg` olarak yayınlanır (komutlar skill'in `referans/dotnet.md` dosyasında).
Kit deposu yanınızdaysa proje başvurusu da olur:

```xml
<ProjectReference Include="..\..\teksifre-kit\paketler\dotnet\TekSifre.Client.AspNetCore\TekSifre.Client.AspNetCore.csproj" />
```

Eski JWT/BCrypt paketleri (`Microsoft.AspNetCore.Authentication.JwtBearer`, `BCrypt.Net-Next`) giriş için artık gerekmez.

## 2. Ayarlar

`appsettings.json`:

```json
"TekSifre": {
  "Authority": "http://localhost:5000",
  "ClientId": "selcuk-sds",
  "EndpointPrefix": "/api/auth",
  "RoleMap": {
    "Instructor": [ "AkademikPersonel" ],
    "Admin": [ "SdsYoneticisi" ]
  }
}
```

İstemci sırrı dosyaya **yazılmaz**:

```bash
dotnet user-secrets set "TekSifre:ClientSecret" "<TekSifre yöneticisinin verdiği sır>"
# Docker / sunucu: ortam değişkeni TekSifre__ClientSecret
```

## 3. Program.cs

```csharp
using TekSifre.Client.AspNetCore;

builder.Services.AddTekSifre(builder.Configuration);   // AddAuthentication + AddJwtBearer yerine
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseTekSifre();              // UseAuthentication + CSRF denetimi + UseAuthorization yerine
app.MapTekSifreEndpoints();     // /api/auth/login, /logout, /me, /backchannel-logout
app.MapControllers();
```

Bu kadar. Var olan `[Authorize]` ve `[Authorize(Roles = "...")]` öznitelikleri olduğu gibi çalışır.

## 4. Yerel kullanıcıyla eşleme (JIT)

Uygulamanın kendi `Users` tablosu kalır (derslere, başvurulara bağlı). İlk girişte kullanıcı `sub` ile bulunur ya da oluşturulur:

```csharp
builder.Services.AddTekSifre(builder.Configuration, o =>
{
    o.OnSignedIn = async ctx =>
    {
        var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var t = ctx.User;   // TekSifreUser: Subject, Name, Title, Email, PersonnelNo, StudentNo, Department, Roles, AppRoles

        var user = await db.Users.FirstOrDefaultAsync(u => u.ExternalSubject == t.Subject)
                   ?? await db.Users.FirstOrDefaultAsync(u => u.ExternalSubject == null && u.PersonnelId == t.PersonnelNo)
                   ?? await db.Users.FirstOrDefaultAsync(u => u.ExternalSubject == null && u.Email == t.Email);

        if (user is null)
        {
            user = new User();
            db.Users.Add(user);
        }

        user.ExternalSubject = t.Subject;
        user.FullName = t.Name ?? "";
        user.Title = t.Title;
        user.Email = t.Email ?? user.Email;
        await db.SaveChangesAsync();

        ctx.AddClaim("local_user_id", user.Id.ToString());   // denetleyicilerde: User.FindFirst("local_user_id")
        // Girişi engellemek için: ctx.Reject("gerekçe");
    };
});
```

Denetleyicilerde TekSifre bilgileri: `User.GetTekSifreUser()` (unvan, bölüm, roller) ve `User.GetTekSifreSubject()`.

## 5. Rol eşleme

`RoleMap`, **uygulama rolü → bu rolü veren TekSifre rolleri** biçimindedir; listedeki herhangi bir rol yeterlidir.
Kullanıcının birden fazla TekSifre rolü varsa birden fazla uygulama rolü alabilir:

| TekSifre rolleri | `RoleMap` (`Instructor: [AkademikPersonel]`, `Admin: [SdsYoneticisi]`) |
|---|---|
| AkademikPersonel | Instructor |
| AkademikPersonel + SdsYoneticisi | Instructor, Admin |
| SdsYoneticisi | Admin |

"İkisi birden" gibi birleşik roller (ör. SDS'deki `AdminInstructor`) uygulamanın kendi kodunda `IsInRole("Admin") && IsInRole("Instructor")` ile hesaplanır.

## 6. Arayüz (React / Vite)

```ts
// Oturumu öğren
const res = await fetch('/api/auth/me', { credentials: 'include' });
if (res.status === 401) window.location.href = '/api/auth/login?returnUrl=' + encodeURIComponent(location.pathname);
const me = await res.json();   // { subject, name, title, displayName, roles, appRoles, department, ... }

// Yazma istekleri: CSRF başlığı zorunlu
axios.defaults.withCredentials = true;
axios.defaults.headers.common['X-Requested-With'] = 'XMLHttpRequest';
```

Çıkış bir **form POST**'udur (fetch değil, çünkü yanıt TekSifre'ye yönlendirmedir):

```html
<form method="post" action="/api/auth/logout"><button>Çıkış</button></form>
```

Token artık tarayıcıda tutulmaz; `localStorage` ve `Authorization: Bearer` kodu silinir.

**Vite proxy** (`vite.config.ts`): `/api` dışında `/signin-oidc` ve `/signout-callback-oidc` de backend'e iletilmeli.
`changeOrigin: true` kullanmayın (backend dönüş adresini yanlış porta göre üretir) ya da `X-Forwarded-Host` gönderip backend'de
`UseForwardedHeaders` açın.

## 7. TekSifre'ye kayıt

| Alan | Değer (geliştirme) |
|---|---|
| İstemci türü | Gizli (confidential) |
| redirect_uri | `http://localhost:<arayüz portu>/signin-oidc` |
| post_logout_redirect_uri | `http://localhost:<arayüz portu>/signout-callback-oidc` |
| back-channel logout | `http://localhost:<backend portu>/api/auth/backchannel-logout` |
| Kapsamlar | `openid profile email roles kurum` |

## 8. Tüm ayarlar

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `Authority` | `http://localhost:5000` | TekSifre adresi. http yalnızca localhost'ta |
| `ClientId` / `ClientSecret` | — | TekSifre kaydındaki değerler |
| `Scope` | `openid profile email roles kurum` | |
| `EndpointPrefix` | `/auth` | `login`, `logout`, `me`, `backchannel-logout` uçlarının ön eki |
| `ApiPathPrefix` | `/api` | Bu yoldaki isteklere 401/403 döner, yönlendirme yapılmaz |
| `RoleMap` | boş | Uygulama rolü → TekSifre rolleri |
| `SessionLifetime` | 8 saat | Yerel oturumun mutlak ömrü |
| `AfterLogoutPath` | `/` | Çıkıştan sonra dönülen yer |
| `ErrorPath` | `/` | Giriş başarısızsa `?teksifre_hata=<kod>` ile dönülen yer |
| `RequireCsrfHeader` / `CsrfHeaderName` | `true` / `X-Requested-With` | Çerezli API yazma isteklerinde başlık zorunluluğu |
| `CookieName` | `{ClientId}.Oturum` | |
| `OnSignedIn` | — | Giriş anında kod çalıştırma (yalnızca kodda) |

**Birden çok sunucu:** iptal listesi varsayılan olarak bellektedir. Ortak bir önbellek ekleyip
`services.AddTekSifreDistributedSessionStore()` çağırın (ör. `AddStackExchangeRedisCache` ile Redis).

**Docker:** TekSifre token'lara `iss = http://localhost:5000` yazar. Konteyner içinden TekSifre'ye başka bir adresle
(`host.docker.internal`) erişilirse doğrulama reddedilir. Geliştirmede uygulamayı Docker'sız çalıştırın.
