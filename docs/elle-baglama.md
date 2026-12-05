# Otomasyonunuzu TekSifre'ye elle bağlama (skill ve hazır paket olmadan)

Bu kılavuz, yapay zekâ aracı ve kitin hazır paketlerini kullanmadan, girişi kendi koduyla bağlayacak gruplar içindir.
Hangi dilde yazdığınız fark etmez (C#, Node.js, Python, Java, PHP ...). Skill ile bağlamak isterseniz:
[Skill ile bağlama kılavuzu](skill-ile-baglama.md).

Elle bağlamak daha uzun sürer ve hataya daha açıktır; sonuçta **aynı test** geçmek zorundadır. .NET ya da Node.js
kullanıyorsanız kitin hazır paketleri 7–10. bölümlerdeki işin tamamını sizin yerinize yapar
([.NET](../paketler/dotnet/TekSifre.Client.AspNetCore/README.md), [Node.js](../paketler/node/teksifre-client/README.md)).

## 1. Bittiğinde uygulamanız ne yapıyor olacak?

- [ ] Öğrenci ve personel **TekSifre ile** girer; uygulamanız onların parolasını hiç görmez.
- [ ] Başka bir otomasyonda TekSifre oturumu açık olan kişi sizin uygulamanıza **parola yazmadan** girer.
- [ ] Uygulamanızdan çıkan kişi TekSifre'den de çıkar.
- [ ] Kişi TekSifre'den ya da başka bir otomasyondan çıktığında sizdeki oturumu da **birkaç saniye içinde** kapanır.
- [ ] İzinli rollere sahip olmayan kişi uygulamanıza giremez.
- [ ] Tarayıcıda token durmaz; oturum HttpOnly çerezdedir.
- [ ] Test aracı (`teksifre-dogrula`) bütün denetimleri geçer.

## 2. Önce kuralları okuyun ve kararlarınızı verin

Kurallar bütün otomasyonlar için aynıdır: [ortak kurallar](../plugins/teksifre/skills/teksifre-entegrasyon/referans/kurallar.md).
Kodlamaya başlamadan önce şunları yazılı hale getirin:

| Karar | Nereden |
|---|---|
| `client_id` ve portlarınız | Kurallar §1 ve §3 |
| Uygulamaya girebilecek kullanıcı türleri ve yönetici rolünüzün adı (`<Kısaltma>Yoneticisi`) | Kurallar §2 |
| Giriş modeli: yalnızca TekSifre mi, **karma** mı (kurum dışı kullanıcınız varsa) | Kurallar §6 |
| Mevcut kullanıcılar ilk girişte neyle eşleşecek (öğrenci / sicil numarası, e-posta) | Bölüm 8 |

İki kuralı baştan bilin:

- **Roller:** TekSifre yalnızca kullanıcı türünü, bölüm başkanlığını ve otomasyonunuzun tek yönetici rolünü verir.
  Diğer bütün roller uygulamanızın veritabanında durur ve kendi panelinizden verilir.
- **Yerel giriş:** yalnızca kurum dışı kullanıcınız varsa, yalnızca onlar için kalır.

## 3. Yerel TekSifre'yi çalıştırın

[Releases](https://github.com/SSO-Projects/teksifre-kit/releases/latest) sayfasından işletim sisteminize uygun
`TekSifre-yerel-*.zip` dosyasını indirin, açın, `baslat.cmd` (Windows) ya da `./baslat.sh` (macOS / Linux) çalıştırın.
http://localhost:5000 adresinde açılır.

Demo kullanıcılar (parola `Demo2026!Sifre`): `231101001` (öğrenci), `akademik1`, `idari1`, `baskan1` (akademik +
bölüm başkanı), `yonetici` (TekSifre yöneticisi).

## 4. Uygulamanızı yerel TekSifre'ye kaydedin

Proje kökünde `teksifre-istemci.json` dosyası oluşturun. Örnek ve alanların açıklaması:
[örnek dosya](../sema/ornek-teksifre-istemci.json), [kayıt kılavuzu](../plugins/teksifre/skills/teksifre-entegrasyon/referans/kayit.md).

Sizin belirleyeceğiniz dört adres vardır (yolları siz seçersiniz, örnekler öneridir):

| Alan | Ne | Örnek |
|---|---|---|
| `girisDonusAdresleri` | TekSifre'nin girişten sonra kullanıcıyı geri gönderdiği adres | `http://localhost:5210/auth/callback` |
| `cikisDonusAdresleri` | Çıkıştan sonra dönülen adres | `http://localhost:5210/` |
| `backchannelAdresi` | TekSifre'nin "bu kişi çıktı" bildirimini gönderdiği adres | `http://localhost:5210/auth/backchannel-logout` |
| `test.girisAdresi`, `test.oturumAdresi`, `test.cikis` | Test aracının kullanacağı adresler | `/auth/login`, `/auth/me`, `/auth/logout` |

Sonra TekSifre'yi dosyayla yeniden başlatın: `baslat.cmd <proje yolu>\teksifre-istemci.json`. Açılış çıktısında
uygulamanızın kaydedildiğini görün.

## 5. Bir OpenID Connect kitaplığı seçin

TekSifre standart bir **OpenID Connect** sağlayıcısıdır. İmza doğrulama, PKCE ve token değişimini **kendiniz
yazmayın**; dilinizin yaygın kitaplığını kullanın:

| Dil | Kitaplık |
|---|---|
| C# / ASP.NET Core | `Microsoft.AspNetCore.Authentication.OpenIdConnect` |
| Node.js | `openid-client` |
| Python | `Authlib` |
| Java / Spring | Spring Security OAuth2 Client |
| PHP | `jumbojett/openid-connect-php` |

## 6. Bağlantı ayarları

| Ayar | Değer (yerel) |
|---|---|
| Issuer | `http://localhost:5000` (sonda `/` yok; `127.0.0.1` yazmayın, farklı sayılır) |
| Keşif belgesi | `http://localhost:5000/.well-known/openid-configuration` (diğer bütün adresler buradan okunur) |
| Akış | Authorization Code (`response_type=code`) + **PKCE `S256`** (zorunlu) |
| Scope | `openid profile email roles kurum` |
| İstemci türü | Sunucusu olan uygulama **gizli istemcidir**: `client_id` + `client_secret` |
| İstemci kimlik doğrulama | `client_secret_basic` ya da `client_secret_post` |
| `redirect_uri` | Kayıtlı adresle **birebir** aynı (port, `http/https`, sondaki `/`) |
| İmza | RS256; açık anahtarlar keşif belgesindeki `jwks_uri` adresinde |

İstemci sırrı kodun içine yazılmaz: yerelde ayar dosyası / `teksifre-istemci.json`, canlıda ortam değişkeni.

## 7. Giriş

Üç uç yazacaksınız. Kitaplığınız bunların çoğunu hazır verir.

**a) Girişi başlatan uç** (ör. `GET /auth/login?returnUrl=/`)

1. Rastgele `state`, `nonce` ve PKCE `code_verifier` üretin; sunucu tarafında (ya da şifreli, kısa ömürlü çerezde) saklayın.
2. Tarayıcıyı TekSifre'nin `authorization_endpoint` adresine yönlendirin: `client_id`, `redirect_uri`,
   `response_type=code`, `scope`, `state`, `nonce`, `code_challenge`, `code_challenge_method=S256`.
3. `returnUrl` yalnızca kendi sitenizdeki bir yol olabilir (`/` ile başlayan); dış adresi kabul etmeyin.

**b) Dönüş ucu** (`redirect_uri`, ör. `GET /auth/callback`)

