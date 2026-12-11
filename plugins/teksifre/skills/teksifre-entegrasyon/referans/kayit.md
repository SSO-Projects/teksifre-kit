# Kayıt: yerel (`teksifre-istemci.json`) ve canlı (başvuru)

## Yerel — `teksifre-istemci.json`

Projenin kökünde durur. Yerel TekSifre açılırken okur ve uygulamayı, eksik rolleri ve deneme kullanıcılarını
oluşturur/günceller (yalnızca demo modunda; canlı TekSifre okumaz). Test aracı da aynı dosyayı kullanır.
Biçim ve örnek kit deposundadır (skill klasöründe değil):
`https://raw.githubusercontent.com/SSO-Projects/teksifre-kit/main/sema/teksifre-istemci.schema.json`,
`https://raw.githubusercontent.com/SSO-Projects/teksifre-kit/main/sema/ornek-teksifre-istemci.json`.

```json
{
  "$schema": "https://raw.githubusercontent.com/SSO-Projects/teksifre-kit/main/sema/teksifre-istemci.schema.json",
  "istemci": {
    "clientId": "<referans/kurallar.md'deki client_id>",
    "ad": "<Portalda görünen ad>",
    "aciklama": "<Bir cümle>",
    "ikon": "<bootstrap icon adı, ör. clipboard-check>",
    "tur": "gizli",
    "sir": "yerel-gelistirme-sirri-<client_id>-<rastgele>",
    "anaSayfa": "http://localhost:<arayüz portu>",
    "girisDonusAdresleri": ["http://localhost:<arayüz portu>/<dönüş yolu>"],
    "cikisDonusAdresleri": ["http://localhost:<arayüz portu>/<çıkış dönüş yolu>"],
    "backchannelAdresi": "http://localhost:<sunucu portu>/<back-channel yolu>",
    "rolSorguAdresi": "http://localhost:<sunucu portu>/<paket ön eki>/roles",
    "kapsamlar": "openid profile email roles kurum",
    "izinliRoller": ["AkademikPersonel"]
  },
  "yeniRoller": [],
  "demoKullanicilar": [],
  "test": {
    "girisAdresi": "http://localhost:<port>/<girişi başlatan adres>",
    "oturumAdresi": "http://localhost:<port>/<oturum varsa 200, yoksa 401 dönen adres>",
    "cikis": { "adres": "http://localhost:<port>/<çıkış adresi>", "yontem": "POST" },
    "kullanici": "akademik1",
    "izinsizKullanici": "231101001"
  }
}
```

Yığına göre adresler:

| Yığın | girisDonusAdresleri | cikisDonusAdresleri | backchannelAdresi | girisAdresi / oturumAdresi |
|---|---|---|---|---|
| .NET paketi (`EndpointPrefix=/api/auth`) | `/signin-oidc` | `/signout-callback-oidc` | `/api/auth/backchannel-logout` | `/api/auth/login?returnUrl=%2Fapi%2Fauth%2Fme` / `/api/auth/me` |
| Node paketi, kendi uçlarınız | `/api/auth/callback` | `/` | `/api/auth/backchannel-logout` | `/api/auth/login?returnTo=%2Fapi%2Fauth%2Fme` / `/api/auth/me` |
| next-auth | `/api/auth/callback/teksifre` | `/` | (API'nin adresi) | `/api/auth/signin/teksifre` / kendi `/api/me` ucunuz |

Ayrı arayüz + sunucu varsa dönüş adresleri **arayüzün** portunu, back-channel **sunucunun** portunu kullanır.
Deneme kullanıcıları: yerleşik demo kullanıcılar (`akademik1`, `231101001`, `idari1`, `baskan1`, `yonetici`)
değiştirilemez; yeni rolü denemek için `demoKullanicilar` ile yeni kullanıcı ekleyin (parola aynı: `Demo2026!Sifre`).
Yerleşik demo kullanıcıların e-postası `@demo.teksifre.local` biçimindedir. E-postayla eşleşmeyi (önceden eklenmiş
kayıt, karma girişte eski kurum hesabı) denemek için `demoKullanicilar` içinde `eposta` alanı kurum adresi olan bir
kullanıcı ekleyin. Karma girişte `test.oturumAdresi` paketin `/me` ucu olabilir; test aracı yalnızca TekSifre yolunu dener.

## Canlı kayıt

Canlı TekSifre'ye kayıt yöneticinin elindedir. Kit deposunda **Issues → New issue → Canlı kayıt** formu doldurulur.
Kullanıcıya şu bilgileri hazırla:

- Otomasyon adı, `client_id`, grup üyeleri
- İstemci türü (gizli/açık) ve gerekçesi
- Canlı adresler (HTTPS): ana sayfa, giriş dönüş, çıkış dönüş, back-channel
- İzinli roller; yeni rol gerekiyorsa adı ve gerekçesi (ayrıca **Yeni rol** formu)
- Yerel test sonucu (`teksifre-dogrula` çıktısının son satırı) ve rapor bağlantısı

Canlı istemci sırrı yönetici tarafından üretilir ve gruba güvenli kanaldan verilir; depoya yazılmaz.
