# Ortak kurallar

Bütün otomasyonlar aynı TekSifre'ye bağlanacağı için bu kurallar herkes için aynıdır. Değişiklik gerekiyorsa
kendi projenizde değil, bu dosyada (issue açarak) değiştirilir.

## 1. Adlandırma

| Ne | Kural | Örnek |
|---|---|---|
| `client_id` | küçük harf, rakam, tire; otomasyonun kısa adı | `selcuk-sds`, `etik-kurul` |
| Kuruma özgü rol kodu | `^[A-Z][A-Za-z0-9]{2,49}$`, Türkçe karakter yok | `SdsYoneticisi` |
| Uygulama yöneticisi rolü | `<Kısaltma>Yoneticisi` | `IskurYoneticisi` |
| Kurum görevi rolü | görevin adı | `BolumBaskani` |

## 2. Roller

**İlke (karar: 04.12.2026):** TekSifre kişinin **kim olduğunu** söyler; uygulama o kişinin **ne yapabileceğine** kendisi
karar verir.

### 2.1 TekSifre'de duran roller

TekSifre'de yalnızca şu üç tür rol bulunur:

| Tür | Roller | Kim verir |
|---|---|---|
| Kullanıcı türü | `Ogrenci`, `AkademikPersonel`, `IdariPersonel` | Yerleşik; herkes türüne göre alır |
| Kurum görevi | `BolumBaskani` (hangi bölüm olduğu `department` bilgisinden okunur) | TekSifre yöneticisi |
| Uygulama yöneticisi | Otomasyon başına **tek** rol: `<Kısaltma>Yoneticisi` | TekSifre yöneticisi |

- **Kurum görevi** ölçütü: bilgi bütün otomasyonlar için aynı olmalı ve en az iki otomasyon ona ihtiyaç duymalı.
  Yalnızca tek bir otomasyonun bildiği görev (komisyon üyeliği, kurul üyeliği, danışmanlık, evrak kayıt ...) kurum görevi değildir.
- **Uygulama yöneticisi** rolü, o otomasyonun ilk yöneticisini belirlemek içindir. Diğer bütün rolleri bu kişi
  uygulamanın kendi panelinden verir.
- `SistemYoneticisi` TekSifre'nin kendi yöneticisidir; uygulamalarda **hiçbir yetki vermez** ve hiçbir uygulamanın
  izinli roller listesine yazılmaz.
- Unvan (Prof. Dr., Doç. Dr. ...) rol değildir; `title` bilgisiyle gelir.

| Rol | Durum | Karşılığı |
|---|---|---|
| `Ogrenci`, `AkademikPersonel`, `IdariPersonel`, `SistemYoneticisi` | Yerleşik | — |
| `BolumBaskani` | Açık | Bölüm başkanları (kurum görevi) |
| `SdsYoneticisi` | Önerildi | SDS yöneticisi |
| `IskurYoneticisi` | Önerildi | İŞKUR yöneticisi (fakülte sekreterliği) |
| `EtikKurulYoneticisi` | Önerildi | Etik Kurul yöneticisi |
| `CapYdpKoordinatoru` | Önerildi | ÇAP/YDP yöneticisi. Bu otomasyonda yönetici koordinatördür; rol görevin adıyla anılır |
| `DanismanlikYoneticisi` | Önerildi | Öğrenci Danışmanlık yöneticisi |
| `StajYoneticisi` | Önerildi | Staj Otomasyonu yöneticisi |
| `IntibakYoneticisi` | Önerildi | İntibak Otomasyonu yöneticisi |
| `MezuniyetYoneticisi` | Önerildi | Mezuniyet Otomasyonu yöneticisi |
| `KurulKarariYoneticisi` | Önerildi | Bölüm Kurul Kararı Otomasyonu yöneticisi |
| `MudekYoneticisi` | Önerildi | MÜDEK Otomasyonu yöneticisi |
| `LisansProjeYoneticisi` | Önerildi | Lisans Projeleri Takip ve Yönetim Otomasyonu yöneticisi |

Daha önce önerilip **vazgeçilenler** (uygulama içinde kalır): `EtikKurulUyesi`, `EtikKurulEvrakKayit`,
`DekanlikEtikYetkilisi`, `IskurDanisman`, `IskurDekanlik`.

### 2.2 Uygulamada duran roller

Yukarıdakilerin dışındaki her rol ve görev uygulamanın kendi veritabanında durur. Bunun için her uygulama şunları sağlar:

1. **Rol atama ekranı.** Uygulama yöneticisi rolleri kendi panelinden verir ve alır. Henüz hiç giriş yapmamış kişi
   sicil no, öğrenci no ya da e-postayla **önceden eklenebilir** (parolasız); ilk girişte hesabı bağlanır.
