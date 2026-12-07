# Yapılacaklar (kullanıcının sonra yapılacak listesi)

Kullanıcı (2026-11-08): "şimdi yazacaklarımı listeye al sonra yapıcaz."

1. **Oyunda geri al ve duraklat düğmelerine basınca simgeleri kayboluyor.** (ui3 tasarımı sonrası; telefonda/exe'de görülen)

Kullanıcı (2026-12-07), blok indirme ana oyunu için:

2. **7 kolonlu bölümlerde yukarıdan inen blok 4 değil 3 taş olsun.**
3. **Kasa + buz dizilimleri birlikte kurulsun.** Dizilimin bir kısmı kasa, bir kısmı buz olsun:
   - V diziliminde V'nin bir kolu kasa, öbür kolu buz.
   - Piramitte üst sıralar buz, alt sıralar kasa.
4. **Bir tarz art arda en az 3 bölüm sürsün; bölümler her seferinde değişmesin, yalnız zorluk değişsin.**
   - Şu anki durum: "renk" tarzı blok halinde sürüyor ama içinde kasa dizilimi her bölümde değişiyor (örnek: 5 stairsL, 6 towers, 7 bowl, 8 boş, 9 pyramid).
   - Yapılacak: tarz = akış türü + kasa/buz dizilimi. Dizilim en az 3 bölüm aynı kalsın; bölümden bölüme yalnız hamle, görev, renk sayısı, kasa zırhı gibi zorluk ayarları değişsin.
5. ~~**Oyun arka planı ve taş zemin haritadaki 9 gezegene bağlansın.**~~ Yapıldı (2026-12-07): stüdyo arka planları ve gezegen taş zeminleri DropHud/cave_<id>, ledge_<id>; ThemeDefinition.PlanetId.
6. **"Fenerli Bahçe" gezegeninin adı "Papatya Köyü" olsun** (71–140. bölümler). 9 dilde `strings.txt` `planet.2`, `MenuView.Globe.cs` `PlanetNames`, `MapMotion.cs` yorumu ve `docs/varliklar/dunya_gorsel_promptlari.md` güncellenecek.
7. ~~**Akan bölümlerde malzeme gezegene göre.**~~ Yapıldı (2026-12-07, `tools/drop-levels.js` PLANET_FLOW): 141. bölümden sonra Yeşil Tepe/Papatya Köyü/Kayalı Ada su, Küre Şehir çakıl+su, Kristal Çöl kum, Bulut Adası kar, Neon çakıl+su, Kızıl Gezegen lav, Kristal Ay çakıl. 1–140 tanıtımlar aynı. Günlükler de dropLevel'in gezegenine göre.
