# TekSifre.Client.AspNetCore

> Bu dosya `paketler/dotnet/TekSifre.Client.AspNetCore/README.md` kopyasıdır (scripts/referanslari-esitle.mjs). Elle düzenlemeyin.

## Kurulum (kit Release'inden)

```bash
mkdir teksifre-paketler
curl -L -o teksifre-paketler/TekSifre.Client.AspNetCore.0.3.0.nupkg https://github.com/SSO-Projects/teksifre-kit/releases/download/v0.4.0/TekSifre.Client.AspNetCore.0.3.0.nupkg
dotnet new nugetconfig   # yoksa
dotnet nuget add source ./teksifre-paketler --name teksifre --configfile nuget.config
dotnet add <Proje>.csproj package TekSifre.Client.AspNetCore --version 0.3.0
```

`teksifre-paketler/` ve `nuget.config` depoya eklenir (ekibin geri kalanı da derleyebilsin).

ASP.NET Core uygulamalarını TekSifre'ye bağlayan paket. **.NET 8, 9 ve 10** için derlenir; projenizin sürümüne uygun
olanı kendiliğinden seçilir.

Paketin iki kullanım biçimi vardır. Hangisinin size uyduğuna `Program.cs` dosyanıza bakarak karar verin:

| Projenizde bugün | Kullanacağınız | Bölüm |
|---|---|---|
| `AddIdentity` / `AddDefaultIdentity` (ASP.NET Identity: `UserManager`, `SignInManager`, `AspNetUsers` tabloları) | **Identity modu:** `AddTekSifreIdentity`. Identity kurulumunuz yerinde kalır | [9](#9-aspnet-identity-kullanan-uygulamalar-identity-modu) |
| Kendi yazdığınız giriş (JWT, kendi çereziniz, kendi `Users` tablonuz) | **Standart mod:** `AddTekSifre`. Oturumu paket açar | 1–8 |

İki modda da paket şunları sizin yerinize yapar:

- TekSifre ile giriş (OpenID Connect, Authorization Code + PKCE)
- Çıkış (yerelden ve TekSifre'den) ve **back-channel logout**: başka uygulamadan çıkılınca bu uygulamanın oturumu da kapanır
- TekSifre rollerini uygulamanın rollerinden **ayrı** tutma: TekSifre'deki bir rol, uygulamanızda aynı adı taşıyan role
  kendiliğinden yetki vermez

Standart modda ayrıca:

- Yerel oturum çerezi (HttpOnly, 8 saat)
- TekSifre rollerini uygulama rollerine eşleme (`[Authorize(Roles = "Admin")]` çalışır)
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

İstemci sırrı `appsettings.json` dosyasına **yazılmaz**:

```bash
dotnet user-secrets init          # proje klasöründe, bir kez (UserSecretsId ekler)
dotnet user-secrets set "TekSifre:ClientSecret" "<sır>"
# Docker / sunucu: ortam değişkeni TekSifre__ClientSecret
```

Yerel geliştirmede sır, `teksifre-istemci.json` içindeki `sir` değeridir (yalnızca yerel TekSifre için geçerli demo
sırrı); canlı sırrı TekSifre yöneticisi verir.

`EndpointPrefix` altına kendi uçlarınızı da koyabilirsiniz (ör. `/api/auth/profil`). Paket CSRF başlığı kuralından
yalnızca kendi dört ucunu (`login`, `logout`, `me`, `backchannel-logout`) muaf tutar (0.2.1+).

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
        var t = ctx.User;   // TekSifreUser: Subject, Name, Title, Email, EmailVerified, PersonnelNo, StudentNo, Department, Roles, AppRoles

        var user = await db.Users.FirstOrDefaultAsync(u => u.ExternalSubject == t.Subject)
                   ?? await db.Users.FirstOrDefaultAsync(u => u.ExternalSubject == null && u.PersonnelId == t.PersonnelNo)
                   ?? (t.EmailVerified   // doğrulanmamış adresle eşleştirme hesap ele geçirmeye açıktır
                       ? await db.Users.FirstOrDefaultAsync(u => u.ExternalSubject == null && u.Email == t.Email)
                       : null);
        // Kurum dışı kullanıcınız varsa (karma giriş) e-posta adımı daralır: karma-giris.md §5 "Mevcut hesaplar".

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

        // Uygulamanın kendi veritabanında duran rol (komisyon üyesi vb.):
        // ctx.AddRole(user.Role);

        // Uygulamada kaydı / rolü olmayan kişiyi geri çevirmek için:
        // ctx.Reject("uygulamada rolü yok", "yetki_yok");
    };
});
```

`ctx.Reject(gerekçe, kod)` çağrılırsa oturum açılmaz; kullanıcı `ErrorPath` adresine `?teksifre_hata=<kod>` ile döner
(kod verilmezse `reddedildi`). Gerekçe yalnızca günlüğe yazılır; sayfada gösterilecek iletiyi koda göre siz seçersiniz.
`ErrorPath` **giriş istemeyen** bir sayfa olmalıdır ("yetkiniz yok" sayfası); giriş isterse kullanıcı TekSifre ile
uygulama arasında döngüye girer.

Denetleyicilerde TekSifre bilgileri: `User.GetTekSifreUser()` (unvan, bölüm, roller) ve `User.GetTekSifreSubject()`.

### Kurum dışı kullanıcılar (karma giriş)

Otomasyonunuz kurum dışından kullanıcı alıyorsa (TekSifre hesabı olmayan kişiler) onların parolayla girişi kalır ve
**aynı çerez şemasına** oturum yazar; kurallar skill'in `karma-giris.md` dosyasındadır.

```csharp
// Yerel parola doğrulandıktan sonra. Kullanıcı kimliğini kodunuzun okuduğu claim'e yazın; rolleri çereze yazmayın.
var identity = new ClaimsIdentity(
    new[] { new Claim("local_user_id", user.Id.ToString()), new Claim("name", user.FullName), new Claim("giris_yolu", "yerel") },
    TekSifreDefaults.CookieScheme, "name", "role");
