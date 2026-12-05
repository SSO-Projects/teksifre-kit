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

```text
POST /giris  { kimlik, parola? }
  kimlik kurum hesabı mı?  → evet: 409 { yonlendir: "/api/auth/login" }   (parola okunmaz, denenmez)
                           → hayır: yerel parola doğrulaması
```

## 3. Kayıt ve şifre işlemleri

- Kayıt ekranı **kurum adresini kabul etmez**: "Bu adresle TekSifre ile giriş yapın" iletisi gösterilir ve giriş
  ucuna bağlantı verilir. Gerekçe: aksi halde biri başkasının kurum adresiyle hesap açıp, o kişi TekSifre ile
  girdiğinde aynı kayda oturabilir.
- "Şifremi unuttum" ve "şifre değiştir" yalnızca yerel parolalı hesaplar için çalışır. Kurum adresi yazılırsa
  e-posta gönderilmez; kişi TekSifre'ye yönlendirilir.
- Yerel hesap **e-postası doğrulanmadan** etkinleşmez.
- Yönetim panelinden kişi "önceden eklenirken" kurum adresi / numarasıyla eklenen kayıt parolasız olur.

## 4. Yerel girişin asgari güvenliği

Yerel giriş kaldığı için sorumluluğu da uygulamadadır. Raporda her madde için dosya:satır göster; eksik olanı tamamla:

- Parola özetlenerek saklanır (PBKDF2, bcrypt, scrypt ya da Argon2). Düz metin, geri çözülebilir saklama yok.
- Hatalı denemede kilitleme ya da hız sınırı (ör. 5 hatalı denemede 15 dakika).
- Sıfırlama bağlantısı tek kullanımlık, süreli (en çok 1 saat) ve veritabanında özetlenmiş olarak durur.
- Şifre değiştirirken eski şifre sorulur; değişince diğer oturumlar kapanır.
- Giriş ve sıfırlama iletileri hesabın var olup olmadığını belli etmez.
- Depoda parola, ortak varsayılan parola ve parolalı seed / demo kullanıcısı **bulunmaz** (ilk yönetici TekSifre'deki
  yönetici rolünden gelir).
- Oturum HttpOnly çerezde durur; `localStorage`'da token yok. Bu kural iki giriş yolu için de geçerlidir.

## 5. Roller ve hesap bağlama

- **Yetkili roller yalnızca TekSifre girişiyle gelir.** Yerel parolayla açılan oturum; yönetici rolünü, `BolumBaskani`'nı
  ve uygulamanın karar / yönetim rollerini (kurul üyesi, komisyon üyesi, koordinatör ...) **taşıyamaz**.
- Yerel parolalı hesaba yalnızca raporda "dış kullanıcı rolü" diye adı geçen roller verilebilir (ör. `Basvuran`,
  `IsYeri`). Rol atama ekranı, parolalı hesaba başka rol verilmesini reddeder.
- **Hesap bağlama** (kişisel e-postasıyla kaydolmuş kişi sonradan kurum hesabı alırsa): otomatik e-posta eşleştirmesi
  yapılmaz. Kişi yerel hesabıyla girmişken "TekSifre hesabımı bağla" der:
  1. Uygulama yerel parolayı yeniden sorar ve sunucuda kısa ömürlü (5 dakika), kullanıcıya bağlı bir bağlama izni üretir.
  2. Tarayıcı TekSifre girişine gider. Dönüşte bağlama izni geçerliyse ve bu `sub` başka kayda bağlı değilse kayıt
     bu `sub`'a bağlanır.
  3. Bağlanan kaydın **yerel parolası silinir**; kişi bundan sonra yalnızca TekSifre ile girer.
- Bağlama izni olmadan, yalnızca "o anda tarayıcıda yerel oturum açıktı" diye bağlama yapılmaz (ortak bilgisayarda
  başkasının hesabına bağlanmayı önler).
- TekSifre ile ilk kez giren ve kaydı olmayan kişi için yeni kayıt açılır ya da reddedilir (`donusum.md` eşleme sırası);
  eşleme sırasındaki "e-posta" adımı parolalı yerel hesapla **eşleşmez**.

## 6. Çıkış

- TekSifre ile giren kişi paketin çıkış ucunu kullanır: TekSifre'den ve diğer uygulamalardan da çıkar.
- Yerel parolayla giren kişi yalnızca bu uygulamadan çıkar; TekSifre'ye yönlendirilmez.
- Back-channel logout yalnızca TekSifre ile açılmış oturumları kapatır.

## 7. Yığına göre

**ASP.NET Core + ASP.NET Identity** (`dotnet.md` §9, Identity modu). Parolayla giriş kodunuz, kilitleme ve şifre
sıfırlama olduğu gibi kalır. Eklenecekler: §2'deki yönlendirme, §3'teki kayıt reddi, eşleme işlevinde parolalı hesabı
e-postayla eşleştirmeme (`await users.HasPasswordAsync(user)` doğruysa o kayıt döndürülmez), bağlamada
`RemovePasswordAsync`. Yerel kullanıcının çıkışı `SignInManager.SignOutAsync()` ile yapılır.

**ASP.NET Core, Identity yok** (`dotnet.md` standart mod). Uygulamanın kendi JWT'si ve `localStorage` kodu yine kalkar;
yerel parola girişi, paketin açtığı **aynı çerez şemasına** oturum yazar:

```csharp
// Yerel parola doğrulandıktan sonra (kurum dışı kullanıcı):
var identity = new ClaimsIdentity(
    new[] { new Claim("local_user_id", user.Id.ToString()), new Claim("name", user.FullName), new Claim("role", "Basvuran") },
    TekSifreDefaults.CookieScheme, "name", "role");
await HttpContext.SignInAsync(TekSifreDefaults.CookieScheme, new ClaimsPrincipal(identity));

// Yerel kullanıcının çıkışı (TekSifre'ye yönlendirmez):
await HttpContext.SignOutAsync(TekSifreDefaults.CookieScheme);
```

Bu oturum `[Authorize]` ve `[Authorize(Roles = ...)]` ile çalışır, 8 saatlik mutlak süreye uyar ve başkasının TekSifre
çıkışından etkilenmez (paket testlerinde doğrulanır). Paketin `/me` ucu yalnızca TekSifre oturumlarını tanır: arayüz
için yerel kullanıcıyı da döndüren kendi oturum ucunuzu yazın. Çerezli yazma isteklerinde CSRF başlığı kuralı yerel
oturum için de geçerlidir.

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
