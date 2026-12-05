# Otomasyonunuzu TekSifre'ye skill ile bağlama

Bu kılavuz, otomasyonunu TekSifre'ye yapay zekâ aracı (Claude Code, Codex, Gemini CLI) yardımıyla bağlayacak
gruplar içindir. Yapay zekâ aracı kullanmayacaksanız: [Elle bağlama kılavuzu](elle-baglama.md).

## Özet (dersi yürüten hocalar için)

- **TekSifre** fakültedeki bütün otomasyonların ortak giriş sistemidir. Öğrenci ve personel bir kez girer, izinli
  olduğu bütün otomasyonlara parolasız geçer, çıkınca hepsinden çıkar.
- Her gruptan istenen: otomasyonunun girişini TekSifre'ye bağlamak. Otomasyonun iş kuralları ve ekranları değişmez.
- Otomasyon **kurum dışından** kullanıcı alıyorsa (dış başvurucu, iş yeri yetkilisi ...) o kullanıcılar için kendi
  girişi, kaydı ve şifre işlemleri **kalır**. Kullanıcılarının tamamı öğrenci ve personelse kendi girişi kaldırılır.
- Grup işi kendi bilgisayarında, **yerel bir TekSifre** ile yapar ve dener. Canlı sisteme kayıt en sonda, başvuruyla olur.
- Kurulum bir kez yapılır. Kurallar sonradan değişirse skill bunu kendisi fark eder ve kullanıcıya söyler.
- İş bittiğinde elde üç şey olur: bütün denetimleri geçen bir test çıktısı, projede bir entegrasyon raporu ve canlı
  kayıt başvurusu.

## 1. Skill nedir, ne yapar?

Skill, yapay zekâ aracınıza "bir otomasyon TekSifre'ye nasıl bağlanır" bilgisini veren bir kılavuz paketidir.
Kurduktan sonra aracınıza "Projemizi TekSifre'ye bağla" demeniz yeterlidir. Sırasıyla şunları yapar:

1. **Projenizi inceler:** dil, veritabanı, bugünkü giriş sistemi, roller, kimlerin kullandığı.
2. **Rapor yazar:** `docs/teksifre-entegrasyonu.md`. Neyin uyduğunu, neyin değişeceğini dosya ve satır numarasıyla gösterir.
3. **Size karar sorar:** hangi kullanıcı türleri girecek, kaydı olmayan kişi ne görecek, mevcut kullanıcılar neyle
   eşleşecek gibi. Siz cevaplamadan koda dokunmaz.
4. **Girişi bağlar:** ayrı bir dalda (`teksifre-entegrasyonu`) hazır paketle giriş, çıkış ve rol okumayı kurar.
5. **Yerelde kaydeder:** proje köküne `teksifre-istemci.json` yazar; yerel TekSifre bu dosyayı okuyup uygulamanızı tanır.
6. **Test eder:** test aracını çalıştırır, kalan denetimleri düzeltir.
7. **Başvuruyu hazırlar:** canlı kayıt formuna yapıştıracağınız metni verir.

Yapmadıkları:

- İş kurallarınıza (not hesaplama, başvuru akışı ...) dokunmaz.
- Siz istemeden commit ve push yapmaz, dışarıya (GitHub issue vb.) bir şey göndermez.
- Canlı TekSifre'ye kayıt yapmaz; onu yönetici yapar.

Yapay zekânın yazdığı kodu gözden geçirmek ve anlamak grubun sorumluluğundadır.

## 2. Kitte ne var?

Kit: https://github.com/SSO-Projects/teksifre-kit

| Parça | Ne işe yarar |
|---|---|
| Skill | Yapay zekâ aracına yol gösteren kılavuz ve ortak kurallar |
| Ortak kurallar | Roller, portlar, adlandırma, yerel giriş kuralı, "bitti" tanımı |
| ASP.NET Core paketi | .NET 8, 9, 10 için hazır giriş / çıkış / tek çıkış |
| Node.js paketi | Next.js, NestJS, Express için aynısı |
| Test aracı (`teksifre-dogrula`) | Entegrasyonu tek komutla uçtan uca dener |
| Yerel TekSifre | Kendi bilgisayarınızda çalışan deneme TekSifre'si (kurulum gerektirmez) |

## 3. Ön hazırlık

