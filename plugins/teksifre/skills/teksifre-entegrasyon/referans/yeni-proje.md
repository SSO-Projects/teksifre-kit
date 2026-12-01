# Yol C — Yeni projeyi baştan TekSifre'ye göre kurma

En ucuz yol: giriş sistemi hiç yazılmaz.

## Yapılacaklar
- Kullanıcı tablosu baştan: `Id` (uygulama içi), `ExternalSubject` (TekSifre `sub`, benzersiz, zorunlu), ad, unvan,
  e-posta, bölüm adı, öğrenci/personel no, `CreatedAt`, `LastLoginAt`. Parola alanı **yok**.
- Kullanıcı ilk girişte otomatik oluşturulur (JIT); her girişte ad/unvan/bölüm güncellenir.
- Yetki: TekSifre rolleri + paketin rol eşlemesi. Uygulama içinde yalnızca kayda özgü atamalar tutulur
  (ör. `BasvuruHakemi(basvuruId, kullaniciId)`).
- TekSifre'nin vermediği zorunlu bilgiler için profil tamamlama ekranı.
- Ayrı arayüz varsa oturum `/api/auth/me` ile öğrenilir; token tarayıcıya gelmez.
- Yerel deneme kullanıcıları `teksifre-istemci.json` → `demoKullanicilar`.

## Yapılmayacaklar
- Giriş formu, kayıt ekranı, parola tablosu/hash, "şifremi unuttum", e-posta doğrulama
- Kendi JWT'nizi üretmek, `localStorage`'da token
- Kendi rol yönetim ekranı (kurumsal görevler için) — TekSifre'den gelir
- `SistemYoneticisi` rolüne uygulama yetkisi vermek

## Proje iskeleti
Yığın seçimi grubundur. Paketin hazır olduğu yığınlar: ASP.NET Core 8+ (`referans/dotnet.md`) ve Node 20+
(Next.js, NestJS, Express — `referans/node.md`). Başka bir yığın seçilirse standart bir OpenID Connect istemci
kitaplığı kullanılır; kurallar aynıdır (Code + PKCE, gizli istemci, `sub` ile eşleme, back-channel logout).
