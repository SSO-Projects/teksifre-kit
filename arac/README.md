# teksifre-dogrula

Uygulamanızın TekSifre (OIDC) entegrasyonunu **kendi bilgisayarınızda, tek komutla** uçtan uca dener:
TekSifre'ye demo kullanıcısıyla giriş yapar, uygulamanızın giriş adresini bir tarayıcı gibi açar, yönlendirmeleri
izler, oturumu, tek çıkışı (back-channel), uygulamadan çıkışı ve rol kısıtını denetler.

## Gereksinimler

- Node.js 20 veya üzeri (başka paket gerekmez; Windows, macOS, Linux)
- Yerel TekSifre çalışıyor olmalı (varsayılan `http://localhost:5000`)
- Uygulamanız çalışıyor olmalı
- Projenizin kökünde `teksifre-istemci.json` (biçim: `../sema/teksifre-istemci.schema.json`, örnek: `../sema/ornek-teksifre-istemci.json`)

## Çalıştırma

```
node teksifre-dogrula.mjs [teksifre-istemci.json yolu] [--teksifre http://localhost:5000] [--parola Demo2026!Sifre]
```

Dosya verilmezse çalışma dizinindeki `teksifre-istemci.json` kullanılır. Araç dosyanın `istemci` ve `test`
bölümlerini okur. `test` bölümü örneği:

```json
"test": {
  "girisAdresi": "http://localhost:5173/api/auth/login?returnUrl=%2Fapi%2Fauth%2Fme",
  "oturumAdresi": "http://localhost:5173/api/auth/me",
  "cikis": { "adres": "http://localhost:5173/api/auth/logout", "yontem": "POST" },
  "kullanici": "akademik1",
  "izinsizKullanici": "231101001"
}
```

- `girisAdresi`: tarayıcıda açılınca TekSifre girişini başlatan adres.
- `oturumAdresi`: oturum varsa 200, yoksa 401/403 ya da girişe yönlendirme dönen adres (JSON dönerse daha iyi).
- `kullanici`: uygulamaya girebilen demo kullanıcı (verilmezse `izinliRoller`'e uyan bir demo kullanıcısı seçilir).
- `izinsizKullanici`: uygulamaya giremeyen demo kullanıcı (8. denetim için).

Demo kullanıcıları (parola `Demo2026!Sifre`): `yonetici` (SistemYoneticisi), `231101001` ve `231101002` (Ogrenci),
`akademik1` (AkademikPersonel), `idari1` (IdariPersonel), `baskan1` (AkademikPersonel + BolumBaskani).

Çıkış kodu: **0** tüm denetimler geçti, **1** en az biri kaldı, **2** yapılandırma hatası (dosya yok, JSON bozuk, eksik alan).

## Denetimler

| # | Denetim | Geçmesi için |
|---|---------|--------------|
| 1 | TekSifre ayakta | `/.well-known/openid-configuration` 200 ve `issuer` = `--teksifre` |
| 2 | İstemci kayıtlı, dönüş adresi tanınıyor | `clientId` + `girisDonusAdresleri[0]` ile PKCE'li yetkilendirme isteği kabul edilir |
| 3 | Uygulama ayakta, oturum adresi korunuyor | `oturumAdresi` oturumsuzken 200 **dönmez** |
| 4 | Giriş | TekSifre girişi → `girisAdresi` → (onay/form_post) → dönüş adresi → `oturumAdresi` 200 |
| 5 | Oturumda kullanıcı bilgisi | JSON yanıtta sub/kullanıcı adı/ad gibi bir alan (yoksa yalnızca uyarı) |
| 6 | Tek çıkış (back-channel) | TekSifre'den çıkınca ~3 sn içinde `oturumAdresi` 200 dönmez (`backchannelAdresi` boşsa atlanır) |
| 7 | Uygulamadan çıkış | `cikis.adres` → TekSifre `end_session` → `cikisDonusAdresleri`'nden biri; uygulama ve TekSifre oturumu kapalı |
| 8 | İzinsiz kullanıcı | `izinsizKullanici` ile girişte TekSifre 403 "erişim yok" (`izinliRoller` boşsa atlanır) |
| 9 | Güvenlik uyarıları | Oturum çerezinde HttpOnly yoksa, token URL'de taşınıyorsa vb. **uyarı** verir; kaldırmaz |

Kritik bir adım kalırsa ona bağlı sonraki denetimler "atlandı" olarak gösterilir.

## Sık hatalar ve çözümleri

| Çıktı | Neden / çözüm |
|-------|---------------|
| `1. TekSifre'ye bağlanılamadı` | Yerel TekSifre çalışmıyor ya da farklı adreste: başlatın veya `--teksifre` verin. |
| `issuer ... farklı` | `localhost` ile `127.0.0.1` farklı sayılır. Uygulamadaki Authority ile TekSifre issuer'ı birebir aynı olmalı. |
| `2. ... istemcisini tanımıyor` | `clientId` yanlış ya da yerel TekSifre dosyayı okumadan önce başladı: TekSifre'yi yeniden başlatın. |
| `2. dönüş adresi kayıtlı değil` | `girisDonusAdresleri` birebir karşılaştırılır (port, `http/https`, sondaki `/`). |
| `3. uygulamaya bağlanılamadı` | Uygulama çalışmıyor ya da port farklı. |
| `3. ... 200 döndü — korunmuyor` | `oturumAdresi` oturumsuz isteğe açık; yanlış adres ya da eksik yetki denetimi. |
| `4. "Yönlendirme adresi geçersiz"` | Uygulamanın gönderdiği `redirect_uri`, kayıtlı `girisDonusAdresleri` ile aynı değil (çıktıda gönderilen değer yazar). |
| `4. dönüş adresi 500 döndü` | Kod→token değişimi başarısız: çoğunlukla `client_secret` yanlış. Uygulama günlüğüne bakın. |
| `4. ... ama oturumAdresi 401` | Oturum çerezi yazılmıyor ya da gönderilmiyor (Path/Domain, http'de `Secure`). |
| `6. ... hâlâ 200 döndü` | Back-channel ucu yok/yanlış adreste ya da `logout_token`'a göre oturumu kapatmıyor. |
| `7. end_session ucuna uğramadı` | Uygulama yalnızca kendi çerezini siliyor; TekSifre oturumu açık kalıyor. Çıkışta `end_session`'a yönlendirin. |
| `7. ... 400/403 döndü` | Çıkış ucu CSRF belirteci istiyor; araç boş form gönderir. Belirteçsiz çalışan bir çıkış adresi verin. |
| `8. ... uygulamaya girebildi` | `izinsizKullanici`'nın rolü `izinliRoller` içinde, ya da TekSifre kaydı güncel değil (yeniden başlatın). |

## Bilinen sınırlamalar

- JavaScript çalıştırmaz. Giriş bir düğmeyle başlıyorsa yalnızca sayfada **tek bir POST formu** ve doldurulacak
  görünür alan yoksa düğmeye basabilir (ör. next-auth "TekSifre ile giriş" sayfası). Tamamen istemci tarafında
  (SPA, `tur: "acik"`) çalışan uygulamalarda 4–9. denetimler için girişi sunucuda başlatan bir adres gerekir.
- İki adımlı doğrulaması açık kullanıcılarla giriş yapamaz.
- Yalnızca yerel/geliştirme TekSifre içindir; canlı sisteme karşı çalıştırmayın.