1. Gelen `state` sakladığınızla aynı mı? Değilse reddedin.
2. `code` değerini `token_endpoint`'e gönderip token alın (`grant_type=authorization_code`, `code_verifier`, istemci sırrı).
3. **ID token'ı doğrulayın:** imza (JWKS, RS256), `iss` = issuer, `aud` = `client_id`, `exp` geçmemiş, `nonce` sakladığınızla aynı.
4. Kullanıcı bilgilerini ID token'dan ve `userinfo_endpoint`'ten okuyun (bölüm 8).
5. Kullanıcıyı kendi tablonuzda bulun ya da oluşturun.
6. **Kendi oturumunuzu açın:** sunucu tarafında oturum kaydı + tarayıcıya HttpOnly, `SameSite=Lax` çerez (canlıda `Secure`).
   Oturum kaydında şunları saklayın: kullanıcı kimliğiniz, TekSifre `sub`, **`sid`**, giriş zamanı ve **ID token**
   (çıkışta gerekecek). Token'ları tarayıcıya vermeyin, `localStorage`'a yazmayın.
7. Oturumunuzun mutlak ömrü en çok **8 saat** olsun. TekSifre'nin token'ları kısa ömürlüdür (10 dakika); oturumunuzu token
   süresine bağlamayın.

**c) Oturum ucu** (ör. `GET /auth/me`): oturum varsa 200 ve kullanıcının adı / rolleri (JSON), yoksa **401**.

