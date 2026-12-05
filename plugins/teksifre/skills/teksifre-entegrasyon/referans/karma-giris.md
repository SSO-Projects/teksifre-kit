# Karma giriş — kurum dışı kullanıcısı olan otomasyonlar

Bu dosya yalnızca **kurum dışı kullanıcı alan** otomasyonlar içindir (kural: `kurallar.md` §6). Örnek: Etik Kurul'a
üniversite dışından başvuran araştırmacı, Staj Otomasyonu'ndaki iş yeri yetkilisi. Bu kişilerin TekSifre hesabı
olmadığı için uygulamanın kendi girişi, kaydı ve şifre işlemleri **kalır**; TekSifre ikinci giriş yolu olur.

Kurum dışı kullanıcısı olmayan otomasyonda bu dosya uygulanmaz: yerel giriş kaldırılır (`donusum.md`).

## 1. Kim nereden girer

| Kişi | Giriş yolu | Parolası nerede |
|---|---|---|
| Öğrenci, akademik / idari personel | Yalnızca TekSifre | TekSifre'de. Uygulamada parolası **olmaz** |
| Kurum dışı kullanıcı | Uygulamanın kendi girişi | Uygulamada |

Uygulamada kişi başına **tek kullanıcı kaydı** bulunur. Kayıt ya TekSifre hesabına bağlıdır (`sub`) ya da yerel
parolalıdır; ikisi aynı anda olmaz (§5).

## 2. Giriş ekranı

Tek ekran, iki adım. Kullanıcı ayrı bir düğme aramak zorunda kalmaz:

1. Ekran önce yalnızca **e-posta ya da numara** sorar.
2. Yazılan değer kurum hesabıysa (`kurallar.md` §6.2: `selcuk.edu.tr` ve alt alan adları, ya da 9 haneli öğrenci
   numarası) parola **sorulmaz**; tarayıcı paketin giriş ucuna yönlendirilir (`/api/auth/login` ya da `/auth/login`).
3. Değilse yerel parola alanı açılır ve uygulamanın kendi girişi çalışır.

Ekranda ayrıca "TekSifre ile giriş yap" düğmesi de durur (aynı uca gider). Kurum adresi için parola alanı sunucuda da
reddedilir: denetim yalnızca arayüzde kalmaz.

Sunucudaki giriş ucu (adı projenizdeki neyse o kalır) şöyle davranır:

```text
İstek   POST /api/auth/giris   { "email": "ayse@selcuk.edu.tr" }            (parola yok ya da var, fark etmez)
Yanıt   409  { "yonlendir": "/api/auth/login?returnUrl=%2F" }               parola OKUNMAZ, denenmez

İstek   POST /api/auth/giris   { "email": "ali@ornek.com" }                 (parola yok: 1. adım)
Yanıt   200  { "parolaGerekli": true }

İstek   POST /api/auth/giris   { "email": "ali@ornek.com", "sifre": "..." } (2. adım)
Yanıt   200 + oturum çerezi   |   401 (hesap var / yok ayrımı yapmayan tek ileti)
```

- İstek modelinde parola alanı **isteğe bağlı** olmalıdır; zorunluysa 1. adım model doğrulamasında 400 alır.
- Kurum hesabı denetimi **en başta** yapılır: güvenlik kodu (captcha), kilit sayacı ve parola doğrulamasından önce.
- Giriş alanı yalnızca e-posta kabul ediyorsa 9 haneli numara da kurum hesabı sayılıp yönlendirilir (biçim hatası verilmez).
- Arayüz `yonlendir` adresine **tam sayfa** gider (`window.location.assign`); `fetch` ile çağırmaz. Paketin giriş ucu
  kullanıcı adını önceden doldurmaz: kişi TekSifre ekranında kimliğini yeniden yazar.

## 3. Kayıt ve şifre işlemleri

- Kayıt ekranı **kurum adresini kabul etmez**: "Bu adresle TekSifre ile giriş yapın" iletisi gösterilir ve giriş
  ucuna bağlantı verilir. Gerekçe: aksi halde biri başkasının kurum adresiyle hesap açıp, o kişi TekSifre ile
  girdiğinde aynı kayda oturabilir.