2. **Rol her istekte doğrulanır.** Uygulama rolü oturum çerezine bir kez yazılıp bırakılmaz; her istekte (ya da en geç
   birkaç dakikada bir) veritabanından okunur. Aksi halde rolü alınan kişi oturumu bitene kadar yetkili kalır.
3. **"Yetkiniz yok" sayfası.** TekSifre'de hesabı olan ama uygulamada rolü ya da kaydı olmayan kişi, giriş istemeyen
   açıklayıcı bir sayfa görür. Bu sayfa paketin `teksifre_hata` kodunu da karşılar. Sayfa giriş isterse kullanıcı
   TekSifre ile uygulama arasında sonsuz döngüye girer.
4. **TekSifre rolü doğrudan yetki sayılmaz.** Uygulama yalnızca 2.1'deki üç türü okur ve kendi rollerine çevirir.
   Ortak paketler (.NET 0.2.0 ve sonrası, Node) TekSifre rollerini uygulama rollerinden ayrı taşır: uygulamada TekSifre
   rolüyle aynı adı taşıyan bir rol (`BolumBaskani` gibi) kendiliğinden yetki kazanmaz, yeniden adlandırmak gerekmez.
   Yine de uygulamanın yönetici rolüne `SistemYoneticisi` adını vermeyin: TekSifre'nin kendi yöneticisiyle karışır.
5. **Bölüm başkanı tek kaynaktan okunur:** TekSifre'deki `BolumBaskani` rolü + `department`. Uygulamada ayrı bir
   "bölüm başkanı" bayrağı varsa her girişte TekSifre'deki değere eşitlenir; panelden elle değiştirilmez.

"Bu başvuruya atanmış hakem", "bu dersin hocası" gibi kayda özgü atamalar da her zaman olduğu gibi uygulamada kalır.

### 2.3 İzinli roller (`izinliRoller`)

Uygulamaya kimlerin ulaşabileceğini belirleyen liste yalnızca 2.1'deki rollerden oluşur: uygulamayı kullanabilecek
**kullanıcı türleri** + o uygulamanın **yönetici rolü**. Personelden yalnızca bölüm başkanı girecekse tür yerine
`BolumBaskani` yazılır (liste dar kalır). Uygulama içi roller TekSifre'de bulunmadığı için bu listeye yazılamaz;
ince ayrımı uygulama yapar (2.2 madde 3).

Test aracındaki `izinsizKullanici`, izinli rollerden hiçbirine sahip olmayan bir kullanıcı olmalıdır. Üç kullanıcı
türü de izinliyse demo kullanıcılarından yalnızca `yonetici` (tek rolü `SistemYoneticisi`) bu koşulu sağlar.

### 2.4 Yeni rol istemek

Yeni TekSifre rolü yalnızca iki durumda istenir: yeni bir otomasyonun yönetici rolü ya da 2.1'deki ölçütü sağlayan
yeni bir kurum görevi. Yerelde `teksifre-istemci.json` içindeki `yeniRoller` ile deneyin, canlı için **Yeni rol**
başvurusu açın.

## 3. Portlar (yerel geliştirme)

TekSifre `5000`, TekSifre'nin örnek uygulamaları `5101-5103` kullanır. Her otomasyon kendi bloğunu kullanır;
ikinci port arayüz/web içindir.

| # | Otomasyon | `client_id` | Sunucu / API | Arayüz |
|---|---|---|---|---|
| 1 | Sınav Başarı Analiz ve Değerlendirme (Selçuk SDS) | `selcuk-sds` | 5210 | 5211 |
| 2 | İŞKUR | `iskur-otomasyonu` | 5220 | — |
| 3 | Etik Kurul | `etik-kurul` | 5230 | 5231 |
| 4 | Çift Anadal / Yandal | `cap-yandal` | 5240 | 5241 |
| 5 | İntibak | `intibak-otomasyonu` | 5250 | 5251 |
| 6 | Staj | `staj-otomasyonu` | 5260 | 5261 |
| 7 | Öğrenci Danışmanlık | `ogrenci-danismanlik` | 5270 | 5271 |
| 8 | Mezuniyet | `mezuniyet-otomasyonu` | 5280 | 5281 |
| 9 | Bölüm Kurul Kararı | `bolum-kurul-karari` | 5290 | 5291 |
| 10 | MÜDEK | `mudek-otomasyonu` | 5300 | 5301 |
| 11 | Lisans Projeleri Takip ve Yönetim | `lisans-projeleri` | 5310 | 5311 |

Arayüzü ayrı çalışmayan (tek sunuculu) uygulama yalnızca ilk portu kullanır. Aynı otomasyonu yapan gruplar aynı
`client_id` ve portları kullanır. Listede olmayan bir otomasyon **Kayıt** başvurusunda yeni satır ister.

## 4. Kimlik ve veri