İzinli rollere sahip olmayan kişi TekSifre'de "erişim yetkiniz yok" sayfasını görür ve uygulamanıza hiç dönmez. Bunun
için ayrıca kod yazmanız gerekmez; `izinliRoller` listesini doğru doldurmanız yeterlidir.

## 8. Kullanıcı bilgileri ve eşleme

| Bilgi (claim) | Anlamı |
|---|---|
| `sub` | Kişinin değişmeyen TekSifre kimliği. **Eşleme bununla yapılır.** |
| `sid` | Bu girişin oturum kimliği (tek çıkış için saklayın) |
| `name`, `given_name`, `family_name`, `preferred_username` | Ad, soyad, kullanıcı adı |
| `email`, `email_verified` | E-posta |
| `role` | TekSifre rolleri (dizi; tek rolde düz metin gelebilir, ikisini de karşılayın) |
| `user_type` | Kullanıcı türü |
| `title` | Unvan (rol **değildir**) |
| `student_no`, `personnel_no` | Öğrenci / sicil numarası |
| `department` | Bölümün **adı** ("Bilgisayar Mühendisliği") |

- Kullanıcı tablonuza benzersiz bir `ExternalSubject` sütunu ekleyin; `sub` buraya yazılır. Mevcut tabloyu **silmeyin**.
- İlk girişte eşleme sırası: `sub` → (sütun boşsa) öğrenci / sicil numarası → e-posta → yoksa yeni kayıt.
  Eşleşince `sub` yazılır, sonraki girişler doğrudan `sub` ile bulunur.
- TekSifre'nin vermediği zorunlu bilgiler (telefon, IBAN ...) için giriş sonrası bir **profil tamamlama** ekranı açın.

## 9. Roller

Ayrıntı: kurallar §2. Kısaca:

- TekSifre'den yalnızca üç şeyi okuyun: kullanıcı türü, `BolumBaskani` (+ `department`) ve kendi yönetici rolünüz.
- TekSifre rolünü doğrudan yetki saymayın; kendi rolünüze çevirin. Uygulamanızda TekSifre rolüyle aynı adı taşıyan bir
  rol varsa (`BolumBaskani`, `Ogrenci` ...) ikisini karıştırmayın. `SistemYoneticisi` uygulamanızda hiçbir yetki vermez.
- Diğer roller için bir **rol atama ekranınız** olsun; henüz giriş yapmamış kişi numara ya da e-postayla parolasız
  önceden eklenebilsin.
- Uygulama rolünü girişte bir kez okuyup bırakmayın; **her istekte** veritabanından doğrulayın.
- Kaydı ya da rolü olmayan kişi için **giriş istemeyen** bir "yetkiniz yok" sayfası yazın. Bu sayfa girişe
  yönlendirirse kullanıcı TekSifre ile uygulamanız arasında sonsuz döngüye girer.

## 10. Çıkış ve tek çıkış

**a) Uygulamadan çıkış** (ör. `POST /auth/logout`)

1. Kendi oturum kaydınızı ve çerezinizi silin.
2. Tarayıcıyı TekSifre'nin `end_session_endpoint` adresine yönlendirin: `id_token_hint` (sakladığınız ID token),
   `post_logout_redirect_uri` (kayıtlı `cikisDonusAdresleri`'nden biri), `state`.

Yalnızca kendi çerezinizi silerseniz TekSifre oturumu açık kalır ve kişi bir sonraki tıklamada parolasız geri girer.
Çıkış ucunuz düz bir form POST'uyla çalışmalıdır (test aracı öyle çağırır).

**b) Back-channel logout** (ör. `POST /auth/backchannel-logout`)

Bu adresi tarayıcı değil **TekSifre sunucusu** çağırır; oturum çerezi gelmez, giriş istemeyin. Gövde
`application/x-www-form-urlencoded` biçiminde tek alan taşır: `logout_token` (imzalı JWT).

Sırasıyla doğrulayın; herhangi biri tutmazsa **400** dönün:

