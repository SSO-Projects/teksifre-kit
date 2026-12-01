#!/usr/bin/env node
// teksifre-dogrula — TekSifre (OIDC) entegrasyonunu yerelde uçtan uca doğrular.
// Kullanım: node teksifre-dogrula.mjs [teksifre-istemci.json] [--teksifre http://localhost:5000] [--parola Demo2026!Sifre]
// Node 20+; bağımlılık yok. Çıkış kodu: 0 hepsi geçti, 1 en az bir denetim kaldı, 2 yapılandırma hatası.

import { readFileSync, existsSync } from 'node:fs';
import { resolve } from 'node:path';
import { createHash, randomBytes } from 'node:crypto';
import process from 'node:process';

const SURUM = '1.0.0';
const ISTEK_SURESI_MS = 15000;
const EN_FAZLA_ADIM = 25;

// Demo kullanıcıları ve rolleri (test.kullanici verilmezse uygun olanı seçmek için).
const DEMO_KULLANICILAR = [
  ['akademik1', ['AkademikPersonel']],
  ['231101001', ['Ogrenci']],
  ['231101002', ['Ogrenci']],
  ['baskan1', ['AkademikPersonel', 'BolumBaskani']],
  ['idari1', ['IdariPersonel']],
  ['yonetici', ['SistemYoneticisi']],
];

// ---------------------------------------------------------------------------------------------
// Komut satırı ve yapılandırma
// ---------------------------------------------------------------------------------------------

function yapilandirmaHatasi(mesaj, ipucu) {
  console.log(`✗ Yapılandırma hatası: ${mesaj}`);
  if (ipucu) console.log(`    İpucu: ${ipucu}`);
  process.exit(2);
}

function argumanlariOku(argv) {
  const sonuc = { dosya: null, teksifre: 'http://localhost:5000', parola: 'Demo2026!Sifre' };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    const deger = (ad) => {
      const esit = a.indexOf('=');
      if (esit > 0) return a.slice(esit + 1);
      if (i + 1 >= argv.length) yapilandirmaHatasi(`${ad} için değer verilmedi.`);
      return argv[++i];
    };
    if (a === '-h' || a === '--help' || a === '--yardim') {
      console.log('Kullanım: node teksifre-dogrula.mjs [teksifre-istemci.json] [--teksifre http://localhost:5000] [--parola Demo2026!Sifre]');
      process.exit(0);
    } else if (a === '--version' || a === '--surum') {
      console.log(SURUM);
      process.exit(0);
    } else if (a.startsWith('--teksifre')) sonuc.teksifre = deger('--teksifre');
    else if (a.startsWith('--parola')) sonuc.parola = deger('--parola');
    else if (a.startsWith('--')) yapilandirmaHatasi(`Bilinmeyen seçenek: ${a}`, 'Kullanım için --yardim ile çalıştırın.');
    else if (sonuc.dosya === null) sonuc.dosya = a;
    else yapilandirmaHatasi(`Fazladan argüman: ${a}`);
  }
  return sonuc;
}

function adresMi(s) {
  if (typeof s !== 'string') return false;
  try {
    const u = new URL(s);
    return u.protocol === 'http:' || u.protocol === 'https:';
  } catch {
    return false;
  }
}

function yapilandirmaYukle(arg) {
  const [ana] = process.versions.node.split('.').map(Number);
  if (ana < 20) yapilandirmaHatasi(`Node ${process.versions.node} çok eski.`, 'Node 20 veya üzerini kurun (https://nodejs.org).');

  if (!adresMi(arg.teksifre)) yapilandirmaHatasi(`--teksifre geçerli bir http(s) adresi değil: ${arg.teksifre}`);
  const teksifre = arg.teksifre.replace(/\/+$/, '');

  const dosya = resolve(arg.dosya ?? 'teksifre-istemci.json');
  if (!existsSync(dosya)) {
    yapilandirmaHatasi(`Dosya bulunamadı: ${dosya}`,
      'teksifre-istemci.json dosyasının bulunduğu klasörde çalıştırın ya da yolunu ilk argüman olarak verin.');
  }
  let json;
  try {
    json = JSON.parse(readFileSync(dosya, 'utf8').replace(/^﻿/, ''));
  } catch (e) {
    yapilandirmaHatasi(`${dosya} geçerli JSON değil: ${e.message}`, 'Virgül/tırnak hatalarını bir JSON denetleyicisiyle bulun.');
  }

  const ist = json?.istemci;
  const test = json?.test;
  const eksik = [];
  if (!ist || typeof ist !== 'object') eksik.push('istemci');
  else {
    if (typeof ist.clientId !== 'string' || !ist.clientId) eksik.push('istemci.clientId');
    if (!Array.isArray(ist.girisDonusAdresleri) || ist.girisDonusAdresleri.length === 0) eksik.push('istemci.girisDonusAdresleri');
  }
  if (!test || typeof test !== 'object') eksik.push('test');
  else {
    if (!test.girisAdresi) eksik.push('test.girisAdresi');
    if (!test.oturumAdresi) eksik.push('test.oturumAdresi');
  }
  if (eksik.length) {
    yapilandirmaHatasi(`${dosya} içinde eksik alan(lar): ${eksik.join(', ')}`,
      'Biçim için teksifre-kit/sema/teksifre-istemci.schema.json ve ornek-teksifre-istemci.json dosyalarına bakın.');
  }

  const adresler = [
    ['istemci.girisDonusAdresleri[0]', ist.girisDonusAdresleri[0]],
    ['test.girisAdresi', test.girisAdresi],
    ['test.oturumAdresi', test.oturumAdresi],
  ];
  if (test.cikis) adresler.push(['test.cikis.adres', test.cikis.adres]);
  if (ist.backchannelAdresi) adresler.push(['istemci.backchannelAdresi', ist.backchannelAdresi]);
  for (const c of ist.cikisDonusAdresleri ?? []) adresler.push(['istemci.cikisDonusAdresleri', c]);
  for (const [ad, deger] of adresler) {
    if (!adresMi(deger)) yapilandirmaHatasi(`${ad} geçerli bir http(s) adresi değil: ${JSON.stringify(deger)}`);
  }
  if (test.cikis && test.cikis.yontem && !['GET', 'POST'].includes(test.cikis.yontem)) {
    yapilandirmaHatasi(`test.cikis.yontem "GET" ya da "POST" olmalı: ${test.cikis.yontem}`);
  }

  const izinliRoller = Array.isArray(ist.izinliRoller) ? ist.izinliRoller : [];
  let kullanici = test.kullanici;
  let kullaniciSecildi = false;
  if (!kullanici) {
    const uygun = DEMO_KULLANICILAR.find(([, r]) => izinliRoller.length === 0 || r.some((x) => izinliRoller.includes(x)));
    if (!uygun) {
      yapilandirmaHatasi('test.kullanici verilmemiş ve izinliRoller ile girebilecek bir demo kullanıcısı bulunamadı.',
        'test.kullanici alanına uygulamaya girebilen bir kullanıcı adı yazın (demoKullanicilar ile ekleyebilirsiniz).');
    }
    kullanici = uygun[0];
    kullaniciSecildi = true;
  }

  return {
    dosya,
    teksifre,
    parola: arg.parola,
    istemci: {
      clientId: ist.clientId,
      girisDonus: ist.girisDonusAdresleri[0],
      cikisDonuslari: ist.cikisDonusAdresleri ?? [],
      backchannel: ist.backchannelAdresi || null,
      kapsamlar: (ist.kapsamlar || 'openid profile email roles kurum').trim(),
      izinliRoller,
    },
    test: {
      girisAdresi: test.girisAdresi,
      oturumAdresi: test.oturumAdresi,
      cikis: test.cikis ? { adres: test.cikis.adres, yontem: test.cikis.yontem || 'POST' } : null,
      kullanici,
      kullaniciSecildi,
      izinsizKullanici: test.izinsizKullanici || null,
    },
  };
}