await HttpContext.SignInAsync(TekSifreDefaults.CookieScheme, new ClaimsPrincipal(identity));
```

Bu oturum `[Authorize]` ile çalışır, `SessionLifetime` süresine uyar ve TekSifre çıkışlarından etkilenmez.

- `/me` ucu yalnızca TekSifre oturumlarını döndürür (yerel oturumda 401): arayüz için yerel kullanıcıyı da döndüren
  kendi ucunuzu yazın.
- `logout` ucu, TekSifre ile açılmamış oturumu yalnızca yerelden kapatır; TekSifre'ye yönlendirmez (0.2.1+).
- Şifre değişince açık oturumları düşürmek için çerez denetimine kendi adımınızı **zincirleyin** (paketin
  `OnValidatePrincipal` işleyicisini ezmeyin): örnek `karma-giris.md` §7'de.

## 5. Rol eşleme

`RoleMap`, **uygulama rolü → bu rolü veren TekSifre rolleri** biçimindedir; listedeki herhangi bir rol yeterlidir.
Kullanıcının birden fazla TekSifre rolü varsa birden fazla uygulama rolü alabilir:

| TekSifre rolleri | `RoleMap` (`Instructor: [AkademikPersonel]`, `Admin: [SdsYoneticisi]`) |
|---|---|
| AkademikPersonel | Instructor |
| AkademikPersonel + SdsYoneticisi | Instructor, Admin |
| SdsYoneticisi | Admin |

"İkisi birden" gibi birleşik roller (ör. SDS'deki `AdminInstructor`) uygulamanın kendi kodunda `IsInRole("Admin") && IsInRole("Instructor")` ile hesaplanır.

**`RoleMap` yalnızca TekSifre'de duran roller içindir** (`kurallar.md` §2): kullanıcı türü, `BolumBaskani` ve otomasyonun
yönetici rolü. Uygulamanın veritabanında duran roller (komisyon üyesi vb.) `RoleMap`'e yazılmaz; `OnSignedIn` içinde
`ctx.AddRole("<uygulama rolü>")` ile eklenir.

**TekSifre rolleri yetki denetimlerinde görünmez.** `[Authorize(Roles = ...)]` ve `User.IsInRole(...)` yalnızca uygulama
rollerini (`RoleMap` + `AddRole`) görür. TekSifre rolleri ayrı taşınır ve `User.GetTekSifreUser().Roles` ile okunur:

| | Nereden okunur | `IsInRole` görür mü |
|---|---|---|
| TekSifre rolleri (`AkademikPersonel`, `BolumBaskani` ...) | `GetTekSifreUser().Roles`, `HasRole(...)` | Hayır |
| Uygulama rolleri (`RoleMap` ve `ctx.AddRole`) | `GetTekSifreUser().AppRoles`, `IsInRole(...)` | Evet |

Bu yüzden uygulamanızda TekSifre rolüyle aynı adı taşıyan bir rol olabilir (ör. `BolumBaskani`): o rolü yalnızca siz
verirsiniz. TekSifre'deki rolü yetkiye çevirmek istiyorsanız `RoleMap`'e yazın (`"BolumBaskani": ["BolumBaskani"]`) ya da
`OnSignedIn` içinde koşulunuzla birlikte ekleyin (ör. bölüm denetimi:
`if (t.HasRole("BolumBaskani") && t.Department == "Bilgisayar Mühendisliği") ctx.AddRole("BolumBaskani");`).

Kendi kodunuzda rol ararken claim adı `role`'dür: `User.FindAll(ClaimTypes.Role)` boş döner, `User.IsInRole(...)` ya da
`User.FindAll("role")` kullanın.

**Çereze yazılan rol oturum boyunca değişmez.** Rolü alınan kişinin yetkisi hemen düşsün diye uygulama rolü her istekte
veritabanından doğrulanmalıdır (ör. bir filtre ya da `IClaimsTransformation`). Identity modunda bunu Identity'nin
güvenlik damgası zaten yapar.

## 6. Arayüz (React / Vite)

```ts
// Oturumu öğren
const res = await fetch('/api/auth/me', { credentials: 'include' });
if (res.status === 401) window.location.href = '/api/auth/login?returnUrl=' + encodeURIComponent(location.pathname);
const me = await res.json();   // { subject, name, title, displayName, roles (TekSifre), appRoles (uygulama), department, ... }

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
| rol sorgu adresi (isteğe bağlı) | `http://localhost:<backend portu>/api/auth/roles` |
| Kapsamlar | `openid profile email roles kurum` |

