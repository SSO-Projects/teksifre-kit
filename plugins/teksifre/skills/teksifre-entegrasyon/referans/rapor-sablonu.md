# Rapor şablonu — `docs/teksifre-entegrasyonu.md`

Kısa, dosya:satır referanslı, Türkçe yaz. Okuyucu: projenin geliştiricileri ve TekSifre yöneticisi.

```markdown
# <Otomasyon adı> ↔ TekSifre Entegrasyonu

> Durum: <İnceleme bitti, kod değişikliği başlamadı | Entegrasyon sürüyor | Yerel test N/N geçti> (Son güncelleme: GG.AA.YYYY)
> Yol: <A — Dönüştürme | B — Yarım | C — Baştan kurulum>

## 1. Nedir?
Ne işe yarar, kimler kullanır (öğrenci / akademik / idari / kurum dışı), teknoloji (dil, çatı, veritabanı).

## 2. Şu anki durum
| Konu | Bugün |
|---|---|
| Giriş | ... (dosya:satır) |
| Oturum | ... |
| Roller | ... |
| Parola işleri | ... |
| Veri kapsamı | ... |
| Port | ... |

## 3. Uyumluluk özeti
| # | Madde | Durum (UYUYOR / KISMEN / UYMUYOR) | Not |
|---|---|---|---|
| 1 | OIDC Code + PKCE | | |
| 2 | İstemci türü (gizli/açık) | | |
| 3 | `sub` ile kullanıcı eşleme | | |
| 4 | Çoklu rol (`role` dizisi) | | |
| 5 | Uygulama rolleri ↔ TekSifre rolleri | | |
| 6 | Veri kapsamı (`department`, `student_no`) | | |
| 7 | Çıkış + back-channel logout | | |
| 8 | Kendi giriş/parola ekranları | | |

## 4. Hedef mimari
Kısa şema: tarayıcı → uygulama → TekSifre, back-channel yönü.

## 5. Rol eşlemesi
Her uygulama rolü için kaynağı yaz (kural: `kurallar.md` §2).
| Uygulama rolü | Kaynak | Nasıl belirlenir |
|---|---|---|
| ... | TekSifre (tür / `BolumBaskani` / yönetici rolü) ya da Uygulama (panelden atanır) | ... |

Ayrıca: rol atama ekranı var mı, rol her istekte doğrulanıyor mu, "yetkiniz yok" sayfası var mı,
uygulama rol adlarından TekSifre rolüyle aynı olan var mı.

## 6. Yapılacaklar
> Ortak paket: <TekSifre.Client.AspNetCore | @teksifre/client>
- [ ] dosya: ne yapılacak (zorluk)

## 7. TekSifre kaydı
`teksifre-istemci.json` özeti (client_id, tür, adresler, izinli roller, yeni roller).

## 8. Dikkat edilecekler

## 9. Açık kararlar
- [ ] ... → karar: ...

## 10. Önerilen sıra
```