// ---------------------------------------------------------------------------------------------
// Tarayıcı benzeri istemci: host bazlı çerez kavanozu, elle izlenen yönlendirmeler, basit form ayrıştırma
// ---------------------------------------------------------------------------------------------

class BaglantiHatasi extends Error {
  constructor(adres, neden) {
    super(`${adres} adresine bağlanılamadı (${neden})`);
    this.adres = adres;
    this.neden = neden;
  }
}

function yereldenMi(host) {
  return host === 'localhost' || host === '127.0.0.1' || host === '[::1]' || host.endsWith('.localhost');
}

class CerezKavanozu {
  constructor() {
    this.cerezler = []; // { ad, deger, host, yol, bitis, guvenli, httpOnly, kaynak }
  }

  kaydet(adres, setCookieler) {
    const u = new URL(adres);
    const kaydedilen = [];
    for (const satir of setCookieler) {
      const parcalar = satir.split(';').map((p) => p.trim());
      const esit = parcalar[0].indexOf('=');
      if (esit <= 0) continue;
      const c = {
        ad: parcalar[0].slice(0, esit).trim(),
        deger: parcalar[0].slice(esit + 1).trim(),
        host: u.hostname.toLowerCase(),
        alanAdi: false,
        yol: null,
        bitis: null,
        guvenli: false,
        httpOnly: false,
        kaynak: u.origin,
      };
      for (const p of parcalar.slice(1)) {
        const [a, ...d] = p.split('=');
        const ad = a.trim().toLowerCase();
        const v = d.join('=').trim();
        if (ad === 'path' && v.startsWith('/')) c.yol = v;
        else if (ad === 'domain' && v) {
          c.host = v.replace(/^\./, '').toLowerCase();
          c.alanAdi = true;
        } else if (ad === 'max-age') {
          const n = Number(v);
          if (Number.isFinite(n)) c.bitis = Date.now() + n * 1000;
        } else if (ad === 'expires' && c.bitis === null) {
          const t = Date.parse(v);
          if (!Number.isNaN(t)) c.bitis = t;
        } else if (ad === 'secure') c.guvenli = true;
        else if (ad === 'httponly') c.httpOnly = true;
      }
      if (c.yol === null) {
        const son = u.pathname.lastIndexOf('/');
        c.yol = son > 0 ? u.pathname.slice(0, son) : '/';
      }
      this.cerezler = this.cerezler.filter((x) => !(x.ad === c.ad && x.host === c.host && x.yol === c.yol));
      if (c.bitis === null || c.bitis > Date.now()) {
        this.cerezler.push(c);
        kaydedilen.push(c);
      }
    }
    return kaydedilen;
  }

  baslik(adres) {
    const u = new URL(adres);
    const host = u.hostname.toLowerCase();
    const simdi = Date.now();
    this.cerezler = this.cerezler.filter((c) => c.bitis === null || c.bitis > simdi);
    const uygun = this.cerezler.filter((c) => {
      const hostUyar = c.host === host || (c.alanAdi && host.endsWith('.' + c.host));
      const yolUyar = u.pathname === c.yol || u.pathname.startsWith(c.yol.endsWith('/') ? c.yol : c.yol + '/');
      const guvenlikUyar = !c.guvenli || u.protocol === 'https:' || yereldenMi(host);
      return hostUyar && yolUyar && guvenlikUyar;
    });
    uygun.sort((a, b) => b.yol.length - a.yol.length);
    return uygun.map((c) => `${c.ad}=${c.deger}`).join('; ');
  }

  bul(ad) {
    return this.cerezler.find((c) => c.ad === ad) ?? null;
  }
}

class Tarayici {
  constructor() {
    this.kavanoz = new CerezKavanozu();
    this.gecmis = []; // { yontem, adres, durum, konum }
  }

  /** Tek istek; yönlendirmeyi izlemez. */
  async istek(adres, { yontem = 'GET', form = null, basliklar = {} } = {}) {
    const h = { 'user-agent': `teksifre-dogrula/${SURUM}`, accept: 'text/html,application/json;q=0.9,*/*;q=0.8', ...basliklar };
    const cerez = this.kavanoz.baslik(adres);
    if (cerez) h.cookie = cerez;
    let govde;
    if (form) {
      h['content-type'] = 'application/x-www-form-urlencoded';
      govde = new URLSearchParams(form).toString();
      h.origin = new URL(adres).origin;
    }
    let yanit;
    try {
      yanit = await fetch(adres, { method: yontem, headers: h, body: govde, redirect: 'manual', signal: AbortSignal.timeout(ISTEK_SURESI_MS) });
    } catch (e) {
      const kod = e?.cause?.code ?? e?.name ?? 'bilinmeyen hata';
      const neden = kod === 'ECONNREFUSED' ? 'bağlantı reddedildi — sunucu çalışmıyor olabilir'
        : kod === 'TimeoutError' ? `${ISTEK_SURESI_MS / 1000} sn içinde yanıt gelmedi`
        : kod === 'ENOTFOUND' ? 'adres çözülemedi' : String(kod);
      throw new BaglantiHatasi(adres, neden);
    }
    const yeniCerezler = this.kavanoz.kaydet(adres, yanit.headers.getSetCookie?.() ?? []);
    const metin = await yanit.text();
    const konumHam = yanit.headers.get('location');
    const konum = konumHam ? new URL(konumHam, adres).toString() : null;
    const sonuc = { adres, yontem, durum: yanit.status, konum, konumHam, metin, tur: yanit.headers.get('content-type') ?? '', yeniCerezler };
    this.gecmis.push({ yontem, adres, durum: yanit.status, konum, konumHam });
    return sonuc;
  }