### Rol sorgusu: TekSifre ana ekranında uygulamadaki rol

Roller uygulamada durur; TekSifre ana ekranı ("Uygulamalarım") kullanıcının sizdeki rolünü göstermek için uygulamanıza
sorar. `OnRoleQuery` verirseniz paket `POST {prefix}/roles` ucunu yanıtlar (imzalı isteği kendisi doğrular):

```csharp
builder.Services.AddTekSifre(builder.Configuration, o =>
{
    o.OnRoleQuery = async query =>
    {
        var db = query.Services.GetRequiredService<AppDbContext>();
        var user = await db.Users.Include(u => u.Roles)
            .FirstOrDefaultAsync(u => u.ExternalSubject == query.Subject, query.CancellationToken);
        if (user is null || !user.IsActive) { query.Deny(); return; }   // kart gösterilmez
        query.Grant(user.Roles.Select(r => r.DisplayName).ToArray());   // ör. "Yönetici", "Komisyon üyesi"
    };
});
```

- `Grant(...)`: kullanıcının kaydı var; verilen **görünen adlar** kartta rozet olur (boş bırakılabilir).
- `Deny()`: kaydı / rolü yok; kart o kullanıcıya gösterilmez.
- İkisi de çağrılmazsa ya da `OnRoleQuery` yoksa TekSifre kartı rol bilgisi olmadan gösterir.
- TekSifre kaydına **rol sorgu adresi** (`teksifre-istemci.json`: `rolSorguAdresi`) yazılmadıkça sorgu gelmez.
- Yalnızca gösterim içindir: girişteki ve her istekteki yetki denetiminiz aynen kalır. Henüz hiç giriş yapmamış ama
  önceden eklenmiş kişi `sub` ile bulunamaz; onu `Deny()` yerine yanıtsız bırakın ki kartı görüp ilk girişini yapabilsin.
- Identity modunda da aynı ayar geçerlidir (`AddTekSifreIdentity<TUser>(..., o => o.OnRoleQuery = ...)`); kullanıcı
  `UserManager.FindByLoginAsync(TekSifreDefaults.LoginProvider, query.Subject)` ile bulunur.

## 8. Tüm ayarlar

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `Authority` | `http://localhost:5000` | TekSifre adresi. http yalnızca localhost'ta |
| `ClientId` / `ClientSecret` | — | TekSifre kaydındaki değerler |
| `Scope` | `openid profile email roles kurum` | |
| `EndpointPrefix` | `/auth` | `login`, `logout`, `me`, `backchannel-logout` uçlarının ön eki |
| `ApiPathPrefix` | `/api` | Bu yoldaki isteklere 401/403 döner, yönlendirme yapılmaz |
| `RoleMap` | boş | Uygulama rolü → TekSifre rolleri |
| `SessionLifetime` | 8 saat | Yerel oturumun mutlak ömrü (Identity modunda TekSifre ile açılan oturumların üst sınırı) |
| `AfterLogoutPath` | `/` | Çıkıştan sonra dönülen yer |
| `ErrorPath` | `/` | Giriş başarısızsa `?teksifre_hata=<kod>` ile dönülen yer. Giriş istemeyen bir sayfa olmalı |
| `RequireCsrfHeader` / `CsrfHeaderName` | `true` / `X-Requested-With` | Çerezli API yazma isteklerinde başlık zorunluluğu |
| `CookieName` | `{ClientId}.Oturum` | |
| `OnSignedIn` | — | Giriş anında kod çalıştırma (yalnızca kodda) |

