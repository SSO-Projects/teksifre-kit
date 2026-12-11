# Bir kit sürümünün dosyalarını cikti/ klasörüne hazırlar (yayınlamaz).
#   .\scripts\surum-hazirla.ps1 -TekSifreYolu ..\sso [-Rid win-x64,linux-x64,osx-arm64] [-TestleriAtla]
# Çıktılar (GitHub Release'e elle ya da gh release create ile yüklenir):
#   TekSifre.Client.AspNetCore.<sürüm>.nupkg, teksifre-client-<sürüm>.tgz, teksifre-dogrula.mjs, teksifre-skill.zip,
#   TekSifre-yerel-<rid>.zip (her platform için, .NET kurulumu gerektirmez)
param(
    [Parameter(Mandatory = $true)][string]$TekSifreYolu,
    [string[]]$Rid = @('win-x64', 'linux-x64', 'osx-arm64'),
    [switch]$TestleriAtla
)

# Yerel komutlar (npm, dotnet) bilgi notlarını stderr'e yazar; Windows PowerShell 5.1 bunları hata sayar.
# Bu yüzden 'Continue' kullanılır ve her adımın sonucu çıkış koduyla denetlenir.
$ErrorActionPreference = 'Continue'
$kit = Split-Path -Parent $PSScriptRoot
$cikti = Join-Path $kit 'cikti'
$gecici = Join-Path $kit '.gecici'
$TekSifreYolu = (Resolve-Path $TekSifreYolu).Path

# Zip'ler Windows'un kendi tar'ı (bsdtar) ile üretilir. PATH'te başka bir tar (Git Bash'in GNU tar'ı) öndeyse
# '-a ... .zip' zip değil TAR üretir ve kurulum komutları (Expand-Archive, unzip) dosyayı açamaz.
$tar = Join-Path $env:SystemRoot 'System32\tar.exe'
if (-not (Test-Path $tar)) { throw "Windows tar bulunamadı: $tar" }
function Assert-Zip([string]$yol) {
    $b = [IO.File]::ReadAllBytes($yol)
    if ($b.Length -lt 4 -or $b[0] -ne 0x50 -or $b[1] -ne 0x4B) { throw "$yol bir zip dosyası değil (ilk baytlar PK değil)." }
}


function Invoke-Adim([string]$ad, [scriptblock]$is) {
    Write-Host "== $ad" -ForegroundColor Cyan
    & $is
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "$ad başarısız (çıkış kodu $LASTEXITCODE)" }
}

Remove-Item -Recurse -Force $cikti, $gecici -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $cikti, $gecici | Out-Null

Invoke-Adim 'Skill referanslarını eşitle' { node (Join-Path $kit 'scripts/referanslari-esitle.mjs') }

if (-not $TestleriAtla) {
    Invoke-Adim '.NET paket testleri' { dotnet test (Join-Path $kit 'paketler/dotnet/TekSifre.Client.AspNetCore.Tests') -v q }
    Invoke-Adim 'Node paket testleri' { Push-Location (Join-Path $kit 'paketler/node/teksifre-client'); try { npm ci --no-audit --no-fund; npm test } finally { Pop-Location } }
}

# Eski Release çıktıları silinir: önbellekten gelen DLL'ler derleyen bilgisayarın klasör yolunu taşıyabilir.
Get-ChildItem -Path (Join-Path $kit 'paketler/dotnet'), (Join-Path $TekSifreYolu 'src') -Directory -Recurse -Include Release -ErrorAction SilentlyContinue |
    Where-Object { $_.Parent.Name -in 'bin', 'obj' } | Remove-Item -Recurse -Force

Invoke-Adim '.NET paketi (nupkg)' { dotnet pack (Join-Path $kit 'paketler/dotnet/TekSifre.Client.AspNetCore') -c Release -o $cikti -v q -p:ContinuousIntegrationBuild=true -p:DebugType=none }
Invoke-Adim 'Node paketi (tgz)' { Push-Location (Join-Path $kit 'paketler/node/teksifre-client'); try { npm pack --pack-destination $cikti } finally { Pop-Location } }
Copy-Item (Join-Path $kit 'arac/teksifre-dogrula.mjs') $cikti
# Codex ve diğer araçlar için skill klasörü: .agents/skills/ altına açılınca teksifre-entegrasyon/SKILL.md oluşur.
Invoke-Adim 'Skill zip' { & $tar -a -c -f (Join-Path $cikti 'teksifre-skill.zip') -C (Join-Path $kit 'plugins/teksifre/skills') teksifre-entegrasyon }
Assert-Zip (Join-Path $cikti 'teksifre-skill.zip')

