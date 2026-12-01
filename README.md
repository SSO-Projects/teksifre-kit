# TekSifre Kiti

Selçuk Üniversitesi otomasyonlarını **TekSifre** tek oturum açma sistemine bağlamak için gereken her şey.
TekSifre'ye bağlanan bir uygulamada kullanıcı kendi giriş ekranınızı görmez: TekSifre ile bir kez girer,
izinli olduğu bütün otomasyonlara parolasız geçer, çıkınca hepsinden çıkar.

## Hızlı başlangıç (3 adım)

**1. TekSifre'yi bilgisayarınızda çalıştırın.**
[Releases](https://github.com/SSO-Projects/teksifre-kit/releases/latest) sayfasından işletim sisteminize uygun
`TekSifre-yerel-*.zip` dosyasını indirin, açın, `baslat.cmd` (Windows) ya da `./baslat.sh` (macOS/Linux) çalıştırın.
TekSifre http://localhost:5000 adresinde demo kullanıcılarla açılır (parola `Demo2026!Sifre`). .NET kurulumu gerekmez.

**2. Claude Code'a kiti tanıtın** (projenizin klasöründe, bir kez):

```
/plugin marketplace add SSO-Projects/teksifre-kit
/plugin install teksifre@teksifre
```

**3. İsteyin:**

> Projemizi TekSifre'ye bağla.

Claude projenizi inceler, `docs/teksifre-entegrasyonu.md` raporunu yazar, size birkaç karar sorar, ardından ayrı bir
dalda girişi bağlar, `teksifre-istemci.json` dosyasını oluşturur ve test aracını çalıştırır. Proje yeni başlıyorsa
"Projemizi baştan TekSifre'ye göre kur" deyin.

Claude Code kullanmıyorsanız aynı adımlar
[skill dosyasında](plugins/teksifre/skills/teksifre-entegrasyon/SKILL.md) düz bir kılavuz olarak duruyor.

## Bitti mi?

```bash
node teksifre-dogrula.mjs teksifre-istemci.json
```

Bütün denetimler geçtiyse **Issues → New issue → Canlı kayıt** formunu doldurun. Yeni bir rol gerekiyorsa
**Yeni rol** formu. Canlı TekSifre'ye kaydı yönetici yapar.

## Kitte ne var?

| Klasör | İçerik |
|---|---|
| [plugins/teksifre](plugins/teksifre/skills/teksifre-entegrasyon/SKILL.md) | Claude Code skill'i ve başvuru dosyaları |
| [kurallar](plugins/teksifre/skills/teksifre-entegrasyon/referans/kurallar.md) | Ortak kurallar: portlar, roller, adlandırma, "bitti" tanımı |
| [paketler/dotnet](paketler/dotnet/TekSifre.Client.AspNetCore/README.md) | ASP.NET Core paketi |
| [paketler/node](paketler/node/teksifre-client/README.md) | Node.js / Next.js / NestJS paketi |
| [arac](arac/README.md) | Kendi kendine test aracı (`teksifre-dogrula.mjs`) |
| [sema](sema/ornek-teksifre-istemci.json) | `teksifre-istemci.json` biçimi ve örneği |

## Kit bakımı (yöneticiler için)

```powershell
# Sürüm dosyalarını hazırla (testler + paketler + her platform için yerel TekSifre)
.\scripts\surum-hazirla.ps1 -TekSifreYolu ..\sso
# Yayınla
gh release create v0.1.0 cikti/* --title "v0.1.0" --notes "..."
```

Paket README'si değişince `node scripts/referanslari-esitle.mjs` çalıştırın (skill'deki kopyaları günceller).

## Lisans

Telif Hakkı (c) 2026 SSO-Projects. **Tüm hakları saklıdır.** Selçuk Üniversitesi Bilgisayar Mühendisliği Uygulaması
dersi kapsamında TekSifre'ye bağlanan otomasyonları geliştiren gruplara, kiti kendi otomasyonlarını bağlamak ve
denemek amacıyla sınırlı kullanım izni verilir. Ayrıntılar: [LICENSE](LICENSE).