**Birden çok sunucu:** iptal listesi varsayılan olarak bellektedir. Ortak bir önbellek ekleyip
`services.AddTekSifreDistributedSessionStore()` çağırın (ör. `AddStackExchangeRedisCache` ile Redis).

**Docker:** TekSifre token'lara `iss = http://localhost:5000` yazar. Konteyner içinden TekSifre'ye başka bir adresle
(`host.docker.internal`) erişilirse doğrulama reddedilir. Geliştirmede uygulamayı Docker'sız çalıştırın.

## 9. ASP.NET Identity kullanan uygulamalar (Identity modu)

Projeniz ASP.NET Identity üzerine kuruluysa (`AddIdentity`, `UserManager`, `SignInManager`, `AspNetUsers` /
`AspNetUserRoles` tabloları, güvenlik damgası) bunları **sökmeyin**. Bu modda TekSifre, Identity'nin "dış giriş
sağlayıcısı" olur: yalnızca parola sorma adımının yerini alır.

| Olduğu gibi kalır | Değişir |
|---|---|
| `AddIdentity` kurulumu, oturum çereziniz ve süresi | Parola formu kalkar; "Giriş" düğmesi `/auth/login`'e gider |
| Roller (`AspNetUserRoles`), `[Authorize(Roles = ...)]`, politikalar | Çıkış formu `/auth/logout`'a POST eder |
| `User.Identity.Name`, `ClaimTypes.NameIdentifier`, `ClaimTypes.Role` | Kullanıcılar **parolasız** oluşturulur |
| Güvenlik damgası (rol / kilit değişikliği birkaç dakikada yansır) | TekSifre'den çıkınca oturum **hemen** kapanır |
| Kurum dışı kullanıcınız varsa: parolayla giriş, kayıt, şifre sıfırlama (yalnızca onlar için) | Kurum dışı kullanıcınız yoksa şifre sıfırlama ve kayıt ekranları kalkar |

### Program.cs

```csharp
using TekSifre.Client.AspNetCore;

builder.Services.AddIdentity<AppUser, IdentityRole>().AddEntityFrameworkStores<AppDbContext>();   // DEĞİŞMEZ
// ConfigureApplicationCookie, SecurityStampValidatorOptions, politikalar ... DEĞİŞMEZ

builder.Services.AddTekSifreIdentity<AppUser>(builder.Configuration, async ctx =>
{
    var t = ctx.TekSifre;        // TekSifre'den gelen kişi: StudentNo, PersonnelNo, Name, Email, Department, Roles
    var users = ctx.Users;       // UserManager<AppUser>

    // 1) Daha önce bağlandıysa o kullanıcıdır. 2) Değilse numarasıyla önceden eklenmiş kayıt aranır.
    var no = t.StudentNo ?? t.PersonnelNo;
    var user = ctx.LinkedUser ?? (no is null ? null : await users.FindByNameAsync(no));

    // 3) Öğrenci ilk girişte kendiliğinden oluşur (parolasız).
    if (user is null && t.HasRole(TekSifreRoles.Ogrenci) && t.StudentNo is not null)
    {
        user = new AppUser { UserName = t.StudentNo, FullName = t.Name ?? "" };
        await users.CreateAsync(user);
        await users.AddToRoleAsync(user, "Ogrenci");
    }

    // 4) Uygulamada kaydı olmayan personel giremez: rolünü uygulama yöneticisi önceden vermelidir.
    if (user is null)
    {
        ctx.Reject("uygulamada kaydı yok", "yetki_yok");
        return null;
    }

    // 5) TekSifre'den okunan görevler her girişte eşitlenir (kurallar.md §2: bölüm başkanı, yönetici rolü).
    var baskan = t.HasRole("BolumBaskani") && t.Department == "Bilgisayar Mühendisliği";
    if (baskan != await users.IsInRoleAsync(user, "BolumBaskani"))
    {
        if (baskan) await users.AddToRoleAsync(user, "BolumBaskani");
        else await users.RemoveFromRoleAsync(user, "BolumBaskani");
    }

    return user;
});

var app = builder.Build();
app.UseAuthentication();      // DEĞİŞMEZ (UseTekSifre çağrılmaz)
app.UseAuthorization();
app.MapTekSifreIdentityEndpoints<AppUser>();   // /auth/login, /complete, /logout, /me, /backchannel-logout
```