$baslatCmd = @'
@echo off
rem TekSifre (yerel deneme). Kullanim: baslat.cmd [teksifre-istemci.json ...]
rem Klasor ve dosya yollari, shift ve cd'den ONCE cozulur (shift %0'i da kaydirir).
setlocal
set "KLASOR=%~dp0"
set "DOSYALAR="
:dongu
if "%~1"=="" goto calistir
if defined DOSYALAR (set "DOSYALAR=%DOSYALAR%;%~f1") else (set "DOSYALAR=%~f1")
shift
goto dongu
:calistir
cd /d "%KLASOR%"
set ASPNETCORE_ENVIRONMENT=Development
set ASPNETCORE_URLS=http://localhost:5000
set TekSifre__SeedDemoData=true
echo TekSifre http://localhost:5000 adresinde aciliyor. Demo parolasi: Demo2026!Sifre  (durdurmak icin Ctrl+C)
if defined DOSYALAR ("%KLASOR%TekSifre.IdP.exe" --istemci "%DOSYALAR%") else ("%KLASOR%TekSifre.IdP.exe")
pause
'@

$baslatSh = @'
#!/usr/bin/env sh
# TekSifre (yerel deneme). Kullanım: ./baslat.sh [teksifre-istemci.json ...]
BASLANGIC="$(pwd)"
cd "$(dirname "$0")" || exit 1
export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5000 TekSifre__SeedDemoData=true
DOSYALAR=""
for f in "$@"; do
  case "$f" in /*) yol="$f" ;; *) yol="$BASLANGIC/$f" ;; esac
  DOSYALAR="${DOSYALAR:+$DOSYALAR;}$yol"
done
echo "TekSifre http://localhost:5000 adresinde açılıyor. Demo parolası: Demo2026!Sifre (durdurmak için Ctrl+C)"
if [ -n "$DOSYALAR" ]; then exec ./TekSifre.IdP --istemci "$DOSYALAR"; else exec ./TekSifre.IdP; fi
'@

$beniOku = @'
TekSifre — yerel deneme sürümü
==============================
Bu klasör, otomasyonunuzu kendi bilgisayarınızda TekSifre'ye bağlayıp denemeniz içindir. .NET kurulumu gerekmez.

Çalıştırma
  Windows : baslat.cmd  C:\projeniz\teksifre-istemci.json
  macOS   : ./baslat.sh /projeniz/teksifre-istemci.json   (ilk seferde: chmod +x baslat.sh TekSifre.IdP)
  Linux   : ./baslat.sh /projeniz/teksifre-istemci.json

  TekSifre http://localhost:5000 adresinde açılır. json dosyası verilirse uygulamanız, yeni roller ve deneme
  kullanıcıları otomatik kaydedilir (json'u değiştirince TekSifre'yi yeniden başlatın).
  json dosyalarını "istemciler" klasörüne koymak da aynı işi görür.

Demo kullanıcılar (parola: Demo2026!Sifre)
  yonetici   Sistem yöneticisi (yönetim paneli: http://localhost:5000/yonetim)
  231101001  Öğrenci
  akademik1  Akademik personel
  idari1     İdari personel
  baskan1    Akademik personel + Bölüm başkanı (iki rollü)

Veriler App_Data klasöründedir; sıfırlamak için TekSifre kapalıyken App_Data klasörünü silin.
Bu sürüm yalnızca yerel deneme içindir: herkesçe bilinen parolalarla gelir, sunucuya kurulmaz.
'@

foreach ($r in $Rid) {
    $hedef = Join-Path $gecici "TekSifre-yerel-$r"
    Invoke-Adim "TekSifre yerel ($r)" {
        dotnet publish (Join-Path $TekSifreYolu 'src/TekSifre.IdP') -c Release -r $r --self-contained true -o $hedef -v q -p:DebugType=none -p:ContinuousIntegrationBuild=true
    }
    Set-Content -Path (Join-Path $hedef 'baslat.cmd') -Value $baslatCmd -Encoding ascii
    [IO.File]::WriteAllText((Join-Path $hedef 'baslat.sh'), $baslatSh.Replace("`r`n", "`n"))
    [IO.File]::WriteAllText((Join-Path $hedef 'BENIOKU.txt'), $beniOku, [Text.UTF8Encoding]::new($true))
    $istemciler = New-Item -ItemType Directory -Force (Join-Path $hedef 'istemciler')
    [IO.File]::WriteAllText((Join-Path $istemciler 'BENIOKU.txt'), "Bu klasöre konan *.json (teksifre-istemci.json biçiminde) dosyaları TekSifre açılırken otomatik kaydedilir.`r`n", [Text.UTF8Encoding]::new($true))
    Remove-Item -Recurse -Force (Join-Path $hedef 'App_Data') -ErrorAction SilentlyContinue
    # Compress-Archive ve .NET Framework ZipFile (PowerShell 5.1) yolları ters eğik çizgiyle yazar; macOS/Linux'ta
    # klasörler açılmaz. Windows 10+ ile gelen tar (bsdtar) '/' kullanır.
    Invoke-Adim "Zip ($r)" { & $tar -a -c -f (Join-Path $cikti "TekSifre-yerel-$r.zip") -C $hedef . }
    Assert-Zip (Join-Path $cikti "TekSifre-yerel-$r.zip")
}

Remove-Item -Recurse -Force $gecici

# Gizlilik denetimi: yayın dosyalarında derleyen kişinin kullanıcı klasörü yolu olmamalı.
$denetim = Join-Path $kit '.gecici-denetim'
Remove-Item -Recurse -Force $denetim -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $denetim | Out-Null
foreach ($dosya in Get-ChildItem $cikti -File) {
    $hedefKlasor = Join-Path $denetim $dosya.BaseName
    New-Item -ItemType Directory -Force $hedefKlasor | Out-Null
    if ($dosya.Extension -in '.zip', '.nupkg') { & $tar -x -f $dosya.FullName -C $hedefKlasor }
    elseif ($dosya.Extension -eq '.tgz') { & $tar -x -z -f $dosya.FullName -C $hedefKlasor }
    else { Copy-Item $dosya.FullName $hedefKlasor }
}
# Bu bölümde her hata betiği durdurur: denetim sessizce "temiz" sonucu veremez.
$ErrorActionPreference = 'Stop'
$aranan = @($env:USERPROFILE, $env:USERPROFILE.Replace([string][char]92, '/'), $env:USERNAME) | Where-Object { $_ } | Select-Object -Unique
if (-not $aranan) { throw 'Gizlilik denetimi: aranacak kullanıcı yolu belirlenemedi.' }
# Encoding.Latin1 Windows PowerShell 5.1'de yok: kod sayfası 28591 (ISO-8859-1) kullanılır.
$latin1 = [Text.Encoding]::GetEncoding(28591)
$bulunan = @()
foreach ($f in Get-ChildItem $denetim -Recurse -File) {
    $bytes = [IO.File]::ReadAllBytes($f.FullName)
    $metin = $latin1.GetString($bytes)
    $metin16 = [Text.Encoding]::Unicode.GetString($bytes)
    foreach ($a in $aranan) {
        if ($metin.IndexOf($a, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or $metin16.IndexOf($a, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $bulunan += $f; break }
    }
}
Remove-Item -Recurse -Force $denetim
if ($bulunan) {
    throw ("Yayın dosyalarında kişisel klasör yolu var: " + (($bulunan | ForEach-Object Name) -join ', '))
}
Write-Host '== Gizlilik denetimi: kişisel klasör yolu yok' -ForegroundColor Cyan
Copy-Item (Join-Path $kit 'LICENSE') (Join-Path $cikti 'LICENSE.txt')

# Bütünlük denetimi: indirilen dosyanın değiştirilmediği SHA256 ile doğrulanabilsin.
$satirlar = Get-ChildItem $cikti -File | Where-Object Name -ne 'SHA256SUMS.txt' | Sort-Object Name | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
}
[IO.File]::WriteAllText((Join-Path $cikti 'SHA256SUMS.txt'), (($satirlar -join "`n") + "`n"))
Write-Host "`nHazır: $cikti" -ForegroundColor Green
Get-ChildItem $cikti | Format-Table Name, @{ n = 'Boyut (MB)'; e = { [math]::Round($_.Length / 1MB, 1) } } -AutoSize
