# Ortak kurallar

Bütün otomasyonlar aynı TekSifre'ye bağlanacağı için bu kurallar herkes için aynıdır. Değişiklik gerekiyorsa
kendi projenizde değil, bu dosyada (issue açarak) değiştirilir.

## 1. Adlandırma

| Ne | Kural | Örnek |
|---|---|---|
| `client_id` | küçük harf, rakam, tire; otomasyonun kısa adı | `selcuk-sds`, `etik-kurul` |
| Kuruma özgü rol kodu | `^[A-Z][A-Za-z0-9]{2,49}$`, Türkçe karakter yok | `SdsYoneticisi` |
| Uygulama yöneticisi rolü | `<Kısaltma>Yoneticisi` | `IskurYoneticisi` |
| Kurumsal görev rolü | görevin adı | `BolumBaskani`, `EtikKurulUyesi` |

## 2. Roller

TekSifre rolü **kurumsal bir görev ya da gruptur** ve birden çok uygulamada anlam taşır. "Bu başvuruya atanmış hakem",
"bu dersin hocası" gibi kayda özgü yetkiler **uygulamanın içinde** kalır.

| Rol | Durum | Kimde |
|---|---|---|
| `Ogrenci`, `AkademikPersonel`, `IdariPersonel`, `SistemYoneticisi` | Yerleşik | Herkes, türüne göre |
| `BolumBaskani` | Açık | Bölüm başkanları |
| `SdsYoneticisi` | Önerildi | SDS sistem ayarları |
| `IskurYoneticisi` | Önerildi | İŞKUR programı yönetimi |
| `EtikKurulUyesi`, `EtikKurulYoneticisi` | Önerildi | Etik kurul |
| `CapYdpKoordinatoru` | Önerildi | ÇAP/YDP koordinatörü |

- `SistemYoneticisi` TekSifre'nin yöneticisidir; uygulamalarda yönetici yetkisi **almaz**.
- Yeni rol gerekiyorsa yerelde `teksifre-istemci.json` içindeki `yeniRoller` ile deneyin, canlı için
  **Yeni rol** başvurusu açın. Listede benzeri varsa onu kullanın.
- Unvan (Prof. Dr., Doç. Dr. ...) rol değildir; `title` bilgisiyle gelir.

## 3. Portlar (yerel geliştirme)

TekSifre `5000`, TekSifre'nin örnek uygulamaları `5101-5103` kullanır. Her otomasyon kendi bloğunu kullanır;
ikinci port arayüz/web içindir.

| # | Otomasyon | `client_id` | Sunucu / API | Arayüz |
|---|---|---|---|---|
| 1 | Selçuk SDS | `selcuk-sds` | 5210 | 5211 |
| 2 | İŞKUR | `iskur-otomasyonu` | 5220 | — |
| 3 | Etik Kurul | `etik-kurul` | 5230 | 5231 |
| 4 | ÇAP / Yandal | `cap-yandal` | 5240 | 5241 |
| 5 | (boş) | | 5250 | 5251 |
| 6 | (boş) | | 5260 | 5261 |
| 7 | (boş) | | 5270 | 5271 |
| 8 | (boş) | | 5280 | 5281 |
| 9 | (boş) | | 5290 | 5291 |
| 10 | (boş) | | 5300 | 5301 |

Listede olmayan bir otomasyon boş satırlardan birini **Kayıt** başvurusunda ister.

## 4. Kimlik ve veri

- Kullanıcıyı **`sub`** ile eşleştirin (değişmez). E-posta, kullanıcı adı, numara değişebilir.
- Uygulamanın kendi kullanıcı tablosu kalabilir; tabloya `ExternalSubject` (benzersiz) sütunu eklenir.
- TekSifre'nin vermediği bilgiler (T.C. kimlik no, telefon, IBAN ...) uygulamada **profil tamamlama** ekranıyla alınır.
  Parola ekranı açılmaz.
- `department` bölümün **adıdır** ("Bilgisayar Mühendisliği"). Kod gerekiyorsa uygulamada eşleme tablosu tutun.

## 5. Güvenlik

- Token tarayıcıda (`localStorage`) tutulmaz. Sunucusu olan uygulama **gizli istemci** olur, tarayıcıya yalnızca HttpOnly çerez gider.
- İstemci sırrı depoya girmez: yerelde `teksifre-istemci.json` içindeki yerel sır, canlıda ortam değişkeni.
- Kendi giriş, kayıt, parola sıfırlama ekranı ve parolalı seed kullanıcısı bırakılmaz.
- Her uygulama back-channel logout ucunu açar: TekSifre'den çıkan kişi her uygulamadan çıkar.

## 6. "Bitti" tanımı

1. `teksifre-dogrula` tüm denetimleri geçiyor.
2. Projede `docs/teksifre-entegrasyonu.md` raporu güncel.
3. Canlı kayıt başvurusu açıldı (gerekiyorsa rol başvurusu da).
