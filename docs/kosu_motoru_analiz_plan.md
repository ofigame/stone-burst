# Şerit Koşusu Motoru — Teknik Analiz ve Aşamalı Plan

Tarih: 2026-12-03. Kaynak: "STONE BURST – 3D ŞERİT KOŞUSU Teknik Mimari ve Uygulama Talimatları" belgesi ve [kosu_dunyalari_tasarim.md](kosu_dunyalari_tasarim.md).

## 1. Mevcut durum analizi

| Konu | Bulgu |
|---|---|
| Unity | 6000.6.4f1 |
| Render Pipeline | **Built-in** (URP değil). SRP Batcher ve URP post-processing yok; GPU Instancing ve Standard shader var. Sis, yumuşak gölge, yansıma küpü, gök yordamsal. |
| Koşu kodu | `Scripts/UI/LaneRun*.cs` (~3.700 satır): `LaneRun` (oturum, hareket, çarpışma, kamera, arayüz), `LaneRunTrack` (yol eğrisi, parkur verisi), `LaneRunCourses` (tasarlanmış parkur), `LaneRunLook` (gök, ışık, dokular, rampa, ağaç/kaya meshleri), `LaneRunWorlds` (9 gezegen tanımı, süsler, alt zemin, gezegen seçici), `RunRewardPlan` (7 bölüme ödül dağıtımı). |
| Yol eğrisi | Spline benzeri: her parça uzunluk + dönüş + yükselme; dönüş ve eğim parça içinde smoothstep ile dağılır → uçlarda eğrilik ve eğim sıfır (teğet ve eğim sürekliliği var). 0,5 m örnekleme; parametre **mesafe (m)**, `t` değil. Sağ vektör hep yatay → burulma yok (paralel taşıma ile aynı sonuç). |
| Yol meshi | Şeritler boyunca örneklenmiş "ribbon"lar: yol yüzeyi, bordür, bordür iç yüzü, şerit çizgisi, arazi şeridi, etek, uçurum. UV ileri yönü gerçek mesafeye bağlı. Köprüler ayrı (tahta, korkuluk, ayak). |
| Karakter | Kullanıcının modeli (`Resources/LaneRun/karakter.fbx`), koşma/el sallama/zafer klipleri. Hareket yol koordinatında (S, x, Y); şerit `SmoothDamp` (~0,15 sn), balistik zıplama (tepe ≈2,3 m, hava ≈0,85 sn), zıplama tamponu, kenar toleransı, kayma (çarpışma tepesi 1,65 → 0,85 m), havada şerit değiştirme ve hızlı iniş. |
| Rampa | Rampa yüzeyi izlenir, ucunda fırlatma hızı; iniş gerçek yüzey yüksekliğine göre (ışınlama yok). Büyük rampada kamera uzaklaşır. |
| Çarpışma | Unity Collider yok: kare başına yol koordinatında kutu sınaması (engelin S ±0,7 m, şerit genişliği, Y0–Y1). Çarpınca sendeleme + kısa dokunulmazlık; boşluğa düşünce ileride güvenli noktada devam; toplananlar kalır. |
| Kamera | Arkadan 5,6 m, yukarıdan 3,3 m; 7 m ilerideki yol noktasına bakar; yanal hareket yarıya indirilmiş; büyük sıçramada uzaklaşma ve FOV artışı; inişte küçük çökme. |
| Gezegenler | 9 dünya kod içinde tanımlı (renk, gök, zemin dokusu, alt zemin, uzak manzara, süs ağırlıkları, engel temaları). Tek sayılı dünyada parkur aynalı. |
| Ödüller | Yıldız (testte toplam yıldıza eklenmiyor), +1/+2/+3 hamle, roket. `RunRewardPlan`: 7 bölüme en az yüklüye dengeli, bölüm başı sınır, kalıcı kayıt, bölüm kazanılınca kullanılmış. Yalnız Test listesi 12. madde. |
| Doğrulama | **Yoktu.** Çözülemez zikzak kullanıcı tarafından bulundu (2026-12-02). |
| Editör aracı | Yok; yalnız ekran yakalama aracı (`CaptureLaneRun`). |

## 2. Belgeyle karşılaştırma

**Var olan ve korunacak:** mesafe tabanlı ilerleme, sürekli eğrilik/eğim, yerel çerçeve, şerit değiştirme, balistik zıplama, rampa fırlatma ve gerçek iniş, kayma ile çarpışma yüksekliği uyumu, çarpışma sonrası toparlanma, boşluk sonrası güvenli nokta, 7 bölüme ödül dağıtımı, gezegen başına ortak motor + tanım.

**Eksik / geliştirilecek:**
1. Çözülebilirlik ve ödül erişim doğrulayıcısı (§14) — **bu adımda başlandı**.
2. Engel ve süs modellerinin bir kısmı hâlâ temel Unity primitive (küp/küre/silindir) — §10 kabul etmiyor. Gezegene özel prosedürel meshler gerekli.
3. Kamera: ileriye tek nokta yerine birden çok örnek, rampa öncesi hazırlık (§16).
4. Yol kesiti: yol kalınlığı, alt yüz, ayrı malzeme alt meshleri, mesh parçalara bölme (§4).
5. Arazi: yol güzergâhını dikkate alan yükseklik alanı, gezegene özel arazi türleri, gerçek krater profili (§6).
6. Su: nehir spline meshi, köpük, şelale (§11) — şu an düz su düzlemi ve basit şelale.
7. Alternatif güzergâh ayrı spline olarak (§21) — şu an "üç güzergâh" şeritlerle.
8. Parkur tanımları ScriptableObject + Unity Editor parkur aracı + Gizmos (§19, §25).
9. Segment tabanlı senaryo üretimi, seed ile tekrar üretim (§26).
10. Performans: meshlerin editörde üretilip asset olarak saklanması, chunk, LOD, havuzlama; gerçek cihazda ölçüm (§24).