  /**
   * Yönlendirmeleri elle izler. formGonder(yanit) bir form döndürürse onu gönderir (tarayıcıdaki
   * otomatik gönderilen ya da kullanıcının tıklayacağı tek düğmeli formlar için).
   */
  async izle(adres, secenekler = {}, formSecici = null) {
    let y = await this.istek(adres, secenekler);
    const adimlar = [y];
    const gonderilenler = new Set();
    for (let i = 0; i < EN_FAZLA_ADIM; i++) {
      if (y.durum >= 300 && y.durum < 400 && y.konum) {
        const yontem = (y.durum === 307 || y.durum === 308) ? y.yontem : 'GET';
        y = await this.istek(y.konum, yontem === 'GET' ? {} : { yontem, form: {} });
        adimlar.push(y);
        continue;
      }
      if (y.durum === 200 && formSecici && /html/i.test(y.tur)) {
        const f = formSecici(y, gonderilenler);
        if (f) {
          gonderilenler.add(f.anahtar);
          y = await this.istek(f.action, f.method === 'GET' ? {} : { yontem: 'POST', form: f.alanlar });
          if (f.method === 'GET') {
            const u = new URL(f.action);
            for (const [k, v] of Object.entries(f.alanlar)) u.searchParams.set(k, v);
            y = await this.istek(u.toString());
          }
          adimlar.push(y);
          continue;
        }
      }
      break;
    }
    return { son: y, adimlar };
  }
}