- Kullanıcıyı **`sub`** ile eşleştirin (değişmez). E-posta, kullanıcı adı, numara değişebilir.
- Uygulamanın kendi kullanıcı tablosu kalabilir; tabloya `ExternalSubject` (benzersiz) sütunu eklenir.
- TekSifre'nin vermediği bilgiler (T.C. kimlik no, telefon, IBAN ...) uygulamada **profil tamamlama** ekranıyla alınır.
  Bu ekran parola sormaz.
- `department` bölümün **adıdır** ("Bilgisayar Mühendisliği"). Kod gerekiyorsa uygulamada eşleme tablosu tutun.

## 5. Güvenlik

- Token tarayıcıda (`localStorage`) tutulmaz. Sunucusu olan uygulama **gizli istemci** olur, tarayıcıya yalnızca HttpOnly çerez gider.
- İstemci sırrı depoya girmez: yerelde `teksifre-istemci.json` içindeki yerel sır, canlıda ortam değişkeni.
- Kendi giriş, kayıt ve parola sıfırlama ekranı bırakılmaz. **Tek istisna** kurum dışı kullanıcı alan otomasyonlardır (§6).
- Parolalı seed / demo kullanıcısı ve depoda parola hiçbir otomasyonda bırakılmaz.
- Her uygulama back-channel logout ucunu açar: TekSifre'den çıkan kişi her uygulamadan çıkar.

## 6. Yerel giriş: kurum dışı kullanıcılar

**İlke (karar: 05.12.2026):** TekSifre kurum kullanıcılarının giriş yoludur. Kurum dışından kullanıcı alan otomasyon
kendi girişini **o kullanıcılar için** korur.

### 6.1 Hangi otomasyon

- Kullanıcılarının tamamı öğrenci ve personel olan otomasyon: yerel giriş, kayıt ve şifre işlemleri **kaldırılır**;
  herkes TekSifre ile girer.
- Kurum dışı kullanıcısı olan otomasyon (TekSifre hesabı olmayan kişiler: dış başvurucu, iş yeri yetkilisi ...):
  yerel giriş, kayıt, şifre sıfırlama ve şifre değiştirme **kalır**. Uygulama: `karma-giris.md`.

"İleride gerekebilir" yerel girişi korumak için gerekçe değildir: bugün kurum dışı bir kullanıcı türü tanımlı olmalıdır.

### 6.2 Kurum hesabı nedir

E-posta adresi `selcuk.edu.tr` ya da bir alt alan adında olan (`@selcuk.edu.tr`, `@<birim>.selcuk.edu.tr`) **ya da**
giriş alanına 9 haneli öğrenci numarası yazan herkes kurum hesabıdır. Yalnızca alan adının sonu sayılır, büyük / küçük
harf fark etmez: `x@ogr.selcuk.edu.tr` kurum hesabıdır; `x@xselcuk.edu.tr` ve `x@selcuk.edu.tr.ornek.com` değildir.

### 6.3 Kurallar

1. Kurum hesabı **yalnızca TekSifre ile** girer; uygulamada parolası olmaz. Giriş ekranına kurum adresi ya da öğrenci
   numarası yazan kişi parola sorulmadan TekSifre'ye yönlendirilir.
2. Kurum adresiyle yerel **kayıt açılamaz**, şifre sıfırlama istenemez.
3. **Yetkili roller yalnızca TekSifre girişiyle gelir.** Yerel parolayla açılan oturum yönetici rolünü, `BolumBaskani`'nı
   ve uygulamanın karar / yönetim rollerini taşıyamaz; parolalı hesaba yalnızca dış kullanıcı rolleri verilir.
4. Kurum dışı adresli hesaplar e-posta benzerliğiyle **kendiliğinden birleştirilmez**. Kişi, yerel hesabıyla
   girmişken "TekSifre hesabımı bağla" adımıyla kendisi bağlar; bağlanan kaydın yerel parolası silinir. Geçiş öncesinden
   kalan **kurum adresli** parolalı hesaplar ise ilk TekSifre girişinde doğrulanmış e-postayla eşleşir ve parolası
   silinir (`karma-giris.md` §5 "Mevcut hesaplar").
5. Yerel giriş asgari güvenlik maddelerini sağlar (`karma-giris.md` §4): özetlenmiş parola, kilitleme, doğrulanmış
   e-posta, tek kullanımlık sıfırlama bağlantısı.
6. Tek çıkış yalnızca TekSifre ile açılmış oturumları kapsar; yerel kullanıcı yalnızca bulunduğu uygulamadan çıkar.

## 7. "Bitti" tanımı

1. `teksifre-dogrula` tüm denetimleri geçiyor.
2. Projede `docs/teksifre-entegrasyonu.md` raporu güncel.
3. Canlı kayıt başvurusu açıldı (gerekiyorsa rol başvurusu da).
