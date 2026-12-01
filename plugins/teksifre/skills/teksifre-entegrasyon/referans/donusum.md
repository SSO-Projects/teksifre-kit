# Yol A — Çalışan projeyi dönüştürme

Amaç: giriş katmanını TekSifre'ye bağlamak, uygulamanın geri kalanını olduğu gibi bırakmak.

## Kullanıcı tablosu
- **Silme.** Dersler, başvurular, kayıtlar ona bağlıdır. `ExternalSubject` (benzersiz, boş olabilir) sütunu ekle; varsa
  `Title`, `Department` alanları ekle. `PasswordHash`, `MustChangePassword` gibi alanlar boş bırakılabilir hâle gelir
  (kaldırmak ayrı bir karar).
- İlk girişte eşleme sırası: `sub` → (sütun boşsa) personel/öğrenci numarası → e-posta → yoksa yeni kullanıcı (JIT).
  Eşleşince `ExternalSubject` yazılır; sonraki girişler doğrudan `sub` ile bulunur.
- Kullanıcı yönetim ekranında "kullanıcı ekle" kalabilir ama **parolasız** olur (henüz giriş yapmamış bir hocaya ders
  atamak gibi durumlar için: numara/e-posta ile önceden kayıt, ilk girişte bağlanır).

## Roller
- Kodda tek rol varsayımı (`user.Role == ...`, `FindFirst("role")`) varsa çoklu role çevir: kullanıcı birden çok
  TekSifre rolüne, dolayısıyla birden çok uygulama rolüne sahip olabilir.
- Uygulama rolleri paketin rol eşlemesiyle TekSifre rollerinden türetilir (`RoleMap` / `roleMap`).
- Uygulama içi atamalar (dosyaya atanmış hakem, dersin hocası) veritabanında kalır.
- Rolleri uygulama içinden dağıtan bir yönetim ekranı varsa: kurumsal görevse TekSifre rolüne taşı (ekranı kaldır),
  kayda özgü atamaysa ekranı koru.

## Kaldırılacaklar
- Giriş formu, "şifremi unuttum", parola değiştirme, parola sıfırlama talepleri, ilk parola üretimi, kayıt ekranı
- Uygulamanın kendi JWT üretimi/doğrulaması, `localStorage` token kodu, `Authorization: Bearer` ekleyen istemci kodu
- Parolalı seed/demo kullanıcıları (yerine `teksifre-istemci.json` içinde `demoKullanicilar`)
- Testlerdeki parola girişi (yerine paket uçları ve test aracı)

## Eklenecekler
- Paket kurulumu ve uçlar (`/api/auth/login`, `/logout`, `/me`, `/backchannel-logout`)
- JIT kullanıcı (`OnSignedIn` / `completeLogin` sonrası)
- TekSifre'de olmayan zorunlu bilgiler için profil tamamlama ekranı (oturum açıldıktan sonra, eksikse yönlendir)
- Arayüzde "TekSifre ile giriş yap" düğmesi, unvan + ad gösterimi, form POST ile çıkış

## Sık tuzaklar
- Ayrı arayüz (Vite/nginx) varsa `/signin-oidc` ve `/signout-callback-oidc` (ya da `/api/auth/callback`) yolları da
  sunucuya iletilmeli; Vite'ta `changeOrigin: true` dönüş adresini bozar.
- Güvenlik başlığında `form-action 'self'` TekSifre yönlendirmesini engeller.
- Docker'da TekSifre'ye `host.docker.internal` ile erişmek `iss` uyuşmazlığı doğurur: yerel testi Docker'sız yap.
- Çerezli API'ye geçince CSRF: yazma isteklerinde `X-Requested-With` başlığı (.NET paketi bunu ister).
