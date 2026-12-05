# Yol A — Çalışan projeyi dönüştürme

Amaç: giriş katmanını TekSifre'ye bağlamak, uygulamanın geri kalanını olduğu gibi bırakmak.

## Önce: proje ASP.NET Identity kullanıyor mu?

`Program.cs` içinde `AddIdentity` / `AddDefaultIdentity` varsa (`UserManager`, `SignInManager`, `AspNetUsers` tabloları)
**Identity sökülmez**; paketin Identity modu kullanılır (`dotnet.md` §9). Bu durumda:

- `ExternalSubject` sütunu **eklenmez**: bağlantıyı paket `AspNetUserLogins` tablosunda tutar.
- Roller `AspNetUserRoles`'ta kalır; `[Authorize(Roles = ...)]`, politikalar, `User.Identity.Name`, güvenlik damgası değişmez.
- Uygulamanın yazacağı tek şey eşleme işlevidir: TekSifre'den gelen kişi hangi yerel kullanıcıdır (aşağıdaki sıra geçerli).
- Kurum dışı kullanıcı yoksa parola formu, şifre sıfırlama ve kayıt ekranları kalkar; `PasswordHash` boş kalır.
- Rol atama ekranında rol değiştirildiğinde `UpdateSecurityStampAsync` çağrılır (açık oturuma yansıması için).
- Kurum dışı kullanıcı varsa parolayla giriş, kilitleme, kayıt ve şifre sıfırlama **kalır** (`karma-giris.md`).

Aşağıdaki "Kullanıcı tablosu" bölümündeki sütun önerileri Identity kullanmayan projeler içindir.

## Kullanıcı tablosu
- **Silme.** Dersler, başvurular, kayıtlar ona bağlıdır. `ExternalSubject` (benzersiz, boş olabilir) sütunu ekle; varsa
  `Title`, `Department` alanları ekle. `PasswordHash`, `MustChangePassword` gibi alanlar boş bırakılabilir hâle gelir
  (kaldırmak ayrı bir karar).
- İlk girişte eşleme sırası: `sub` → (sütun boşsa) personel/öğrenci numarası → e-posta → yoksa yeni kullanıcı (JIT).
  Eşleşince `ExternalSubject` yazılır; sonraki girişler doğrudan `sub` ile bulunur. E-posta adımında TekSifre'nin
  adresi doğrulanmış olmalıdır (`EmailVerified`). Karma girişte bu sıra daralır: parolalı hesap yalnızca kurum
  adresliyse eşleşir ve parolası silinir (`karma-giris.md` §5 "Mevcut hesaplar").
- Kullanıcı yönetim ekranında "kullanıcı ekle" kalabilir ama **parolasız** olur (henüz giriş yapmamış bir hocaya ders
  atamak gibi durumlar için: numara/e-posta ile önceden kayıt, ilk girişte bağlanır).

## Roller
Kural `kurallar.md` §2'dedir: TekSifre kim olduğunu söyler, uygulama ne yapabileceğine karar verir.

- **TekSifre'den yalnızca üç şey okunur:** kullanıcı türü (`Ogrenci` / `AkademikPersonel` / `IdariPersonel`),
  `BolumBaskani` (+ `department`) ve bu uygulamanın yönetici rolü. Paketin rol eşlemesi (`RoleMap` / `roleMap`)
  yalnızca bunlar için kullanılır.
- **Diğer bütün roller uygulamada kalır.** Rolleri dağıtan yönetim ekranı varsa **koru** (yalnızca parola kısmı gider);
  yoksa ekle. Henüz giriş yapmamış kişi sicil no / e-postayla önceden eklenebilmeli.
- Uygulama rolleri girişte çereze yazılıp bırakılmaz; her istekte veritabanından doğrulanır. Proje bunu zaten
  yapıyorsa dokunma, yapmıyorsa ekle.