function htmlCoz(s) {
  return s
    .replace(/&#x([0-9a-f]+);/gi, (_, h) => String.fromCodePoint(parseInt(h, 16)))
    .replace(/&#(\d+);/g, (_, d) => String.fromCodePoint(Number(d)))
    .replace(/&quot;/g, '"').replace(/&#39;|&apos;/g, "'").replace(/&lt;/g, '<').replace(/&gt;/g, '>')
    .replace(/&amp;/g, '&');
}

function nitelikler(etiket) {
  const n = {};
  const re = /([^\s=/>"']+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+)))?/g;
  let m;
  const ic = etiket.replace(/^<\s*\w+/, '').replace(/\/?>$/, '');
  while ((m = re.exec(ic))) n[m[1].toLowerCase()] = htmlCoz(m[2] ?? m[3] ?? m[4] ?? '');
  return n;
}

/** Sayfadaki formları çıkarır: { id, action, method, alanlar (gizli+metin), dugmeler [{ad, deger}] } */
function formlariBul(html, sayfaAdresi) {
  const formlar = [];
  const re = /<form\b[^>]*>([\s\S]*?)<\/form>/gi;
  let m;
  while ((m = re.exec(html))) {
    const acilis = m[0].match(/^<form\b[^>]*>/i)[0];
    const n = nitelikler(acilis);
    let action;
    try {
      action = new URL(n.action || sayfaAdresi, sayfaAdresi).toString();
    } catch {
      continue;
    }
    const f = { id: n.id ?? '', action, method: (n.method || 'GET').toUpperCase(), alanlar: {}, dugmeler: [], gorunurAlanlar: [] };
    for (const g of m[1].match(/<(input|button)\b[^>]*>/gi) ?? []) {
      const a = nitelikler(g);
      const tur = (a.type || (g.toLowerCase().startsWith('<button') ? 'submit' : 'text')).toLowerCase();
      if (!a.name) continue;
      if (tur === 'submit' || tur === 'image') f.dugmeler.push({ ad: a.name, deger: a.value ?? '' });
      else if (tur === 'checkbox' || tur === 'radio') {
        if ('checked' in a) f.alanlar[a.name] = a.value ?? 'on';
      } else {
        f.alanlar[a.name] = a.value ?? '';
        if (tur !== 'hidden') f.gorunurAlanlar.push(a.name);
      }
    }
    formlar.push(f);
  }
  return formlar;
}

// ---------------------------------------------------------------------------------------------
// TekSifre'ye özgü adımlar
// ---------------------------------------------------------------------------------------------

function ayniKok(a, b) {
  try {
    return new URL(a).origin === new URL(b).origin;
  } catch {
    return false;
  }
}

function yolu(adres) {
  try {
    return new URL(adres).pathname.replace(/\/+$/, '') || '/';
  } catch {
    return '';
  }
}

/** Giriş/çıkış akışında hangi formun "tıklanacağını" seçer. */
function formSeciciYap(ayar) {
  return (yanit, gonderilenler) => {
    const formlar = formlariBul(yanit.metin, yanit.adres);
    const teksifreSayfasi = ayniKok(yanit.adres, ayar.teksifre);
    let secilen = null;
    let dugme = null;
    if (teksifreSayfasi) {
      // TekSifre'nin bilinen ara sayfaları: onay (consent), form_post, çıkış onayı.
      secilen = formlar.find((f) => f.id === 'onayFormu');
      if (secilen) dugme = { ad: 'karar', deger: 'izin' };
      secilen ??= formlar.find((f) => f.id === 'oidcFormPost' || f.id === 'cikisOnayFormu');
    } else {
      // Uygulamanın kendi sayfası: yalnızca tek bir POST formu ve doldurulacak görünür alan yoksa (ör. "TekSifre ile giriş").
      const postlar = formlar.filter((f) => f.method === 'POST');
      if (postlar.length === 1 && postlar[0].gorunurAlanlar.length === 0) secilen = postlar[0];
    }
    if (!secilen) return null;
    const anahtar = secilen.action + '|' + JSON.stringify(Object.keys(secilen.alanlar).sort());
    if (gonderilenler.has(anahtar)) return null;
    const alanlar = { ...secilen.alanlar };
    dugme ??= secilen.dugmeler.length === 1 ? secilen.dugmeler[0] : null;
    if (dugme) alanlar[dugme.ad] = dugme.deger;
    return { ...secilen, alanlar, anahtar };
  };
}

/** TekSifre'ye kullanıcı adı/parolayla giriş. { tamam, neden } döner. */
async function teksifreGiris(tarayici, ayar, kullanici) {
  const sayfa = await tarayici.istek(ayar.teksifre + '/giris');
  if (sayfa.durum !== 200) return { tamam: false, neden: `/giris sayfası ${sayfa.durum} döndü` };
  const form = formlariBul(sayfa.metin, sayfa.adres).find((f) => f.id === 'girisFormu' || yolu(f.action) === '/giris');
  if (!form) return { tamam: false, neden: '/giris sayfasında giriş formu bulunamadı' };
  const alanlar = { ...form.alanlar, UserName: kullanici, Password: ayar.parola };
  const y = await tarayici.istek(form.action, { yontem: 'POST', form: alanlar });
  if (y.durum >= 300 && y.durum < 400) {
    if (y.konum && yolu(y.konum).startsWith('/giris/dogrulama')) {
      return { tamam: false, neden: `${kullanici} için iki adımlı doğrulama açık`, ipucu: 'Testte iki adımlı doğrulaması kapalı bir demo kullanıcısı kullanın.' };
    }
    return { tamam: true };
  }
  if (y.durum === 429) return { tamam: false, neden: 'çok fazla giriş denemesi (429)', ipucu: 'Bir dakika bekleyip yeniden deneyin.' };
  const kilitli = /kilitlen/i.test(y.metin);
  return {
    tamam: false,
    neden: kilitli ? `${kullanici} hesabı geçici olarak kilitli` : `${kullanici} ile giriş yapılamadı (HTTP ${y.durum})`,
    ipucu: kilitli ? 'Birkaç dakika bekleyin ya da yerel TekSifre veritabanını sıfırlayın.'
      : `Kullanıcı adı ve parola doğru mu? Demo parolası "Demo2026!Sifre"; farklıysa --parola ile verin. Kullanıcı yerel TekSifre'de var mı (demoKullanicilar)?`,
  };
}

/** Uygulamanın giriş adresini açıp (TekSifre oturumu açıkken) akışı sonuna kadar izler. */
async function uygulamayaGir(tarayici, ayar) {
  const baslangic = tarayici.gecmis.length;
  const { son, adimlar } = await tarayici.izle(ayar.test.girisAdresi, {}, formSeciciYap(ayar));
  return { son, adimlar, gecmis: tarayici.gecmis.slice(baslangic) };
}

function teksifreCikisFormu(yanit, ayar) {
  return formlariBul(yanit.metin, yanit.adres).find((f) => ayniKok(f.action, ayar.teksifre) && yolu(f.action) === '/cikis') ?? null;
}

async function teksifreOturumuAcikMi(tarayici, ayar) {
  const y = await tarayici.istek(ayar.teksifre + '/hesabim');
  return { acik: y.durum === 200, yanit: y };
}

async function oturumDurumu(tarayici, ayar) {
  return tarayici.istek(ayar.test.oturumAdresi, { basliklar: { accept: 'application/json, text/html;q=0.5' } });
}

function durumAciklama(y) {
  if (y.durum >= 300 && y.durum < 400) return `${y.durum} → ${y.konum ?? '(Location yok)'}`;
  return String(y.durum);
}

function kisalt(s, n = 160) {
  s = String(s).replace(/\s+/g, ' ').trim();
  return s.length > n ? s.slice(0, n) + '…' : s;
}

function adresEsit(a, b) {
  try {
    const x = new URL(a);
    const y = new URL(b);
    return x.origin === y.origin && (x.pathname.replace(/\/+$/, '') || '/') === (y.pathname.replace(/\/+$/, '') || '/');
  } catch {
    return false;
  }
}

function b64url(buf) {
  return Buffer.from(buf).toString('base64url');
}

// ---------------------------------------------------------------------------------------------
// Denetimler
// ---------------------------------------------------------------------------------------------

const sonuclar = []; // { no, ad, durum: 'gecti'|'kaldi'|'atlandi', ayrinti, ipucu, uyarilar }

function yaz(s) {
  const isaret = s.durum === 'gecti' ? '✓' : s.durum === 'kaldi' ? '✗' : '-';
  const ek = s.durum === 'atlandi' ? ` — atlandı${s.ayrinti ? ': ' + s.ayrinti : ''}` : s.ayrinti ? ` — ${s.ayrinti}` : '';
  console.log(`${isaret} ${s.no}. ${s.ad}${ek}`);
  for (const u of s.uyarilar ?? []) console.log(`    Uyarı: ${u}`);
  if (s.durum === 'kaldi' && s.ipucu) {
    for (const satir of [].concat(s.ipucu)) console.log(`    İpucu: ${satir}`);
  }
}

async function denetim(no, ad, fn) {
  const s = { no, ad, durum: 'gecti', ayrinti: '', ipucu: null, uyarilar: [] };
  const arac = {
    gecti: (ayrinti = '') => Object.assign(s, { durum: 'gecti', ayrinti }),
    kaldi: (ayrinti, ipucu) => Object.assign(s, { durum: 'kaldi', ayrinti, ipucu }),
    atla: (ayrinti) => Object.assign(s, { durum: 'atlandi', ayrinti }),
    uyar: (u) => s.uyarilar.push(u),
  };
  try {
    await fn(arac);
  } catch (e) {
    if (e instanceof BaglantiHatasi) {
      arac.kaldi(e.message, 'İlgili sunucu çalışıyor mu? Adres ve port teksifre-istemci.json ile aynı mı?');
    } else {
      arac.kaldi(`beklenmeyen hata: ${e?.message ?? e}`, 'Bu bir araç hatası olabilir; çıktıyı destek kanalına iletin.');
    }
  }
  sonuclar.push(s);
  yaz(s);
  return s.durum === 'gecti';
}

function atlandi(no, ad, neden) {
  const s = { no, ad, durum: 'atlandi', ayrinti: neden };
  sonuclar.push(s);
  yaz(s);
}

async function main() {
  const ayar = yapilandirmaYukle(argumanlariOku(process.argv.slice(2)));
  const { teksifre, istemci, test } = ayar;

  console.log(`teksifre-dogrula ${SURUM}`);
  console.log(`Dosya    : ${ayar.dosya}`);
  console.log(`TekSifre : ${teksifre}`);
  console.log(`İstemci  : ${istemci.clientId}`);
  console.log(`Kullanıcı: ${test.kullanici}${test.kullaniciSecildi ? ' (test.kullanici verilmediği için seçildi)' : ''}`);
  console.log('');

  const tarayici = new Tarayici();
  let girisVerisi = null;

  // 1 ---------------------------------------------------------------------------------------
  let kesif = null;
  const tekSifreAyakta = await denetim(1, 'TekSifre ayakta', async (d) => {
    let y;
    try {
      y = await tarayici.istek(teksifre + '/.well-known/openid-configuration', { basliklar: { accept: 'application/json' } });
    } catch (e) {
      if (!(e instanceof BaglantiHatasi)) throw e;
      return d.kaldi(`TekSifre'ye bağlanılamadı: ${teksifre} (${e.neden})`, [
        `Yerel TekSifre çalışıyor mu? Başlatın (BASLAT.cmd ya da dotnet run) ve tarayıcıda ${teksifre} açılıyor mu bakın.`,
        'Farklı bir adreste çalışıyorsa --teksifre ile verin.',
      ]);
    }
    if (y.durum !== 200) {
      return d.kaldi(`/.well-known/openid-configuration ${durumAciklama(y)} döndü`,
        `--teksifre doğru adresi gösteriyor mu? (şu an ${teksifre})`);
    }
    try {
      kesif = JSON.parse(y.metin);
    } catch {
      return d.kaldi('keşif belgesi JSON değil', `${teksifre} gerçekten TekSifre mi? --teksifre seçeneğine bakın.`);
    }
    if (String(kesif.issuer).replace(/\/+$/, '') !== teksifre) {
      return d.kaldi(`issuer "${kesif.issuer}" ile --teksifre "${teksifre}" farklı`,
        `Uygulamanızın Authority/issuer ayarı ve bu aracın --teksifre değeri, TekSifre'nin issuer değeriyle birebir aynı olmalı (ör. localhost ile 127.0.0.1 farklı sayılır). --teksifre ${kesif.issuer} ile deneyin.`);
    }
    d.gecti(`issuer ${kesif.issuer}`);
  });

  // 2 ---------------------------------------------------------------------------------------
  let istemciTamam = false;
  if (!tekSifreAyakta) atlandi(2, 'İstemci kayıtlı ve dönüş adresi tanınıyor', '1. denetim kaldı');
  else {
    istemciTamam = await denetim(2, 'İstemci kayıtlı ve dönüş adresi tanınıyor', async (d) => {
      const dogrulayici = b64url(randomBytes(32));
      const q = new URLSearchParams({
        client_id: istemci.clientId,
        redirect_uri: istemci.girisDonus,
        response_type: 'code',
        scope: istemci.kapsamlar,
        state: b64url(randomBytes(16)),
        nonce: b64url(randomBytes(16)),
        code_challenge: b64url(createHash('sha256').update(dogrulayici).digest()),
        code_challenge_method: 'S256',
      });
      const ucu = kesif?.authorization_endpoint ?? teksifre + '/connect/authorize';
      const y = await new Tarayici().istek(`${ucu}?${q}`); // oturumsuz, temiz istek
      if (y.durum === 400 && /client_id gecersiz/.test(y.metin)) {
        return d.kaldi(`TekSifre "${istemci.clientId}" istemcisini tanımıyor`, [
          'istemci.clientId TekSifre kaydıyla aynı mı? Yerel TekSifre teksifre-istemci.json\'u başlangıçta okur; dosyayı değiştirdiyseniz TekSifre\'yi yeniden başlatın.',
          'İstemci yönetim panelinde pasif bırakılmış olabilir.',
        ]);
      }
      if (y.durum === 400 && /redirect_uri kayitli degil/.test(y.metin)) {
        return d.kaldi(`dönüş adresi kayıtlı değil: ${istemci.girisDonus}`, [
          'redirect_uri TekSifre kaydıyla birebir aynı mı? teksifre-istemci.json\'daki girisDonusAdresleri\'ne bakın (http/https, port, sondaki / ve büyük-küçük harf dahil).',
          'Dosyayı değiştirdiyseniz yerel TekSifre\'yi yeniden başlatın.',
        ]);
      }
      if (y.durum === 302 && y.konum && ayniKok(y.konum, teksifre) && yolu(y.konum) === '/giris') {
        return d.gecti('yetkilendirme isteği kabul edildi, giriş sayfasına yönlendirdi');
      }
      if (y.durum === 302 && y.konum && y.konum.startsWith(istemci.girisDonus)) {
        const p = new URL(y.konum).searchParams;
        const hata = p.get('error');
        if (hata) {
          const ipucu = hata === 'invalid_scope'
            ? `istemci.kapsamlar ("${istemci.kapsamlar}") içinde bu istemciye izinli olmayan bir kapsam var. Yalnızca openid profile email roles kurum kullanın ve TekSifre kaydındaki kapsamlarla eşleştirin.`
            : `TekSifre isteği reddetti: ${p.get('error_description') ?? hata}`;
          return d.kaldi(`istemci ve adres tanındı ama istek reddedildi: ${hata} (${p.get('error_description') ?? ''})`, ipucu);
        }
        return d.gecti('istemci ve dönüş adresi tanındı');
      }
      d.kaldi(`beklenmeyen yanıt: ${durumAciklama(y)}`, 'TekSifre sürümü bu araçla uyumlu mu? Tarayıcıda /connect/authorize isteğinin ne gösterdiğine bakın.');
    });
  }

  // 3 ---------------------------------------------------------------------------------------
  const uygulamaAyakta = await denetim(3, 'Uygulama ayakta ve oturum adresi korunuyor', async (d) => {
    let y;
    try {
      y = await oturumDurumu(new Tarayici(), ayar);
    } catch (e) {
      if (e instanceof BaglantiHatasi) {
        return d.kaldi(`uygulamaya bağlanılamadı: ${test.oturumAdresi} (${e.neden})`, [
          `Uygulamanız çalışıyor mu? ${new URL(test.oturumAdresi).origin} adresinde dinlemeli.`,
          'Port doğru mu? test.oturumAdresi ile uygulamanın gerçekten açıldığı adresi (konsol çıktısı) karşılaştırın.',
        ]);
      }
      throw e;
    }
    if (y.durum === 200) {
      return d.kaldi(`${test.oturumAdresi} oturum yokken 200 döndü — korunmuyor`, [
        'test.oturumAdresi oturum yoksa 401/403 ya da girişe yönlendirme döndürmeli. Doğru adresi mi verdiniz (ör. /api/auth/me)?',
        'Uç oturumsuz isteklere açık kalmışsa [Authorize] / oturum denetimi ekleyin.',
      ]);
    }
    if (y.durum === 401 || y.durum === 403) return d.gecti(`oturumsuz istek ${y.durum} aldı`);
    if (y.durum >= 300 && y.durum < 400) return d.gecti(`oturumsuz istek girişe yönlendirildi (${y.durum})`);
    if (y.durum === 404) return d.kaldi(`${test.oturumAdresi} 404 döndü`, 'test.oturumAdresi yanlış olabilir; uygulamanızın oturum bilgisini döndüren ucunu yazın.');
    if (y.durum >= 500) return d.kaldi(`${test.oturumAdresi} ${y.durum} (sunucu hatası) döndü`, 'Uygulamanın konsolundaki hata günlüğüne bakın.');
    d.gecti(`oturumsuz istek ${y.durum} aldı`);
  });

  // 4 ---------------------------------------------------------------------------------------
  let girisTamam = false;
  const girisOnKosul = !tekSifreAyakta ? '1. denetim kaldı' : !istemciTamam ? '2. denetim kaldı' : !uygulamaAyakta ? '3. denetim kaldı' : null;
  if (girisOnKosul) atlandi(4, 'Giriş', girisOnKosul);
  else {
    girisTamam = await denetim(4, `Giriş (${test.kullanici})`, async (d) => {
      const g = await teksifreGiris(tarayici, ayar, test.kullanici);
      if (!g.tamam) return d.kaldi(`TekSifre'ye giriş yapılamadı: ${g.neden}`, g.ipucu);
      girisVerisi = await uygulamayaGir(tarayici, ayar);
      const { son, gecmis } = girisVerisi;
      const sonuc = girisSonucunuYorumla(son, gecmis, ayar);
      if (sonuc) return d.kaldi(sonuc.ayrinti, sonuc.ipucu);
      const o = await oturumDurumu(tarayici, ayar);
      if (o.durum !== 200) {
        return d.kaldi(`giriş akışı bitti (${durumAciklama(son)}) ama ${test.oturumAdresi} ${durumAciklama(o)} döndü`, [
          'Uygulama dönüşte (redirect_uri) oturum çerezini yazıyor mu? Çerezin Path ve Domain ayarlarına bakın.',
          'Çerez "Secure" ise ve uygulama http üzerinden çalışıyorsa tarayıcı da göndermez; yerelde Secure kullanmayın ya da https açın.',
        ]);
      }
      const geriDonus = gecmis.find((a) => a.adres.startsWith(istemci.girisDonus.split('?')[0]));
      d.gecti(`${gecmis.length} adım; ${geriDonus ? 'dönüş adresinden geçildi; ' : ''}oturum adresi 200`);
    });
  }

  // 5 ---------------------------------------------------------------------------------------
  if (!girisTamam) atlandi(5, 'Oturum yanıtında kullanıcı bilgisi', '4. denetim geçmedi');
  else {
    await denetim(5, 'Oturum yanıtında kullanıcı bilgisi', async (d) => {
      const o = await oturumDurumu(tarayici, ayar);
      let veri;
      try {
        veri = JSON.parse(o.metin);
      } catch {
        d.uyar(`${test.oturumAdresi} JSON döndürmüyor (${kisalt(o.tur || 'içerik türü yok', 40)}); kullanıcı bilgisi denetlenemedi.`);
        return d.gecti('yanıt JSON değil');
      }
      const bulunan = kullaniciAlaniBul(veri, test.kullanici);
      if (bulunan) return d.gecti(`${bulunan.yol} = ${kisalt(JSON.stringify(bulunan.deger), 60)}`);
      d.uyar(`JSON yanıtta sub/kullanıcı adı/ad gibi bir alan bulunamadı: ${kisalt(o.metin, 120)}`);
      d.gecti('JSON döndü');
    });
  }

  // 6 ---------------------------------------------------------------------------------------
  if (!istemci.backchannel) atlandi(6, 'Tek çıkış (back-channel)', 'backchannel adresi yok (istemci.backchannelAdresi boş)');
  else if (!girisTamam) atlandi(6, 'Tek çıkış (back-channel)', '4. denetim geçmedi');
  else {
    await denetim(6, 'Tek çıkış (back-channel)', async (d) => {
      const hesap = await tarayici.istek(teksifre + '/hesabim');
      if (hesap.durum !== 200) return d.kaldi(`TekSifre oturumu açık görünmüyor (/hesabim ${durumAciklama(hesap)})`, 'Uygulama girişten sonra TekSifre oturumunu kapatıyor olabilir; bu beklenmez.');
      const form = teksifreCikisFormu(hesap, ayar);
      if (!form) return d.kaldi('TekSifre portalında çıkış formu bulunamadı', 'TekSifre sürümü bu araçla uyumlu mu?');
      const c = await tarayici.istek(form.action, { yontem: 'POST', form: form.alanlar });
      if (!(c.durum >= 300 && c.durum < 400)) return d.kaldi(`TekSifre çıkışı ${c.durum} döndü`, 'TekSifre günlüğüne bakın.');
      const bitis = Date.now() + 3000;
      let o;
      for (;;) {
        o = await oturumDurumu(tarayici, ayar);
        if (o.durum !== 200 || Date.now() > bitis) break;
        await new Promise((r) => setTimeout(r, 250));
      }
      if (o.durum === 200) {
        return d.kaldi(`TekSifre'den çıkıldı ama ${test.oturumAdresi} hâlâ 200 döndü`, [
          `TekSifre logout_token'ı TEKSİFRE KAYDINDAKİ back-channel adresine POST eder (dosyanızda: ${istemci.backchannel}). Bu adres uygulamada gerçekten var mı, kayıttakiyle birebir aynı mı? Dosyayı değiştirdiyseniz TekSifre'yi yeniden başlatın.`,
          'Uç logout_token\'ı doğrulayıp ilgili oturumu (sid/sub) geçersiz kılmalı ve bir sonraki istekte oturum çerezini reddetmeli; yalnızca 200 dönmek yetmez.',
          'TekSifre konsolunda/denetim günlüğünde back-channel hatası var mı bakın.',
        ]);
      }
      d.gecti(`TekSifre çıkışından sonra oturum adresi ${durumAciklama(o)}`);
    });
  }

  // 7 ---------------------------------------------------------------------------------------
  if (!test.cikis) atlandi(7, 'Uygulamadan çıkış', 'test.cikis verilmedi');
  else if (!girisTamam) atlandi(7, 'Uygulamadan çıkış', '4. denetim geçmedi');
  else {
    await denetim(7, 'Uygulamadan çıkış', async (d) => {
      // Yeniden giriş (6. denetim TekSifre oturumunu kapatmış olabilir).
      if (!(await teksifreOturumuAcikMi(tarayici, ayar)).acik) {
        const g = await teksifreGiris(tarayici, ayar, test.kullanici);
        if (!g.tamam) return d.kaldi(`yeniden giriş yapılamadı: ${g.neden}`, g.ipucu);
      }
      if ((await oturumDurumu(tarayici, ayar)).durum !== 200) {
        const yeniden = await uygulamayaGir(tarayici, ayar);
        const s = girisSonucunuYorumla(yeniden.son, yeniden.gecmis, ayar);
        if (s) return d.kaldi(`yeniden giriş: ${s.ayrinti}`, s.ipucu);
        const o = await oturumDurumu(tarayici, ayar);
        if (o.durum !== 200) return d.kaldi(`yeniden girişten sonra oturum adresi ${durumAciklama(o)}`, 'İkinci girişte oturum açılmıyor; 6. denetimden kalan bir durum olabilir (eski oturum çerezi temizlenmiyor mu?).');
      }

      const bas = tarayici.gecmis.length;
      const secenek = test.cikis.yontem === 'POST' ? { yontem: 'POST', form: {} } : {};
      const { son } = await tarayici.izle(test.cikis.adres, secenek, formSeciciYap(ayar));
      const gecmis = tarayici.gecmis.slice(bas);
      const ilk = gecmis[0];
      if (ilk.durum === 400 || ilk.durum === 403 || ilk.durum === 419) {
        return d.kaldi(`${test.cikis.yontem} ${test.cikis.adres} ${ilk.durum} döndü`, [
          'Çıkış ucu bir CSRF/antiforgery belirteci istiyor olabilir. Araç boş bir form gönderir; uygulamanızın çıkış formundaki gizli alan olmadan da (SameSite çerez + Origin denetimiyle) çıkış yapılabilmeli ya da test.cikis için belirteç gerektirmeyen bir adres verin.',
          `Yöntem doğru mu? test.cikis.yontem şu an ${test.cikis.yontem}.`,
        ]);
      }
      if (ilk.durum === 404 || ilk.durum === 405) {
        return d.kaldi(`${test.cikis.yontem} ${test.cikis.adres} ${ilk.durum} döndü`, `test.cikis.adres ve test.cikis.yontem (${test.cikis.yontem}) uygulamanızdaki çıkış ucuyla aynı mı?`);
      }
      const endSessionYolu = yolu(kesif?.end_session_endpoint ?? teksifre + '/connect/endsession');
      const endSessiondan = gecmis.find((a) => ayniKok(a.adres, teksifre) && yolu(a.adres).startsWith(endSessionYolu));
      if (!endSessiondan) {
        return d.kaldi(`çıkış TekSifre'nin end_session ucuna uğramadı (son: ${durumAciklama(son)} ${son.adres})`, [
          'Uygulama yalnızca kendi çerezini siliyor; TekSifre oturumu açık kalıyor ve kullanıcı bir sonraki tıklamada parolasız yeniden giriyor.',
          `Çıkışta tarayıcıyı ${kesif?.end_session_endpoint ?? teksifre + '/connect/endsession'}?id_token_hint=...&post_logout_redirect_uri=... adresine yönlendirin (paketlerdeki logout yardımcısı bunu yapar).`,
        ]);
      }
      if (istemci.cikisDonuslari.length === 0) {
        return d.kaldi('istemci.cikisDonusAdresleri boş; TekSifre çıkıştan sonra uygulamaya dönemez',
          'teksifre-istemci.json\'da cikisDonusAdresleri\'ne uygulamanızın post_logout_redirect_uri değerini ekleyin.');
      }
      const donus = gecmis.slice(gecmis.indexOf(endSessiondan)).find((a) => istemci.cikisDonuslari.some((c) => adresEsit(a.adres, c)));
      if (!donus) {
        const teksifreSayfasi = ayniKok(son.adres, teksifre);
        return d.kaldi(`TekSifre çıkışından sonra cikisDonusAdresleri'nden birine dönülmedi (son: ${son.durum} ${son.adres})`, [
          'post_logout_redirect_uri TekSifre kaydındaki cikisDonusAdresleri ile birebir aynı mı? Eşleşmezse TekSifre "çıkış yapıldı" sayfasında kalır.',
          teksifreSayfasi ? 'Uygulama end_session isteğine id_token_hint (ya da client_id) ve post_logout_redirect_uri ekliyor mu?' : 'Uygulamanın çıkış yönlendirmesini kontrol edin.',
        ]);
      }
      const o = await oturumDurumu(tarayici, ayar);
      if (o.durum === 200) {
        return d.kaldi(`çıkıştan sonra ${test.oturumAdresi} hâlâ 200 döndü`, 'Çıkış ucu uygulamanın kendi oturum çerezini silmeli / sunucu tarafındaki oturumu kapatmalı.');
      }
      const ts = await teksifreOturumuAcikMi(tarayici, ayar);
      if (ts.acik) {
        return d.kaldi('uygulama oturumu kapandı ama TekSifre oturumu hâlâ açık (/hesabim 200)', [
          'TekSifre çıkış onayı istemiş ve onaylanmamış olabilir: end_session isteğine id_token_hint ekleyin.',
        ]);
      }
      d.gecti(`end_session → ${donus.adres.split('?')[0]}; oturum adresi ${durumAciklama(o)}; TekSifre oturumu kapalı`);
    });
  }

  // 8 ---------------------------------------------------------------------------------------
  const ad8 = 'İzinsiz kullanıcı reddediliyor';
  if (istemci.izinliRoller.length === 0) atlandi(8, ad8, 'uygulama herkese açık (izinliRoller boş)');
  else if (!test.izinsizKullanici) atlandi(8, ad8, 'test.izinsizKullanici verilmedi');
  else if (girisOnKosul) atlandi(8, ad8, girisOnKosul);
  else {
    await denetim(8, `${ad8} (${test.izinsizKullanici})`, async (d) => {
      const t = new Tarayici();
      const g = await teksifreGiris(t, ayar, test.izinsizKullanici);
      if (!g.tamam) return d.kaldi(`izinsiz kullanıcıyla TekSifre'ye giriş yapılamadı: ${g.neden}`, g.ipucu ?? 'test.izinsizKullanici doğru mu?');
      const { son, gecmis } = await uygulamayaGir(t, ayar);
      if (son.durum === 403 && ayniKok(son.adres, teksifre)) return d.gecti('TekSifre 403 "erişim yok" gösterdi');
      const o = await oturumDurumu(t, ayar);
      if (o.durum === 200) {
        return d.kaldi(`${test.izinsizKullanici} uygulamaya girebildi`, [
          `Bu kullanıcının rollerinden biri izinliRoller (${istemci.izinliRoller.join(', ')}) içinde mi? Öyleyse test.izinsizKullanici için başka bir kullanıcı seçin.`,
          'Değilse: TekSifre kaydındaki izinli roller dosyadakiyle güncel mi? Dosyayı değiştirdiyseniz TekSifre\'yi yeniden başlatın.',
        ]);
      }
      const izler = gecmis.map((a) => `${a.durum} ${new URL(a.adres).pathname}`).join(' → ');
      d.kaldi(`TekSifre 403 vermedi (son: ${son.durum} ${son.adres})`, `Beklenen: /connect/authorize isteğinde 403 erişim yok sayfası. İzlenen yol: ${kisalt(izler, 200)}`);
    });
  }

  // 9 ---------------------------------------------------------------------------------------
  if (!girisVerisi) atlandi(9, 'Güvenlik uyarıları', '4. denetim geçmedi');
  else {
    await denetim(9, 'Güvenlik uyarıları', async (d) => {
      const uyarilar = guvenlikUyarilari(girisVerisi, ayar);
      for (const u of uyarilar) d.uyar(u);
      d.gecti(uyarilar.length === 0 ? 'uyarı yok' : `${uyarilar.length} uyarı (denetimi kaldırmaz)`);
    });
  }

  // Özet ------------------------------------------------------------------------------------
  const gecen = sonuclar.filter((s) => s.durum === 'gecti').length;
  const kalan = sonuclar.filter((s) => s.durum === 'kaldi').length;
  const atlanan = sonuclar.filter((s) => s.durum === 'atlandi').length;
  const uyarilar = sonuclar.reduce((n, s) => n + (s.uyarilar?.length ?? 0), 0);
  console.log('');
  console.log(`${gecen}/${gecen + kalan} denetim geçti` +
    (atlanan ? `, ${atlanan} atlandı` : '') + (uyarilar ? `, ${uyarilar} uyarı` : ''));
  process.exitCode = kalan === 0 ? 0 : 1;
}

/** Giriş akışının son yanıtını yorumlar; sorun varsa { ayrinti, ipucu } döner. */
function girisSonucunuYorumla(son, gecmis, ayar) {
  const { teksifre, istemci, test } = ayar;
  const sonYol = yolu(son.adres);
  if (ayniKok(son.adres, teksifre)) {
    if (son.durum === 400 && /redirect_uri kayitli degil/.test(son.metin)) {
      const istek = gecmis.find((a) => ayniKok(a.adres, teksifre) && yolu(a.adres) === '/connect/authorize');
      const gonderilen = istek ? new URL(istek.adres).searchParams.get('redirect_uri') : null;
      return {
        ayrinti: `TekSifre "Yönlendirme adresi geçersiz" dedi${gonderilen ? ` (uygulamanın gönderdiği redirect_uri: ${gonderilen})` : ''}`,
        ipucu: `redirect_uri TekSifre kaydıyla birebir aynı mı? teksifre-istemci.json'daki girisDonusAdresleri'ne bakın (kayıtlı: ${istemci.girisDonus}).`,
      };
    }
    if (son.durum === 400 && /client_id gecersiz/.test(son.metin)) {
      const istek = gecmis.find((a) => ayniKok(a.adres, teksifre) && yolu(a.adres) === '/connect/authorize');
      const gonderilen = istek ? new URL(istek.adres).searchParams.get('client_id') : null;
      return {
        ayrinti: `TekSifre "Uygulama tanınmıyor" dedi (uygulamanın gönderdiği client_id: ${gonderilen ?? '?'})`,
        ipucu: `Uygulamanın ClientId ayarı istemci.clientId (${istemci.clientId}) ile aynı mı?`,
      };
    }
    if (son.durum === 403) {
      return {
        ayrinti: `TekSifre ${test.kullanici} için "erişim yok" (403) dedi`,
        ipucu: `test.kullanici izinliRoller (${istemci.izinliRoller.join(', ') || '—'}) rollerinden birine sahip bir kullanıcı olmalı.`,
      };
    }
    if (sonYol === '/giris') {
      return { ayrinti: 'akış TekSifre giriş sayfasında kaldı', ipucu: 'TekSifre oturum çerezi uygulamaya giderken kayboluyor olabilir; TekSifre ile uygulama aynı adla (localhost) mı açılıyor?' };
    }
    return { ayrinti: `akış TekSifre'de ${son.durum} ile durdu (${son.adres})`, ipucu: 'TekSifre sayfasını tarayıcıda açıp hata mesajını okuyun.' };
  }
  // Uygulamaya dönülmüş: callback'te hata var mı?
  const geriDonus = gecmis.find((a) => adresEsit(a.adres, istemci.girisDonus));
  if (!geriDonus) {
    const teksifreyeGitti = gecmis.some((a) => ayniKok(a.adres, teksifre));
    if (!teksifreyeGitti) {
      return {
        ayrinti: `${test.girisAdresi} TekSifre'ye yönlendirmedi (son: ${durumAciklama(son)} ${son.adres})`,
        ipucu: [
          'test.girisAdresi açıldığında uygulama tarayıcıyı TekSifre /connect/authorize adresine yönlendirmeli.',
          'Giriş bir düğmeyle başlıyorsa ve sayfada birden çok form ya da doldurulacak alan varsa araç düğmeye basamaz; test.girisAdresi olarak girişi doğrudan başlatan adresi verin.',
        ],
      };
    }
    return {
      ayrinti: `TekSifre kayıtlı dönüş adresine (${istemci.girisDonus}) dönmedi (son: ${son.durum} ${son.adres})`,
      ipucu: 'Uygulamanın redirect_uri ayarı istemci.girisDonusAdresleri[0] ile aynı mı?',
    };
  }
  if (geriDonus.durum >= 400) {
    const hataParam = new URL(geriDonus.adres).searchParams.get('error');
    return {
      ayrinti: `uygulamanın dönüş adresi ${geriDonus.durum} döndü${hataParam ? ` (TekSifre hatası: ${hataParam})` : ''}`,
      ipucu: [
        'Kod→token değişimi başarısız olabilir: uygulamanın client_secret değeri TekSifre kaydıyla aynı mı?',
        'state/nonce çerezi kayboluyor olabilir (SameSite/Secure ayarları). Uygulama konsolundaki hatayı okuyun.',
      ],
    };
  }
  if (son.durum >= 400) {
    return { ayrinti: `giriş akışı uygulamada ${son.durum} ile bitti (${son.adres})`, ipucu: 'Uygulama konsolundaki hata günlüğüne bakın.' };
  }
  return null;
}

/** Oturum JSON'unda kullanıcıya ait bir değer arar. */
function kullaniciAlaniBul(veri, kullaniciAdi) {
  const anahtarlar = ['sub', 'subject', 'preferred_username', 'username', 'userName', 'kullaniciAdi', 'kullanici_adi', 'name', 'displayName', 'ad', 'adSoyad', 'email', 'eposta', 'id'];
  const kuyruk = [[veri, '']];
  let adla = null;
  let anahtarla = null;
  while (kuyruk.length) {
    const [v, yol] = kuyruk.shift();
    if (v && typeof v === 'object') {
      for (const [k, d] of Object.entries(v)) {
        const y = yol ? `${yol}.${k}` : k;
        if (typeof d === 'string' && d === kullaniciAdi && !adla) adla = { yol: y, deger: d };
        if ((typeof d === 'string' || typeof d === 'number') && String(d) && !anahtarla && anahtarlar.includes(k)) anahtarla = { yol: y, deger: d };
        if (d && typeof d === 'object') kuyruk.push([d, y]);
      }
    }
  }
  return adla ?? anahtarla;
}

/** Yanlış alarm vermeyecek birkaç basit güvenlik denetimi. */
function guvenlikUyarilari(giris, ayar) {
  const uyarilar = [];
  const { istemci } = ayar;
  // a) Dönüş adresinin (callback) yazdığı uygulama çerezlerinde HttpOnly.
  const geriDonusAdimi = giris.adimlar.find((a) => adresEsit(a.adres, istemci.girisDonus));
  if (geriDonusAdimi) {
    for (const c of geriDonusAdimi.yeniCerezler ?? []) {
      if (!c.httpOnly && c.deger) {
        uyarilar.push(`Uygulamanın girişte yazdığı "${c.ad}" çerezinde HttpOnly yok; sayfadaki bir XSS oturumu çalabilir. Oturum çerezini HttpOnly yapın.`);
      }
    }
  }
  // b) Token'ların URL'de (sorgu ya da # parçası) tarayıcıya sızması.
  const sizanlar = new Set();
  for (const a of giris.gecmis) {
    const adresler = [a.adres, a.konumHam ? new URL(a.konumHam, a.adres).toString() : null].filter(Boolean);
    for (const s of adresler) {
      if (ayniKok(s, ayar.teksifre)) continue;
      if (/[#?&](access_token|id_token|refresh_token)=/i.test(s)) sizanlar.add(new URL(s).pathname);
    }
  }
  for (const p of sizanlar) {
    uyarilar.push(`Token uygulama adresinde (${p}) URL parametresi/parçası olarak taşınıyor; tarayıcı geçmişine ve günlüklere düşer. Token'ları sunucuda ya da HttpOnly çerezde tutun.`);
  }
  // c) Yetkilendirme kodunun callback sonrasında da adres çubuğunda kalması.
  const son = giris.son;
  if (son && !ayniKok(son.adres, ayar.teksifre) && !adresEsit(son.adres, istemci.girisDonus)) {
    const p = new URL(son.adres).searchParams;
    if (p.has('code') && p.has('state')) {
      uyarilar.push('Girişten sonra son sayfanın adresinde hâlâ code/state var; dönüş adresinden sonra temiz bir adrese yönlendirin.');
    }
  }
  // d) Secure olmayan https uygulama çerezi.
  if (geriDonusAdimi && new URL(istemci.girisDonus).protocol === 'https:') {
    for (const c of geriDonusAdimi.yeniCerezler ?? []) {
      if (!c.guvenli && c.deger) uyarilar.push(`https üzerinde yazılan "${c.ad}" çerezinde Secure yok.`);
    }
  }
  return uyarilar;
}

main().catch((e) => {
  console.log(`✗ Beklenmeyen hata: ${e?.stack ?? e}`);
  process.exitCode = 1;
});
