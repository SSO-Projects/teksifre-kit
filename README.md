# TekSifre Kiti

SelÃ§uk Ãœniversitesi otomasyonlarÄ±nÄ± **TekSifre** tek oturum aÃ§ma sistemine baÄŸlamak iÃ§in gereken her ÅŸey.
TekSifre'ye baÄŸlanan bir uygulamada Ã¶ÄŸrenci ve personel TekSifre ile bir kez girer, izinli olduÄŸu bÃ¼tÃ¼n otomasyonlara
parolasÄ±z geÃ§er, Ã§Ä±kÄ±nca hepsinden Ã§Ä±kar. Otomasyonunuz **kurum dÄ±ÅŸÄ±ndan** kullanÄ±cÄ± alÄ±yorsa (dÄ±ÅŸ baÅŸvurucu, iÅŸ yeri
yetkilisi ...) onlar iÃ§in kendi giriÅŸiniz, kaydÄ±nÄ±z ve ÅŸifre iÅŸlemleriniz kalÄ±r.

**KÄ±lavuzlar:** [Skill ile baÄŸlama](docs/skill-ile-baglama.md) (Claude Code, Codex, Gemini CLI) Â·
[Elle baÄŸlama](docs/elle-baglama.md) (skill ve hazÄ±r paket olmadan)

## HÄ±zlÄ± baÅŸlangÄ±Ã§ (3 adÄ±m)