Ayarlar (`appsettings.json` → `TekSifre`) standart modla aynıdır: `Authority`, `ClientId`, `ClientSecret`, `EndpointPrefix`,
`ErrorPath`, `AfterLogoutPath`. `RoleMap`, `OnSignedIn`, `ApiPathPrefix`, `RequireCsrfHeader` ve `CookieName` bu modda
kullanılmaz: roller sizin tablonuzdan, çerez ve CSRF koruması sizin Identity / antiforgery kurulumunuzdan gelir.

### Paket ne yapar, siz ne yaparsınız

- **Bağlantıyı paket kurar.** Döndürdüğünüz kullanıcı TekSifre hesabına (`sub`) bağlanır (`AspNetUserLogins`, sağlayıcı
  adı `TekSifre`); sonraki girişlerde `ctx.LinkedUser` olarak gelir. Sütun eklemeniz gerekmez. Bağlı bir TekSifre hesabı
  başka bir yerel kullanıcıya taşınamaz (`teksifre_hata=hesap_cakismasi`).
- **Kilitli / girişe kapalı hesap** TekSifre ile de giremez (`teksifre_hata=hesap_kapali`).
- **Roller sizindir.** TekSifre rolleri uygulamanın oturumuna hiç girmez; `IsInRole` yalnızca `AspNetUserRoles`'u görür.
  TekSifre'den okunan görevleri (yukarıdaki 5. adım) kendi rol tablonuza siz yazarsınız.
- **Oturum süresi sizindir** (ör. 30 dk, her istekte uzayan). TekSifre ile açılan oturum buna ek olarak en çok
  `SessionLifetime` (8 saat) yaşar.
- **Açık oturuma rol değişikliği:** rolü panelden değiştirdiğinizde `UpdateSecurityStampAsync(user)` çağırın (Identity'nin
  olağan kuralı); değişiklik `SecurityStampValidatorOptions.ValidationInterval` içinde yansır.
- **Parolayla giriş** kodunuz kaldıysa (kurum dışı kullanıcılar için) çalışmaya devam eder; o kullanıcılar `/auth/logout`
  ile yalnızca yerelden çıkar. Kurallar skill'in `karma-giris.md` dosyasındadır: kurum hesabı parolayla giremez,
  eşleme işlevi parolalı hesabı (`HasPasswordAsync`) e-postayla eşleştirmez.

### Sayfalar

```html
<a href="/auth/login?returnUrl=/">TekSifre ile Giriş Yap</a>
<form method="post" action="/auth/logout"><button>Çıkış</button></form>
```

- `ConfigureApplicationCookie` içinde `LoginPath` bugünkü giriş sayfanız olarak kalabilir (tek düğmeli hale gelir) ya da
  doğrudan `/auth/login` yapılabilir.
- `ErrorPath` için **giriş istemeyen** bir "yetkiniz yok" sayfası yazın (`[AllowAnonymous]`); `teksifre_hata` kodlarını
  karşılasın: `yetki_yok` (sizin verdiğiniz), `hesap_kapali`, `hesap_cakismasi`, `dogrulanamadi`.
- Varsayılan (fallback) politikanız "giriş zorunlu" ise sorun olmaz: paketin uçları anonim erişime açıktır.

### TekSifre'ye kayıt (bu modda)

| Alan | Değer (geliştirme) |
|---|---|
| redirect_uri | `http://localhost:<port>/signin-oidc` |
| post_logout_redirect_uri | `http://localhost:<port>/signout-callback-oidc` |
| back-channel logout | `http://localhost:<port>/auth/backchannel-logout` |
| `test.oturumAdresi` (`teksifre-istemci.json`) | `http://localhost:<port>/auth/me` |

### Testler

Parola formunu dolduran testler, test içinde `SignInManager.SignInAsync(user, false)` çağıran bir yardımcıyla ya da test
kimlik doğrulayıcısıyla oturum açacak şekilde değişir. Rol, politika ve kayda dayalı yetki testleriniz değişmez.
