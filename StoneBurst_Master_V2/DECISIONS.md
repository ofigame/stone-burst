# Bağlayıcı kararlar (2026-12-11)

Kullanıcının A0 raporu onayıyla Master V2 şartnamesine eklenen kararlar. Bu dosya 01–17 belgeleri, FIRST30, katalog ve görsellerle çelişirse bu dosya geçerlidir. Belgelerdeki ilgili satırlar bu kararlara göre düzeltildi ve "(D-n)" etiketiyle işaretlendi.

A0 tamamlandı. Yalnız A1 onaylı; A2'ye kullanıcı onayı olmadan geçilmez.

## D1. Mevcut sistemin korunması
- Yeni mod `newSwipeMode` bayrağının arkasında; varsayılan kapalı.
- Blok indirme kodu ve mevcut 1000 bölüm silinmez, yalnız ana oyun akışından ayrılır.
- Oyuncu ilerlemesi: **seçenek A**. Yeni bölüm N, `drop_N` ilerlemesini devralır; yıldızlar, açık bölümler, harita konumu ve kazanımlar korunur.
- Eski kayıtlar silinmez.
- Beş orijinal taş, beyaz karo, logo, küre haritası, yollar ve köprüler değiştirilmez.
- A1 öncesi geri dönüş commit'i: `4a837722`.
- Master V2 paketi repoya eklenir (`StoneBurst_Master_V2/`).

## D2. Engel dayanıklılıkları
Canlar sabit değildir, bölüm verisinden gelir. İlk bölümlerde amaç zorluk değil, başarı ve aksiyon tatminidir.

| Engel | İlk tanıtım | İleri bölümler |
| --- | --- | --- |
| Ahşap kasa | 1 | 2 |
| Çelik kasa | 2 | 3 |
| Buz | 1 | 2 |
| Buzlu kasa | 2 | 4 |
| Kurtarma kafesi | 3 | 4–6 |

Kapı hasar almaz; yalnız ilgili anahtar ya da bağlı mekanizma açar.

## D3. Özel güçler
- 02_SPECIALS'taki roket, bomba, prizma, avcı, yıldırım ve girdap kuralları onaylı.
- Bölüm başına **açık özel güçler listesi**. Tanıtılmamış bir özel gücün şekli normal eşleşme olarak kırılır; özel güç oluşmaz.
- **Yıldırım** 24. bölümden itibaren. Mekanik açıkken her özel güç tetiklenmesi 1 enerji verir; 4 enerjide yıldırım oluşur.
- **Girdap** 25. bölümden itibaren. Oyuncunun başlattığı bir hamlede 3 veya daha fazla eşleşme dalgası olursa 1 şarj; 3 şarjda girdap oluşur.
- Şarjlar yalnız bölüm içinde geçerlidir.
- Özel güçlerin kendi kendini sınırsız üretmesi engellenir.
- Oluşan özel güç doğduğu dalgada otomatik tetiklenmez.
- Uygun boş hücre yoksa oluşum güvenli biçimde ertelenir.
- Bu değerler testlerle dengelenebilir.

## D4. Güçlendiriciler
- Dört güçlendirici: çekiç, bomba, prizma, swap.
- Eski güçlendirici envanterleri (hamle, renk değiştirme, tepsideki roket, Altın Rulo, Kürek) silinmez ve otomatik olarak altına çevrilmez; ayrı korunur. Dönüşüm kararı sonra verilecek.

## D5. Animasyonlar
- Hedef olan taşlar ve nesneler ilgili görev ikonuna uçar.
- Hedef olmayan eşleşmelerin skor katkısı yıldız çubuğuna daha sade, gruplanmış bir enerji efektiyle aktarılır.
- Kırmızı ve beyaz taşların bütün uçması, diğer taşların parçalanması korunur.
- A2 ve A3'te temel aksiyon animasyonları, sesler ve titreşimler bulunur. Nihai animasyonlar A5'te tamamlanır; aksiyon kalitesini değerlendirmek için A5 beklenmez.
- Sesler: mevcut ses kütüphanesi kullanılır (yeni ses dosyası üretilmez).

## D6. Fiziksel mekanikler
- **Dişli:** komşu eşleşme olduğunda dalga başına 90° döner; 4 dönüşte bağlı cihazı (kapı, vana ya da başka mekanizma) çalıştırır.
- Su ve diğer akan malzemeler hücre boyama gibi görünmez; doğal akış, dolum, yüzey hareketi ve tahliye hissi verilir.
- Yılan ve Sokoban (işçi) ana moddan çıkar, bonus bölüm olarak ileride kullanılmak üzere korunur.

## D7. Ekonomi
- 07_REWARDS'taki altın ve sandık miktarları geliştirme ve test ekonomisi için onaylı. Canlı ekonomiye geçmeden ayrı onay alınır.
- Ödül değerleri yapılandırılabilir olur.
- Kristal enerjisi kapalı.
- İlk beş bölüm tamamlanana kadar zorunlu reklam gösterilmez.

## D8. Bölüm tasarımı
- 1. bölüm 7 sütun × 6 satır.
- İlk 30 bölümde FIRST30 belgeleri esas; katalog 1000 bölümün içerik yönünü gösteren taslaktır.
- 08_LEVELS'taki çeşitlilik kuralları, katalogdaki tekrarlı mekanik dağılımının önüne geçer.
- Her bölüm farklı bir tahta, strateji, görev ya da etkileşim sunar; yalnız engel konumu değişen benzer bölüm üretilmez.
- Referans tahtalardaki eksik teknik veri, bölüm üretimi, çözülebilirlik, bot testleri ve zorluk dengesi Claude'un sorumluluğundadır.
- A2 ve A3 sonunda mevcut oynanabilir bölümlerle erken deneyim testi yapılır; ilk 30'un tamamlanması beklenmez.

## D9. Görsel üretim
- Eksik nihai görselleri kullanıcı sağlar. İlk teslim: `Desktop\oyun_kararları\final\StoneBurst_Assets_Batch01–07.zip` (150 PNG). Partilerin kendi notlarına göre bunlar büyütülmüş üretim adaylarıdır, nihai kalite onayı yoktur.
- Güncel tek sanat üretim listesi: `ART_PRODUCTION_LIST.csv` (bu klasörde).
- Prototip görseller yalnız geliştirme sürümünde kullanılır; yayın sürümünde kullanılmaz.
- Crystal Fantasy sanat yönetimi: altın renkli ağır çerçeve, retro panel ve gereksiz görsel kalabalık yok.

## D10. Süreç
- A0 tamamlandı; yalnız A1 onaylı.
- A1 sonunda gerçek taşlar ve beyaz karolarla yeni oyun ekranı telefon ve tablet çözünürlüğünde gösterilir; test sonuçları, değişen dosyalar ve eksikler raporlanır.