**1. TekSifre'yi bilgisayarÄ±nÄ±zda Ã§alÄ±ÅŸtÄ±rÄ±n.**
[Releases](https://github.com/SSO-Projects/teksifre-kit/releases/latest) sayfasÄ±ndan iÅŸletim sisteminize uygun
`TekSifre-yerel-*.zip` dosyasÄ±nÄ± indirin, aÃ§Ä±n, `baslat.cmd` (Windows) ya da `./baslat.sh` (macOS/Linux) Ã§alÄ±ÅŸtÄ±rÄ±n.
TekSifre http://localhost:5000 adresinde demo kullanÄ±cÄ±larla aÃ§Ä±lÄ±r (parola `Demo2026!Sifre`). .NET kurulumu gerekmez.

**2. Skill'i yapay zekÃ¢ aracÄ±nÄ±za tanÄ±tÄ±n** (bir kez):

*Claude Code* â€” projenizin klasÃ¶rÃ¼nde:

```
/plugin marketplace add SSO-Projects/teksifre-kit
/plugin install teksifre@teksifre
```

ArdÄ±ndan otomatik gÃ¼ncellemeyi aÃ§Ä±n (kurallar deÄŸiÅŸince yeniden kurmanÄ±z gerekmesin):
`/plugin` â†’ **Marketplaces** â†’ `teksifre` â†’ otomatik gÃ¼ncelleme.

*Codex* â€” [Releases](https://github.com/SSO-Projects/teksifre-kit/releases/latest) sayfasÄ±ndan `teksifre-skill.zip`
dosyasÄ±nÄ± indirip projenizin kÃ¶kÃ¼ndeki `.agents/skills/` klasÃ¶rÃ¼ne aÃ§Ä±n:

```bash
# macOS / Linux / Git Bash
mkdir -p .agents/skills && curl -L -o teksifre-skill.zip https://github.com/SSO-Projects/teksifre-kit/releases/latest/download/teksifre-skill.zip && unzip -o teksifre-skill.zip -d .agents/skills && rm teksifre-skill.zip
```

```powershell
# Windows PowerShell
New-Item -ItemType Directory -Force .agents\skills | Out-Null; Invoke-WebRequest https://github.com/SSO-Projects/teksifre-kit/releases/latest/download/teksifre-skill.zip -OutFile teksifre-skill.zip -UseBasicParsing; Expand-Archive teksifre-skill.zip .agents\skills -Force; Remove-Item teksifre-skill.zip
```

SonuÃ§: `.agents/skills/teksifre-entegrasyon/SKILL.md`. Codex'i yeniden aÃ§Ä±n; `/skills` listesinde gÃ¶rÃ¼nÃ¼r,
`$teksifre-entegrasyon` ile de Ã§aÄŸrÄ±labilir. (BÃ¼tÃ¼n projelerinizde kullanmak iÃ§in `~/.agents/skills/` altÄ±na aÃ§Ä±n.)

*BaÅŸka bir araÃ§* ya da araÃ§sÄ±z: aynÄ± adÄ±mlar [skill dosyasÄ±nda](plugins/teksifre/skills/teksifre-entegrasyon/SKILL.md)
dÃ¼z bir kÄ±lavuz olarak duruyor.

**3. Ä°steyin:**

> Projemizi TekSifre'ye baÄŸla.

Yapay zekÃ¢ projenizi inceler, `docs/teksifre-entegrasyonu.md` raporunu yazar, size birkaÃ§ karar sorar, ardÄ±ndan ayrÄ±
bir dalda giriÅŸi baÄŸlar, `teksifre-istemci.json` dosyasÄ±nÄ± oluÅŸturur ve test aracÄ±nÄ± Ã§alÄ±ÅŸtÄ±rÄ±r. Proje yeni baÅŸlÄ±yorsa
"Projemizi baÅŸtan TekSifre'ye gÃ¶re kur" deyin.

Skill her Ã§alÄ±ÅŸtÄ±ÄŸÄ±nda gÃ¼ncel olup olmadÄ±ÄŸÄ±nÄ± kendisi denetler; eskiyse neyin deÄŸiÅŸtiÄŸini ve nasÄ±l gÃ¼ncelleneceÄŸini sÃ¶yler.

## GÃ¼ncelleme

Kurallar deÄŸiÅŸebilir. DeÄŸiÅŸiklik Ã¶zeti: [surum.json](surum.json).

- *Claude Code:* `/plugin marketplace update teksifre`, sonra `/plugin` â†’ **Installed** â†’ `teksifre` â†’ **Update now**,
  sonra `/reload-plugins`. Otomatik gÃ¼ncelleme aÃ§Ä±ksa bunlara gerek kalmaz.
- *Codex ve diÄŸerleri:* 2. adÄ±mdaki kurulum komutunu yeniden Ã§alÄ±ÅŸtÄ±rÄ±n.

## Bitti mi?

```bash
node teksifre-dogrula.mjs teksifre-istemci.json
```

BÃ¼tÃ¼n denetimler geÃ§tiyse **Issues â†’ New issue â†’ CanlÄ± kayÄ±t** formunu doldurun. Yeni bir rol gerekiyorsa
**Yeni rol** formu. CanlÄ± TekSifre'ye kaydÄ± yÃ¶netici yapar.

## Kitte ne var?

| KlasÃ¶r | Ä°Ã§erik |
|---|---|
| [plugins/teksifre](plugins/teksifre/skills/teksifre-entegrasyon/SKILL.md) | Skill ve baÅŸvuru dosyalarÄ± (Claude Code eklentisi; Codex iÃ§in `teksifre-skill.zip`) |
| [kurallar](plugins/teksifre/skills/teksifre-entegrasyon/referans/kurallar.md) | Ortak kurallar: portlar, roller, adlandÄ±rma, yerel giriÅŸ, "bitti" tanÄ±mÄ± |
| [karma giriÅŸ](plugins/teksifre/skills/teksifre-entegrasyon/referans/karma-giris.md) | Kurum dÄ±ÅŸÄ± kullanÄ±cÄ±sÄ± olan otomasyonlar iÃ§in yerel giriÅŸ kurallarÄ± |
| [paketler/dotnet](paketler/dotnet/TekSifre.Client.AspNetCore/README.md) | ASP.NET Core paketi |
| [paketler/node](paketler/node/teksifre-client/README.md) | Node.js / Next.js / NestJS paketi |
| [arac](arac/README.md) | Kendi kendine test aracÄ± (`teksifre-dogrula.mjs`) |
| [sema](sema/ornek-teksifre-istemci.json) | `teksifre-istemci.json` biÃ§imi ve Ã¶rneÄŸi |

## Kit bakÄ±mÄ± (yÃ¶neticiler iÃ§in)

```powershell
# SÃ¼rÃ¼m dosyalarÄ±nÄ± hazÄ±rla (testler + paketler + her platform iÃ§in yerel TekSifre)
.\scripts\surum-hazirla.ps1 -TekSifreYolu ..\sso
# YayÄ±nla
gh release create v0.4.0 cikti/* --title "v0.4.0" --notes "..."
```

**Her kural / skill deÄŸiÅŸikliÄŸinde** `surum.json` iÃ§indeki `skill` sÃ¼rÃ¼mÃ¼nÃ¼ yÃ¼kseltin ve `degisiklikler` listesinin
baÅŸÄ±na Ã¶zet ekleyin; sonra `node scripts/referanslari-esitle.mjs` Ã§alÄ±ÅŸtÄ±rÄ±n (sÃ¼rÃ¼mÃ¼ `plugin.json` ve `SKILL.md`'ye
yazar). SÃ¼rÃ¼m yÃ¼kseltilmezse eklentiyi kurmuÅŸ kiÅŸiler yeni iÃ§eriÄŸi **almaz**. Codex kullananlar zip'i son Release'ten
indirdiÄŸi iÃ§in her skill deÄŸiÅŸikliÄŸinde yeni Release de gerekir.

Paket README'si deÄŸiÅŸince `node scripts/referanslari-esitle.mjs` Ã§alÄ±ÅŸtÄ±rÄ±n (skill'deki kopyalarÄ± gÃ¼nceller).

## Lisans

Telif HakkÄ± (c) 2026 SSO-Projects. **TÃ¼m haklarÄ± saklÄ±dÄ±r.** SelÃ§uk Ãœniversitesi Bilgisayar MÃ¼hendisliÄŸi UygulamasÄ±
dersi kapsamÄ±nda TekSifre'ye baÄŸlanan otomasyonlarÄ± geliÅŸtiren gruplara, kiti kendi otomasyonlarÄ±nÄ± baÄŸlamak ve
denemek amacÄ±yla sÄ±nÄ±rlÄ± kullanÄ±m izni verilir. AyrÄ±ntÄ±lar: [LICENSE](LICENSE).
