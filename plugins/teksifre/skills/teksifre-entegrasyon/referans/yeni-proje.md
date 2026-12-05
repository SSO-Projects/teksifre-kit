# Yol C — Yeni projeyi baştan TekSifre'ye göre kurma

En ucuz yol: giriş sistemi hiç yazılmaz.

Otomasyon **kurum dışı kullanıcı** alacaksa (TekSifre hesabı olamayacak kişiler) aşağıdakilere ek olarak yalnızca o
kullanıcılar için yerel giriş yazılır: `karma-giris.md`. Bu durumda `ExternalSubject` boş olabilir ve tabloda parola
özeti alanı bulunur; "Yapılmayacaklar"ın ilk maddesi kurum kullanıcıları için geçerli kalır.

## Yapılacaklar
- Kullanıcı tablosu baştan: `Id` (uygulama içi), `ExternalSubject` (TekSifre `sub`, benzersiz, zorunlu), ad, unvan,
  e-posta, bölüm adı, öğrenci/personel no, `CreatedAt`, `LastLoginAt`. Parola alanı **yok**.
- Kullanıcı ilk girişte otomatik oluşturulur (JIT); her girişte ad/unvan/bölüm güncellenir.
- Yetki (`kurallar.md` §2): TekSifre'den yalnızca kullanıcı türü, `BolumBaskani` ve otomasyonun yönetici rolü okunur
  (paketin rol eşlemesiyle). Uygulamanın diğer rolleri (komisyon üyesi, koordinatör ...) ve kayda özgü atamalar
  (ör. `BasvuruHakemi(basvuruId, kullaniciId)`) uygulamanın veritabanında tutulur ve her istekte oradan okunur.
- Uygulama yöneticisi için rol atama ekranı: kişi sicil no / e-postayla önceden eklenebilir, ilk girişte bağlanır.
- Giriş istemeyen "yetkiniz yok" sayfası (kaydı ya da rolü olmayan kişi ve `?teksifre_hata=` dönüşü için).
- TekSifre'nin vermediği zorunlu bilgiler için profil tamamlama ekranı.
- Ayrı arayüz varsa oturum `/api/auth/me` ile öğrenilir; token tarayıcıya gelmez.
- Yerel deneme kullanıcıları `teksifre-istemci.json` → `demoKullanicilar`.

## Yapılmayacaklar
- Giriş formu, kayıt ekranı, parola tablosu/hash, "şifremi unuttum", e-posta doğrulama
- Kendi JWT'nizi üretmek, `localStorage`'da token
- Uygulama rolleri için TekSifre rolü istemek (yalnızca otomasyonun yönetici rolü TekSifre'de durur)
- Bölüm başkanını uygulamada elle işaretlemek — TekSifre'deki `BolumBaskani` + `department` okunur
- `SistemYoneticisi` rolüne uygulama yetkisi vermek; uygulama rolüne bir TekSifre rolüyle aynı adı vermek

## Proje iskeleti
Yığın seçimi grubundur. Paketin hazır olduğu yığınlar: ASP.NET Core 8+ (`referans/dotnet.md`) ve Node 20+
(Next.js, NestJS, Express — `referans/node.md`). Başka bir yığın seçilirse standart bir OpenID Connect istemci
kitaplığı kullanılır; kurallar aynıdır (Code + PKCE, gizli istemci, `sub` ile eşleme, back-channel logout).