1. İmza geçerli (JWKS, RS256). Tanımadığınız bir `kid` gelirse JWKS'i yeniden indirin.
2. `iss` = issuer, `aud` = `client_id`, `exp` geçmemiş, `iat` makul.
3. `events` alanında `http://schemas.openid.net/event/backchannel-logout` anahtarı var.
4. `nonce` alanı **yok**.
5. `sid` ya da `sub` var.
6. `jti` daha önce görülmemiş (aynı token ikinci kez kabul edilmez).

Geçerliyse o `sid`'e ait oturumu (yalnızca `sub` geldiyse kişinin bütün oturumlarını) kapatın ve **200** dönün.

Bunun çalışması için oturumlarınızı `sid` ile bulabilmelisiniz: oturumlar sunucuda (veritabanı, Redis) duruyorsa
kaydı silin; oturum yalnızca imzalı çerezdeyse kapatılan `sid`'lerin listesini tutup **her istekte** bakın.

## 11. Diğer güvenlik maddeleri

- Çerezle kimlik doğrulanan yazma isteklerinde (POST / PUT / DELETE) CSRF koruması olsun.
- Kendi JWT'nizi üretip tarayıcıya vermeyin; `Authorization: Bearer` ekleyen arayüz kodunu kaldırın.
- Depoda parola, sır, parolalı demo / seed kullanıcısı kalmasın.
- Ayrı arayüzünüz (React, Vite ...) varsa dönüş ve çıkış adresleri arayüzün adresinden sunucuya iletilmelidir.

## 12. Eski giriş sisteminiz

- **Kurum dışı kullanıcınız yoksa:** giriş formu, kayıt, "şifremi unuttum", şifre değiştirme ve bunların testleri kaldırılır.
- **Kurum dışı kullanıcınız varsa:** bunlar yalnızca o kullanıcılar için kalır ve şu kurallara uyar
  ([karma giriş](../plugins/teksifre/skills/teksifre-entegrasyon/referans/karma-giris.md)):
  kurum adresi ya da öğrenci numarası yazan kişi parola sorulmadan TekSifre'ye yönlendirilir; kurum adresiyle kayıt
  açılamaz; yönetim rolleri parolalı hesaba verilemez; yerel giriş asgari güvenlik maddelerini sağlar.

## 13. Test edin

```bash
curl -LO https://github.com/SSO-Projects/teksifre-kit/releases/latest/download/teksifre-dogrula.mjs
node teksifre-dogrula.mjs teksifre-istemci.json
```

Node.js 20 ya da üzeri gerekir (projeniz Node olmasa da). TekSifre ve uygulamanız çalışıyor olmalıdır.

| # | Denetim | Bu kılavuzda |
|---|---|---|
| 1–2 | TekSifre ayakta, uygulamanız kayıtlı | Bölüm 3–4 |
| 3 | Oturum adresi oturumsuzken 200 dönmüyor | Bölüm 7c |
| 4–5 | Giriş çalışıyor, oturumda kullanıcı bilgisi var | Bölüm 7–8 |
| 6 | TekSifre'den çıkınca sizdeki oturum kapanıyor | Bölüm 10b |
| 7 | Uygulamadan çıkış TekSifre'den de çıkarıyor | Bölüm 10a |
| 8 | İzinsiz kullanıcı giremiyor | Bölüm 4 (`izinliRoller`) |
| 9 | Güvenlik uyarıları (HttpOnly, URL'de token ...) | Bölüm 7, 11 |

Kalan denetimin nedeni ve çözümü: [test aracı kılavuzu](../arac/README.md).

## 14. Raporu yazın ve başvurun

1. Projenize `docs/teksifre-entegrasyonu.md` raporunu yazın
   ([şablon](../plugins/teksifre/skills/teksifre-entegrasyon/referans/rapor-sablonu.md)); sonuna test sonucunu ekleyin.
2. Kit deposunda **Issues → New issue → Canlı kayıt** formunu doldurun. Yönetici rolünüz için ayrıca **Yeni rol** formu.
3. Yönetici uygulamanızı canlı TekSifre'ye kaydeder ve canlı istemci sırrını güvenli bir kanaldan iletir.
   Canlıda bütün adresler HTTPS olmalıdır.

"Bitti" tanımı (kurallar §7): test bütün denetimleri geçiyor, rapor güncel, başvuru açıldı.