- "Şifremi unuttum" ve "şifre değiştir" yalnızca yerel parolalı hesaplar için çalışır. Kurum adresi yazılırsa
  e-posta gönderilmez; kişi TekSifre'ye yönlendirilir.
- Yerel hesap **e-postası doğrulanmadan** etkinleşmez.
- Yönetim panelinden kişi "önceden eklenirken" yalnızca kurum adresi / numarası kabul edilir ve kayıt parolasız olur.
  Kurum dışı kişi önceden eklenmez; kendi kaydını kendisi açar.
- **Parolalı hesap** = parola özeti dolu olan kayıt. Önceden eklenmiş ve TekSifre'ye bağlı kayıtların parola özeti
  boştur (`null`); Identity kullanmayan şemada parola sütunu boş bırakılabilir hale getirilir.
- Geliştirme ve test için kurum dışı deneme kullanıcısı gerekiyorsa kayıt akışıyla ya da yalnızca testte çalışan bir
  yardımcıyla oluşturulur; parolalı seed bırakılmaz.

## 4. Yerel girişin asgari güvenliği

Yerel giriş kaldığı için sorumluluğu da uygulamadadır. Raporda her madde için dosya:satır göster; eksik olanı tamamla:

- Parola özetlenerek saklanır (PBKDF2, bcrypt, scrypt ya da Argon2). Düz metin, geri çözülebilir saklama yok.
- Hatalı denemede kilitleme ya da hız sınırı (ör. 5 hatalı denemede 15 dakika).
- Sıfırlama bağlantısı tek kullanımlık, süreli (en çok 1 saat) ve veritabanında özetlenmiş olarak durur.
- Şifre değiştirirken eski şifre sorulur; değişince diğer oturumlar kapanır.
- Giriş ve sıfırlama iletileri hesabın var olup olmadığını belli etmez.
- Depoda giriş parolası, ortak varsayılan parola ve parolalı seed / demo kullanıcısı **bulunmaz** (ilk yönetici
  TekSifre'deki yönetici rolünden gelir). README ve not dosyalarındaki parolalar da silinir.
- E-posta doğrulamasını kapatan bir geliştirme ayarı varsa yalnızca geliştirme ortamında etkili olmalıdır.
- Oturum HttpOnly çerezde durur; `localStorage`'da token yok. Bu kural iki giriş yolu için de geçerlidir.

## 5. Roller ve hesap bağlama

- **Yetkili roller yalnızca TekSifre girişiyle gelir.** Yerel parolayla açılan oturum; yönetici rolünü, `BolumBaskani`'nı
  ve uygulamanın karar / yönetim rollerini (kurul üyesi, komisyon üyesi, koordinatör ...) **taşıyamaz**.
- Yerel parolalı hesaba yalnızca raporda "dış kullanıcı rolü" diye adı geçen roller verilebilir (ör. `Basvuran`,
  `IsYeri`). Rol atama ekranı, parolalı hesaba başka rol verilmesini reddeder.
- **Hesap bağlama** (kişisel e-postasıyla kaydolmuş kişi sonradan kurum hesabı alırsa): otomatik e-posta eşleştirmesi
  yapılmaz. Kişi yerel hesabıyla girmişken "TekSifre hesabımı bağla" der:
  1. Uygulama yerel parolayı yeniden sorar ve sunucuda kısa ömürlü (5 dakika), kullanıcıya bağlı, tek kullanımlık bir
     bağlama izni üretir (sunucu önbelleğinde kayıt + tarayıcıda yalnızca iznin anahtarını taşıyan HttpOnly çerez).
  2. Tarayıcı TekSifre girişine gider. Dönüşte bağlama izni geçerliyse ve bu `sub` başka kayda bağlı değilse kayıt
     bu `sub`'a bağlanır.
  3. Bağlanan kaydın **yerel parolası silinir**; kişi bundan sonra yalnızca TekSifre ile girer.
- Bağlama izni olmadan, yalnızca "o anda tarayıcıda yerel oturum açıktı" diye bağlama yapılmaz (ortak bilgisayarda
  başkasının hesabına bağlanmayı önler).
- Oturumda girişin hangi yoldan yapıldığı işaretlenir (ör. `giris_yolu` = `teksifre` / `yerel` claim'i). Roller
  veritabanından okunduğu için "yerel oturum yetkili rol taşıyamaz" kuralı ancak bu işaretle uygulanabilir.

### Mevcut hesaplar ve ilk TekSifre girişi

Bugün çalışan bir otomasyonda kurum kullanıcılarının (kurul üyesi, yönetici ...) parolalı hesapları vardır. İlk
TekSifre girişinde kayıt şu sırayla bulunur; `donusum.md`'deki genel sıranın karma girişteki halidir:

1. Geçerli bir bağlama izni varsa: izindeki kayıt.
2. `sub` ile bağlı kayıt.
3. Numara ya da e-postayla eşleşen kayıt, **yalnızca** şu iki durumda: kayıt parolasızsa (önceden eklenmiş) ya da
   kaydın e-postası kurum adresiyse (eski kurum hesabı). E-posta eşleşmesi için TekSifre'nin adresi doğrulanmış
   olmalıdır (`EmailVerified`, .NET paketi 0.2.1+). Eşleşen kayıt bağlanır, **parolası silinir**, açık yerel oturumları
   kapatılır.
4. Kurum dışı adresli parolalı hesap e-postayla **hiçbir zaman** eşleşmez. Aynı e-postayla ikinci kayıt da açılmaz:
   giriş `hesap_baglanmali` koduyla reddedilir, "yetkiniz yok" sayfası kişiye yerel hesabıyla girip "TekSifre hesabımı
   bağla" adımını kullanmasını söyler.
5. Hiçbiri yoksa yeni kayıt açılır ya da reddedilir (otomasyonun kararı).

3. madde olmadan eski kurum hesapları eşleşmez: aynı e-postayla ikinci kayıt açılmaya çalışılır (benzersiz e-posta
dizini varsa giriş hata verir) ve kişi rollerini, geçmişini kaybeder; kurum adresiyle yerel giriş de kapalı olduğu için
kendisi düzeltemez.

## 6. Çıkış

- TekSifre ile giren kişi paketin çıkış ucunu kullanır: TekSifre'den ve diğer uygulamalardan da çıkar.
- Yerel parolayla giren kişi yalnızca bu uygulamadan çıkar; TekSifre'ye yönlendirilmez. .NET paketi 0.2.1 ve sonrası
  bunu kendisi ayırır: çıkış ucu, TekSifre ile açılmamış oturumu yalnızca yerelden kapatır. Arayüz tek çıkış düğmesi
  kullanabilir.
- Back-channel logout yalnızca TekSifre ile açılmış oturumları kapatır.

## 7. Yığına göre

**ASP.NET Core + ASP.NET Identity** (`dotnet.md` §9, Identity modu). Parolayla giriş kodunuz, kilitleme ve şifre
sıfırlama olduğu gibi kalır. Eklenecekler: §2'deki yönlendirme, §3'teki kayıt reddi, eşleme işlevinde parolalı hesabı
e-postayla eşleştirmeme (`await users.HasPasswordAsync(user)` doğruysa o kayıt döndürülmez), bağlamada
`RemovePasswordAsync`. Yerel kullanıcının çıkışı `SignInManager.SignOutAsync()` ile yapılır.

**ASP.NET Core, Identity yok** (`dotnet.md` standart mod, paket **0.2.1 ya da üzeri**). Uygulamanın kendi JWT'si ve
`localStorage` kodu yine kalkar; yerel parola girişi, paketin açtığı **aynı çerez şemasına** oturum yazar:

```csharp
// Yerel parola doğrulandıktan sonra (kurum dışı kullanıcı):
var identity = new ClaimsIdentity(new[]
{
    // Kullanıcı kimliğini, kodunuzun BUGÜN okuduğu claim'e yazın (ClaimTypes.NameIdentifier, "local_user_id" ...);
    // aynı claim'i TekSifre girişinde OnSignedIn içinde ctx.AddClaim ile de yazın.
    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
    new Claim("name", user.FullName),
    new Claim("giris_yolu", "yerel"),                    // TekSifre girişinde: ctx.AddClaim("giris_yolu", "teksifre")
    new Claim("oturum_surumu", user.SessionVersion.ToString()),
}, TekSifreDefaults.CookieScheme, "name", "role");
await HttpContext.SignInAsync(TekSifreDefaults.CookieScheme, new ClaimsPrincipal(identity));
```

Rolleri çereze yazmayın: uygulama rolleri her istekte veritabanından okunur (`kurallar.md` §2.2). Rolü çerezden okuyan
eski kod varsa önce onu değiştirin.

Şifre değişince, hesap bağlanınca ya da hesap kapatılınca açık yerel oturumların düşmesi için kullanıcı kaydında bir
oturum sürümü sayacı tutun ve her istekte çerezdekiyle karşılaştırın. Paketin kendi denetimini **ezmeyin, zincirleyin**;
ezerseniz tek çıkış (back-channel) ve 8 saatlik süre sınırı sessizce devre dışı kalır:

```csharp
builder.Services.AddTekSifre(builder.Configuration, o => { /* OnSignedIn ... */ });
builder.Services.PostConfigure<CookieAuthenticationOptions>(TekSifreDefaults.CookieScheme, o =>
{
    var paketin = o.Events.OnValidatePrincipal;          // back-channel logout + mutlak süre
    o.Events.OnValidatePrincipal = async context =>
    {
        await paketin(context);
        if (context.Principal is null) return;           // paket oturumu zaten düşürdü
        var id = context.Principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var surum = context.Principal.FindFirst("oturum_surumu")?.Value;
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var user = id is null ? null : await db.Users.FindAsync(int.Parse(id));
        if (user is null || !user.IsActive || (surum is not null && surum != user.SessionVersion.ToString()))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(TekSifreDefaults.CookieScheme);
        }
    };
});
```

Bu oturum `[Authorize]` ile çalışır, 8 saatlik mutlak süreye uyar ve başkasının TekSifre çıkışından etkilenmez (paket
testlerinde doğrulanır). Bilinmesi gerekenler:

- Paketin `/me` ucu yalnızca TekSifre oturumlarını tanır (yerel oturumda 401): arayüz için yerel kullanıcıyı da
  döndüren kendi oturum ucunuzu yazın. `teksifre-istemci.json` içindeki `test.oturumAdresi` paketin `/me` ucu olabilir.
- Paketin çıkış ucu yerel oturumu yalnızca yerelden kapatır (0.2.1+); ayrı bir çıkış ucu yazmanız gerekmez.
- Çerezli yazma isteklerinde CSRF başlığı kuralı yerel oturum için de geçerlidir. 0.2.1 ile paket yalnızca kendi dört
  ucunu bu kuraldan muaf tutar; `EndpointPrefix` (`/api/auth`) altındaki kendi uçlarınız (profil, şifre değiştirme)
  başlığı ister. 0.2.0'da ön ekin tamamı muaftı: 0.2.0 ile karma giriş kurmayın.

**Node / Next.js** (`node.md`). Uygulamanın kendi oturum tablosu zaten kalıyor: yerel parola girişi aynı tabloya
TekSifre bilgisi (`sid`, `sub`) olmadan oturum yazar. `isSessionActive` yalnızca `sid` / `sub` taşıyan oturumlar için
sorulur.

## 8. Test

`teksifre-dogrula` TekSifre yolunu denetler; yerel yol için projenin kendi testlerine şunları ekle:

- Kurum adresiyle kayıt reddedilir; kurum adresiyle parola girişi denenmeden TekSifre'ye yönlendirilir.
- Yerel parolalı kullanıcı girer, kendi verisini görür, yönetim uçlarından 403 alır.
- Parolalı hesaba yönetim rolü atanamaz.
- Bağlama: izin olmadan bağlanmaz; bağlandıktan sonra eski parolayla girilemez.
- Hatalı parola denemeleri kilitlenir; sıfırlama bağlantısı ikinci kez kullanılamaz.
