# TekSifre Kiti

Selçuk Üniversitesi otomasyonlarını **TekSifre** tek oturum açma sistemine bağlamak için gereken her şey.
TekSifre'ye bağlanan bir uygulamada öğrenci ve personel TekSifre ile bir kez girer, izinli olduğu bütün otomasyonlara
parolasız geçer, çıkınca hepsinden çıkar. Otomasyonunuz **kurum dışından** kullanıcı alıyorsa (dış başvurucu, iş yeri
yetkilisi ...) onlar için kendi girişiniz, kaydınız ve şifre işlemleriniz kalır.

**Kılavuzlar:** [Skill ile bağlama](docs/skill-ile-baglama.md) (Claude Code, Codex, Gemini CLI) ·
[Elle bağlama](docs/elle-baglama.md) (skill ve hazır paket olmadan)

## Hızlı başlangıç (3 adım)

**1. TekSifre'yi bilgisayarınızda çalıştırın.**
[Releases](https://github.com/SSO-Projects/teksifre-kit/releases/latest) sayfasından işletim sisteminize uygun
`TekSifre-yerel-*.zip` dosyasını indirin, açın, `baslat.cmd` (Windows) ya da `./baslat.sh` (macOS/Linux) çalıştırın.
TekSifre http://localhost:5000 adresinde demo kullanıcılarla açılır (parola `Demo2026!Sifre`). .NET kurulumu gerekmez.

**2. Skill'i yapay zekâ aracınıza tanıtın** (bir kez):

*Claude Code* — projenizin klasöründe:

```
/plugin marketplace add SSO-Projects/teksifre-kit
/plugin install teksifre@teksifre
```

Ardından otomatik güncellemeyi açın (kurallar değişince yeniden kurmanız gerekmesin):
`/plugin` → **Marketplaces** → `teksifre` → otomatik güncelleme.

*Codex* — [Releases](https://github.com/SSO-Projects/teksifre-kit/releases/latest) sayfasından `teksifre-skill.zip`
dosyasını indirip projenizin kökündeki `.agents/skills/` klasörüne açın:

```bash
# macOS / Linux / Git Bash
mkdir -p .agents/skills && curl -L -o teksifre-skill.zip https://github.com/SSO-Projects/teksifre-kit/releases/latest/download/teksifre-skill.zip && unzip -o teksifre-skill.zip -d .agents/skills && rm teksifre-skill.zip
```

```powershell
# Windows PowerShell
New-Item -ItemType Directory -Force .agents\skills | Out-Null; Invoke-WebRequest https://github.com/SSO-Projects/teksifre-kit/releases/latest/download/teksifre-skill.zip -OutFile teksifre-skill.zip -UseBasicParsing; Expand-Archive teksifre-skill.zip .agents\skills -Force; Remove-Item teksifre-skill.zip
```

Sonuç: `.agents/skills/teksifre-entegrasyon/SKILL.md`. Codex'i yeniden açın; `/skills` listesinde görünür,
`$teksifre-entegrasyon` ile de çağrılabilir. (Bütün projelerinizde kullanmak için `~/.agents/skills/` altına açın.)

*Başka bir araç* ya da araçsız: aynı adımlar [skill dosyasında](plugins/teksifre/skills/teksifre-entegrasyon/SKILL.md)
düz bir kılavuz olarak duruyor.

**3. İsteyin:**

> Projemizi TekSifre'ye bağla.

Yapay zekâ projenizi inceler, `docs/teksifre-entegrasyonu.md` raporunu yazar, size birkaç karar sorar, ardından ayrı
bir dalda girişi bağlar, `teksifre-istemci.json` dosyasını oluşturur ve test aracını çalıştırır. Proje yeni başlıyorsa
"Projemizi baştan TekSifre'ye göre kur" deyin.

Skill her çalıştığında güncel olup olmadığını kendisi denetler; eskiyse neyin değiştiğini ve nasıl güncelleneceğini söyler.

## Güncelleme

Kurallar değişebilir. Değişiklik özeti: [surum.json](surum.json).

- *Claude Code:* `/plugin marketplace update teksifre`, sonra `/plugin` → **Installed** → `teksifre` → **Update now**,
  sonra `/reload-plugins`. Otomatik güncelleme açıksa bunlara gerek kalmaz.
- *Codex ve diğerleri:* 2. adımdaki kurulum komutunu yeniden çalıştırın.

## Bitti mi?

```bash
node teksifre-dogrula.mjs teksifre-istemci.json
```

Bütün denetimler geçtiyse **Issues → New issue → Canlı kayıt** formunu doldurun. Yeni bir rol gerekiyorsa
**Yeni rol** formu. Canlı TekSifre'ye kaydı yönetici yapar.

## Kitte ne var?

| Klasör | İçerik |
|---|---|
| [plugins/teksifre](plugins/teksifre/skills/teksifre-entegrasyon/SKILL.md) | Skill ve başvuru dosyaları (Claude Code eklentisi; Codex için `teksifre-skill.zip`) |
| [kurallar](plugins/teksifre/skills/teksifre-entegrasyon/referans/kurallar.md) | Ortak kurallar: portlar, roller, adlandırma, yerel giriş, "bitti" tanımı |
| [karma giriş](plugins/teksifre/skills/teksifre-entegrasyon/referans/karma-giris.md) | Kurum dışı kullanıcısı olan otomasyonlar için yerel giriş kuralları |
| [paketler/dotnet](paketler/dotnet/TekSifre.Client.AspNetCore/README.md) | ASP.NET Core paketi |
| [paketler/node](paketler/node/teksifre-client/README.md) | Node.js / Next.js / NestJS paketi |
| [arac](arac/README.md) | Kendi kendine test aracı (`teksifre-dogrula.mjs`) |
| [sema](sema/ornek-teksifre-istemci.json) | `teksifre-istemci.json` biçimi ve örneği |

## Kit bakımı (yöneticiler için)

```powershell
# Sürüm dosyalarını hazırla (testler + paketler + her platform için yerel TekSifre)
.\scripts\surum-hazirla.ps1 -TekSifreYolu ..\sso
# Yayınla
gh release create v0.3.0 cikti/* --title "v0.3.0" --notes "..."
```

**Her kural / skill değişikliğinde** `surum.json` içindeki `skill` sürümünü yükseltin ve `degisiklikler` listesinin
başına özet ekleyin; sonra `node scripts/referanslari-esitle.mjs` çalıştırın (sürümü `plugin.json` ve `SKILL.md`'ye
yazar). Sürüm yükseltilmezse eklentiyi kurmuş kişiler yeni içeriği **almaz**. Codex kullananlar zip'i son Release'ten
indirdiği için her skill değişikliğinde yeni Release de gerekir.

Paket README'si değişince `node scripts/referanslari-esitle.mjs` çalıştırın (skill'deki kopyaları günceller).

## Lisans

Telif Hakkı (c) 2026 SSO-Projects. **Tüm hakları saklıdır.** Selçuk Üniversitesi Bilgisayar Mühendisliği Uygulaması
dersi kapsamında TekSifre'ye bağlanan otomasyonları geliştiren gruplara, kiti kendi otomasyonlarını bağlamak ve
denemek amacıyla sınırlı kullanım izni verilir. Ayrıntılar: [LICENSE](LICENSE).
