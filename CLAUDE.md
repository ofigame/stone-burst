# Stone Burst (KatKat) — çalışma talimatı

Yeni oyun sisteminin tasarım otoritesi `StoneBurst_Master_V2/` klasörüdür. Okuma sırası:

1. `StoneBurst_Master_V2/DECISIONS.md` — kullanıcının bağlayıcı kararları (2026-12-11), çelişkide geçerli olan.
2. `StoneBurst_Master_V2/CLAUDE.md` ve `MASTER.md`.
3. `StoneBurst_Master_V2/docs/01–17`, `levels/README.md`, `levels/FIRST30.md`.
4. Sanat: `StoneBurst_Master_V2/ART_PRODUCTION_LIST.csv` (tek güncel üretim listesi).

Değişmez kurallar:
- Beş orijinal taş, beyaz karo, logo, küre haritası, yollar, köprüler ve oyuncu kayıtları değiştirilmez.
- Yeni mod `newSwipeMode` bayrağının arkasındadır, varsayılan kapalı; blok indirme kodu ve 1000 bölümü silinmez.
- Kapılar A0–A7 (17_ACCEPTANCE); her kapı kullanıcı onayı ister. Onay olmadan sonraki kapıya geçilmez.
- Prototip görseller yalnız geliştirme sürümünde.
- Commit, push ve mağaza derlemesi yalnız kullanıcı isteyince.
- Rapor ve arayüz dili Türkçe.
- Shader.Find yerine Resources.Load (derlemede siyah ekran olur).