- Uygulamanın rol adı bir TekSifre rolüyle aynıysa (`SistemYoneticisi`, `BolumBaskani`, `Ogrenci`) raporda belirt:
  paket 0.2.0'dan önce TekSifre rollerini de `role` olarak taşıdığı için aynı adlı rol kendiliğinden yetki verirdi;
  0.2.0 ve sonrasında ayrı taşınır (`kurallar.md` §2.2 madde 4).
- Uygulamada "bölüm başkanı" bayrağı varsa girişte TekSifre'deki rol + bölümle eşitle; panelden elle verilmesini kapat.
- Kodda tek rol varsayımı (`user.Role == ...`, `FindFirst("role")`) varsa ve kişi birden çok role sahip olabiliyorsa
  ya çoklu role çevir ya da hangi rolün geçerli olacağını açık karar olarak sor.
- Rolleri okuyan kod hangi claim adını kullanıyor, kontrol et: .NET paketi rolleri `role` adıyla yazar,
  `ClaimTypes.Role` ile arayan kod boş liste görür.

## Kaldırılacaklar
- Giriş formu, "şifremi unuttum", parola değiştirme, parola sıfırlama talepleri, ilk parola üretimi, kayıt ekranı
  — **yalnızca kurum dışı kullanıcısı olmayan otomasyonda.** Kurum dışı kullanıcı varsa bunlar kalır ve
  `karma-giris.md` kurallarına uydurulur; aşağıdaki diğer maddeler her otomasyonda geçerlidir.
- Uygulamanın kendi JWT üretimi/doğrulaması, `localStorage` token kodu, `Authorization: Bearer` ekleyen istemci kodu
- Parolalı seed/demo kullanıcıları (yerine `teksifre-istemci.json` içinde `demoKullanicilar`)
- Testlerdeki parola girişi (yerine paket uçları ve test aracı; karma girişte yerel yolun testleri kalır)

## Eklenecekler
- Paket kurulumu ve uçlar (`/api/auth/login`, `/logout`, `/me`, `/backchannel-logout`)
- JIT kullanıcı (`OnSignedIn` / `completeLogin` sonrası)
- TekSifre'de olmayan zorunlu bilgiler için profil tamamlama ekranı (oturum açıldıktan sonra, eksikse yönlendir)
- Arayüzde "TekSifre ile giriş yap" düğmesi, unvan + ad gösterimi, form POST ile çıkış
- Giriş istemeyen "yetkiniz yok" sayfası: uygulamada kaydı ya da rolü olmayan kişi ve paketin `?teksifre_hata=<kod>`
  dönüşü burada karşılanır. Paket ret gerekçesini kullanıcıya göstermez (yalnızca günlüğe yazar); iletiyi bu sayfa verir.

## Sık tuzaklar
- Ayrı arayüz (Vite/nginx) varsa `/signin-oidc` ve `/signout-callback-oidc` (ya da `/api/auth/callback`) yolları da
  sunucuya iletilmeli; Vite'ta `changeOrigin: true` dönüş adresini bozar.
- Güvenlik başlığında `form-action 'self'` TekSifre yönlendirmesini engeller.
- Docker'da TekSifre'ye `host.docker.internal` ile erişmek `iss` uyuşmazlığı doğurur: yerel testi Docker'sız yap.
- Çerezli API'ye geçince CSRF: yazma isteklerinde `X-Requested-With` başlığı (.NET paketi standart modda bunu ister;
  Identity modunda uygulamanın kendi antiforgery düzeni geçerlidir).
- Identity kullanan projede `AddTekSifre` (standart mod) çağrılırsa `AddIdentity` varsayılan şemayı kendi çerezine
  çektiği için paketin oturumu hiç okunmaz ve kimse giremez. Doğrusu `AddTekSifreIdentity`.
- Standart modda rol claim'inin adı `role`'dür: `User.FindAll(ClaimTypes.Role)` boş döner.