1. Projeniz bir **git deposunda** olsun ve çalışır durumda olsun.
2. **Node.js 20 ya da üzeri** kurulu olsun (test aracı için; projeniz Node olmasa da gerekir).
3. **Yerel TekSifre'yi çalıştırın:** [Releases](https://github.com/SSO-Projects/teksifre-kit/releases/latest)
   sayfasından işletim sisteminize uygun `TekSifre-yerel-*.zip` dosyasını indirin, açın, `baslat.cmd` (Windows) ya da
   `./baslat.sh` (macOS / Linux) çalıştırın. http://localhost:5000 adresinde açılır.

Demo kullanıcılar (hepsinin parolası `Demo2026!Sifre`):

| Kullanıcı adı | Kim |
|---|---|
| `231101001` | Öğrenci |
| `akademik1` | Akademik personel |
| `idari1` | İdari personel |
| `baskan1` | Akademik personel + bölüm başkanı |
| `yonetici` | TekSifre yöneticisi (panel: http://localhost:5000/yonetim) |

## 4. Kurulum

Kurulum bir kez yapılır. Kullandığınız araca göre birini uygulayın.

### Claude Code

Projenizin klasöründe Claude Code'u açıp şunları yazın:

```
/plugin marketplace add SSO-Projects/teksifre-kit
/plugin install teksifre@teksifre
```

Sonra otomatik güncellemeyi açın: `/plugin` → **Marketplaces** → `teksifre` → otomatik güncelleme. Bunu yaparsanız
kurallar değiştiğinde yeniden kurmanız gerekmez.

### Codex

Skill'i projenizin kökündeki `.agents/skills/` klasörüne açın:

```bash
# macOS / Linux / Git Bash
mkdir -p .agents/skills && curl -L -o teksifre-skill.zip https://github.com/SSO-Projects/teksifre-kit/releases/latest/download/teksifre-skill.zip && unzip -o teksifre-skill.zip -d .agents/skills && rm teksifre-skill.zip
```

```powershell
# Windows PowerShell
New-Item -ItemType Directory -Force .agents\skills | Out-Null; Invoke-WebRequest https://github.com/SSO-Projects/teksifre-kit/releases/latest/download/teksifre-skill.zip -OutFile teksifre-skill.zip -UseBasicParsing; Expand-Archive teksifre-skill.zip .agents\skills -Force; Remove-Item teksifre-skill.zip
```

Sonuç: `.agents/skills/teksifre-entegrasyon/SKILL.md`. Codex'i yeniden açın; `/skills` listesinde görünür.
Codex'e giriş yapmadan denetlemek için: `codex debug prompt-input x` çıktısında `teksifre-entegrasyon` adı geçmelidir.

### Gemini CLI

Gemini CLI da `.agents/skills/` klasörünü okur; yukarıdaki **Codex komutunun aynısı** çalışır. Ardından:

1. Proje klasörüne güvenin: Gemini CLI içinde `/trust`. Güvenilmeyen klasörde proje düzeyindeki
   (`.agents/skills/`) skill'ler yüklenmez.
2. `/skills list` ile `teksifre-entegrasyon` adını görün (görünmüyorsa `/skills reload`). Gemini'yi açmadan
   terminalden de bakabilirsiniz: `gemini skills list`.
3. Skill ilk kez devreye girerken Gemini onay ister; onaylayın.

Bütün projelerinizde kullanmak isterseniz zip yerine şu komut da olur. Kullanıcı düzeyine
(`~/.gemini/skills/`) kurar, `git` gerektirir, klasöre güvenmeyi gerektirmez:

```bash
gemini skills install https://github.com/SSO-Projects/teksifre-kit.git --path plugins/teksifre/skills/teksifre-entegrasyon
```

> Denenenler (05.12.2026, Windows): Gemini CLI 0.72.0 ile `.agents/skills/` klasöründen tanıma, `gemini skills list`
> ve `gemini skills install`; Codex CLI 0.174.0 ile `.agents/skills/` klasöründen tanıma. Oturum içi komutlar
> (`/trust`, `/skills`) ve ilk kullanımdaki onay adımı **denenmedi**. Takılırsanız aşağıdaki "Başka bir araç" yolunu
> kullanın.

### Başka bir araç (Cursor, Copilot ...)

Skill düz Markdown dosyalarıdır. Codex komutuyla `.agents/skills/` altına açın ve aracınıza şunu söyleyin:

> `.agents/skills/teksifre-entegrasyon/SKILL.md` dosyasını oku ve oradaki adımlara göre projemizi TekSifre'ye bağla.

## 5. Kullanım

Yerel TekSifre açıkken, projenizin klasöründe aracınıza şunu yazın:

> Projemizi TekSifre'ye bağla.

Proje yeni başlıyorsa: "Projemizi baştan TekSifre'ye göre kur."

Size sorulacak tipik kararlar:

- Uygulamaya hangi kullanıcı türleri girebilir (öğrenci, akademik, idari)?
- Kurum dışı kullanıcınız var mı? Varsa hangi roller onlara aittir?
- Uygulamada kaydı ya da rolü olmayan biri girerse ne görsün?
- Mevcut kullanıcılar ilk girişte neyle eşleşsin (öğrenci / sicil numarası, e-posta)?
- TekSifre'nin vermediği zorunlu bilgiler (telefon vb.) nasıl alınsın?

Bilmeniz gereken iki kural (ayrıntı: [ortak kurallar](../plugins/teksifre/skills/teksifre-entegrasyon/referans/kurallar.md)):

- **Roller:** TekSifre yalnızca kişinin kim olduğunu söyler (kullanıcı türü, bölüm başkanlığı ve otomasyonunuzun tek
  yönetici rolü). Diğer bütün roller (komisyon üyesi, danışman ...) uygulamanızda kalır ve kendi panelinizden verilir.
- **Yerel giriş:** yalnızca kurum dışı kullanıcınız varsa kalır. Öğrenci ve personel her durumda TekSifre ile girer.

## 6. Bitince ne olur?

1. **Test geçer.** Proje kökünde:
   ```bash
   node teksifre-dogrula.mjs teksifre-istemci.json
   ```
   Dokuz denetimin tamamı geçmelidir (giriş, oturum, tek çıkış, uygulamadan çıkış, izinsiz kullanıcının reddi ...).
2. **Rapor projede durur:** `docs/teksifre-entegrasyonu.md`, sonunda test sonucuyla.
3. **Değişiklikler ayrı daldadır:** `teksifre-entegrasyonu`. Gözden geçirip kendi ana dalınıza siz birleştirirsiniz.
4. **Canlı kayıt başvurusu açarsınız:** kit deposunda **Issues → New issue → Canlı kayıt**. Skill'in hazırladığı
   metni yapıştırırsınız. Otomasyonunuzun yönetici rolü için ayrıca **Yeni rol** formu.
5. **Yönetici canlıya kaydeder** ve canlı istemci sırrını size güvenli bir kanaldan iletir. Sır depoya yazılmaz;
   sunucuda ortam değişkeni olarak durur.

## 7. Güncelleme

Skill her çalıştığında güncel olup olmadığına kendisi bakar; eskiyse neyin değiştiğini ve nasıl güncelleneceğini söyler.

- **Claude Code:** otomatik güncelleme açıksa bir şey yapmanız gerekmez. Elle: `/plugin marketplace update teksifre`,
  sonra `/plugin` → **Installed** → `teksifre` → **Update now**, sonra `/reload-plugins`.
- **Codex, Gemini CLI, diğerleri:** 4. bölümdeki kurulum komutunu yeniden çalıştırın (üzerine yazar).

Değişiklik özeti: [surum.json](../surum.json).

## 8. Sorun olursa

| Belirti | Çözüm |
|---|---|
| Skill "yerel TekSifre çalışmıyor" diyor | `baslat.cmd` penceresi açık mı? http://localhost:5000 açılıyor mu? |
| Test: "istemcisini tanımıyor" | TekSifre'yi json ile yeniden başlatın: `baslat.cmd <proje>\teksifre-istemci.json` |
| Test: "dönüş adresi kayıtlı değil" | json'daki adres ile uygulamanın gönderdiği adres birebir aynı olmalı (port, `http`, sondaki `/`) |
| Girişten sonra oturum açılmıyor | `localhost` ile `127.0.0.1` farklı sayılır; her yerde `localhost` kullanın |
| Docker'da doğrulama hatası | Yerel denemede uygulamayı Docker'sız çalıştırın |

Diğer hatalar: [test aracı kılavuzu](../arac/README.md). Çözemediğiniz durumda kit deposunda issue açın; rapor
dosyanızı ve test çıktısını ekleyin. İstemci sırrı gibi gizli bilgileri issue'ya yazmayın.