## 3. Kullanıcı kararı bekleyen çelişkiler

| Konu | Belge | Şu an | Neden |
|---|---|---|---|
| Zıplama yüksekliği | 0,9–1,2 m, hava 0,65–0,85 sn | **Karar verildi (2026-12-03): belgeye göre** 1,2 m, hava ≈0,69 sn | Kullanıcı: "belgeye göre yapalım sonra beğenmezsem düzeltiriz". Önceki 2,3 m. Yerçekimi 26 → 20; rampa fırlatma hızları uçuş tepesi aynı kalacak şekilde düşürüldü. |
| Yıldızlar | Toplam oyun yıldızına eklenir | Testte eklenmiyor | Test özellikleri ana oyunu etkilemesin kuralı. Bölümlere geçişte açılır. |
| Render Pipeline | SRP Batcher, URP post-processing | Built-in | URP'ye geçiş bütün oyunu etkiler; koşu için gerekmez. Built-in karşılıkları kullanılıyor. |
| Unity Splines paketi | Önerilen | Özel eğri | Mevcut eğri belgenin şartlarını karşılıyor; paket eklemek gerekmiyor. |
| Çarpışma | Box/Capsule Collider | Yol koordinatında kutu sınaması | Belirlenimli, alt adımsız atlama yok (her kare S ±0,7 m), fizik motoru maliyeti yok. Doğrulayıcı aynı kutuları kullanıyor. |

## 4. Aşamalı plan (mevcut mimariye uygun)

Sınıf adları belgedeki sorumluluklara göre, mevcut `LaneRun*` dosya düzeninde:

- **Aşama 1 — Yol motoru:** `RunTrack` → 3B yay uzunluğu tablosu (eğimde gerçek metre), eğrilik/eğim alanları, yol kalınlığı ve alt yüzlü kesit meshi, chunk. Kamera ileri bakış (çok noktalı örnek, rampa hazırlığı).
- **Aşama 2 — Hareket ve fizik:** durum makinesi (Running/Jumping/Sliding/RampLaunch/Airborne/Landing/Stumbling/Recovering/Finished) açık hale getirilir; havada kontrol çarpanı; iniş efekti gezegene göre.
- **Aşama 3 — Çevre:** yol güdümlü arazi yükseklik alanı, gezegen arazi profilleri, krater profili, prosedürel kaya/ağaç/kristal/kaktüs/kemer/fener/uzay yapıları (bevel, organik, UV), nehir ve şelale.
- **Aşama 4 — Engeller ve ödüller:** engel tanımı (LaneMask, RequiredAction, hareket deseni), gezegene özel engel modelleri (tasarım belgesindeki A–E listesi), yıldız desenleri fizikten, alternatif spline güzergâh.
- **Aşama 5 — Doğrulama ve editör:** çözülebilirlik + ödül erişimi (**başladı**), rampa yörüngesi, tepki mesafesi (`hız × (tepki + eylem + pay)`), görünürlük; Runner Track Editor penceresi, Gizmos, hatalı bölüm kırmızı.
- **Aşama 6 — Yeşil Tepe örnek parkuru:** bütün sistemlerle 35–45 sn; **onay olmadan diğer gezegenlere geçilmez.**
- **Aşama 7 — Diğer 8 gezegen:** tanım + çevre modelleri + senaryolar.
- **Aşama 8 — Performans ve entegrasyon:** cihaz testi, ödül ekonomisi, kalıcı kayıt, idempotent ödül işleme.

## 5. Bu adımda yapılan

- `LaneRunValidate`: oyunun kendi hareket kurallarıyla kare kare simülasyon + karar ağacı araması (devam, sol, sağ, zıpla, kay, havada şerit değiştirme ve hızlı iniş, 0,05 sn'de bir), nicelenmiş durum belleği. Sonuç: çözülebilir mi, takılınan en ileri nokta, temiz güzergâhta en çok yıldız, erişilebilen nadir ödüller. Hareketli engeller birden çok başlangıç fazıyla.
- Karar aralığı 0,1 sn, katmanlı ileri arama (her parkur ≈6–10 sn).
- Sonuç: Yeşil Vadi 22/100/300, aynalı ve hareketli engel fazlarıyla **çözülebilir**; tek güzergâhta ~150/180 yıldız; 7 nadir ödülün hepsi erişilebilir.
- **Bulgu ve düzeltme:** zıplama tepesi ≈2,33 m, şerit kapatan (A tipi) engellerin çarpışma tepesi 2,2 m idi → tam zamanlamayla üç şeridi kapatan engelin üstünden atlanabiliyordu. A tipi engel çarpışma tepesi 3,0 m yapıldı (`LaneRunCourses.BlockTop`), oyun ve doğrulayıcı aynı değeri kullanır.
- **Zıplama belgeye göre** (tepe 1,2 m): doğrulayıcı yokuştaki alçak duvarın aşılamadığını buldu (dik yokuşta zemin zıplayandan hızlı yükseliyor); duvar yokuşun başına (87 m) alındı. Sonuç: yıldız 154/180, nadir 7/7.
- Testler: Yeşil Vadi 6 varyant; nadir ödül erişimi; üç şeritlik boşluk, üç şeridi kapatan blok ve duvar+kemer örtüşmesi reddedilir; zıplama ve kayma gerektiren parkur çözülür.
