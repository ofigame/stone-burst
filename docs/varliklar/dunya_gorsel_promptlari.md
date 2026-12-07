# Dünya görselleri: oyun arka planı ve taş zemin promptları

Yeni küre haritada 9 gezegen var; her biri haritada 70 bölüm sürüyor (10 karo x 7 bölüm). 630. bölümden sonra sıra başa dönüyor.

**Renk kodları** her gezegenin harita görselinden ölçüldü: yolun dışındaki zeminde en çok yer kaplayan 5 renk, yüzdeleriyle. Promptlarda bu kodlar var; görsel haritadaki gezegenin tonunda çıkmalı.

| Sıra | Gezegen | Bölümler | Kimlik | Harita renkleri (çoktan aza) |
|---|---|---|---|---|
| 1 | Yeşil Tepe | 1–70 | `tepe` | #8AD109 %35, #C4EB17 %22, #54AC21 %21, yol #F1CC96 %13, deniz #61D7F2 %9 |
| 2 | Fenerli Bahçe | 71–140 | `bahce` | #9FB717 %55, #DFC825 %21, yol #ECBC7E %13, #8C7E1F %10 |
| 3 | Kayalı Ada | 141–210 | `ada` | deniz #1299EE %37, kaya #B9B6BA %21, kum #F2B96C %19, #28659D %13 |
| 4 | Küre Şehir | 211–280 | `sehir` | kaldırım #C6A4C3 %56, yol #F6C082 %22, #8C768D %9, çit #649408 %7 |
| 5 | Kristal Çöl | 281–350 | `col` | #F6AE37 %44, #FCD26E %29, #AA752B %15, mor kristal #D0BFED |
| 6 | Bulut Adası | 351–420 | `bulut` | #C6B8F5 %32, #EEDFF8 %27, #9997F1 %23, yol #F7B997 %13 |
| 7 | Neon Gezegen | 421–490 | `neon` | #5B2DB3 %38, #7F53E5 %22, #2F167B %16, #BE9AFA %13 |
| 8 | Kızıl Gezegen | 491–560 | `kizil` | #EB4F1B %43, #AC261C %26, #FBA75D %17, #5F0F2E %11, kristal #CA32D6 |
| 9 | Kristal Ay | 561–630 | `ay` | #8992B9 %35, #5B648D %22, #BFC8E8 %21, #213065 %14 |

## Ölçüler ve kurallar
- **Arka plan** (`cave_<kimlik>.png`): **stüdyo ortamı**
  - Boş, kenarsız fotoğraf stüdyosu: zemin duvara kıvrılarak geçiyor, yukarıdan 2-3 spot ışık iniyor, altta ortada aydınlık bir ışık havuzu var. Köşelere doğru yumuşak kararma.
  - Renk dünyanın birebir aynısı olmak zorunda değil, onu çağrıştırsın; kodlar yalnız yön veriyor.
  - **Oran 3:4**, ideal ölçü 1536x2048. Tablete tam oturur. Telefonda yanlar kırpılır, üst ve alt tam görünür. Stüdyo zemini her yerde aynı olduğu için bir şey kaybolmaz.
  - Spot ışıklar ve ışık havuzu **ortadaki %60'lık genişlikte** kalsın ki telefonda da görünsün.
  - Hiç nesne yok: kaya, bitki, kristal, dekor yok.
- **Taş zemin** (`ledge_<kimlik>.png`):
  - Saydam PNG, **4:1**.
  - Orta levhalar haritadaki yolun bej-şeftali taşı renginde.
  - İki uçtaki başlıklar gezegenin zemin renginde ve süslerinde.
- **Stil:** Tüm görseller stüdyo ışığında: yukarıdan yumuşak spot ışık, parlak cilalı yüzeyler, hafif 3D çizgi film kalitesi. Yazı, karakter ve logo yok.
- **Üretici referans görsel kabul ediyorsa:** o gezegenin harita görselini (`docs/varliklar/gorseller/harita/yeni/`) stil ve renk referansı olarak ekle. En güçlü tutturma budur.

## Olumsuz prompt
```
gloomy, muddy, desaturated, text, letters, watermark, logo, characters, people, objects in the center, busy center, harsh shadows, photorealistic, frame, border
```

---

## 1. Yeşil Tepe (`tepe`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, fresh lime and spring green tones (around #8AD109) with soft yellow-green light, two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut stone slabs in warm peach beige #F1CC96, both ends have raised rounded grassy caps in lime green #8AD109 and #54AC21 with yellow-green #C4EB17 highlights, small grass tufts and glowing purple crystals, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, saturated cheerful colors, clean outline, no text, isolated
```

## 2. Fenerli Bahçe (`bahce`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, warm olive green and golden meadow tones (around #9FB717 and #DFC825), two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut stone slabs in warm peach beige #ECBC7E, both ends have raised rounded meadow caps in olive green #9FB717 with golden #DFC825 highlights, a small glowing street lantern, white daisies and a short wooden fence, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, saturated cheerful colors, clean outline, no text, isolated
```

## 3. Kayalı Ada (`ada`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, bright sea blue and turquoise tones (around #1299EE) with a hint of sandy warmth, two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut stone slabs in sandy beige #F2B96C with a little blue #1299EE water splash at the base, both ends have raised rounded light grey #B9B6BA sea rock caps with a red starfish, seashells and small green plants, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, saturated cheerful colors, clean outline, no text, isolated
```

## 4. Küre Şehir (`sehir`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, soft lavender pink and mauve tones (around #C6A4C3) with warm peach light, two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut stone slabs in warm peach #F6C082, both ends have raised rounded lavender #C6A4C3 stone planter caps with green #649408 hedge bushes and a small black street lamp, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, saturated cheerful colors, clean outline, no text, isolated
```

## 5. Kristal Çöl (`col`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, warm golden amber and sand tones (around #F6AE37 and #FCD26E), two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut sandstone slabs in light gold #FCD26E, both ends have raised rounded sandstone caps in orange sand #F6AE37 and #AA752B with a small cactus with a pink flower, dry grass and glowing purple crystals, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, saturated cheerful colors, clean outline, no text, isolated
```

## 6. Bulut Adası (`bulut`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, dreamy pastel lavender and lilac tones (around #C6B8F5 and #EEDFF8), two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform resting on clouds, wide 4:1, transparent background, middle made of smooth cut stone slabs in soft peach #F7B997, both ends have raised fluffy swirly cloud caps in lavender #C6B8F5 and white lilac #EEDFF8 with periwinkle #9997F1 shading and small glowing pink crystals, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, saturated pastel colors, clean outline, no text, isolated
```

## 7. Neon Gezegen (`neon`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, vivid violet and deep indigo tones (around #5B2DB3 and #7F53E5) with a neon lavender glow, two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut stone slabs in warm peach #F6AA73, both ends have raised rounded alien rock caps in violet #5B2DB3 and #7F53E5 with glowing bright blue crystal clusters and lavender #BE9AFA neon cracks, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, vivid neon colors, clean outline, no text, isolated
```

## 8. Kızıl Gezegen (`kizil`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, rich red-orange and deep crimson tones (around #EB4F1B and #AC261C), two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut stone slabs in light orange peach #FBA75D, both ends have raised layered rock caps in red-orange #EB4F1B and deep red #AC261C with glowing magenta #CA32D6 crystals, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, saturated vivid colors, clean outline, no text, isolated
```

## 9. Kristal Ay (`ay`)
**Arka plan**
```
Clean seamless photo studio backdrop for a mobile puzzle game, vertical 3:4, empty infinity cove studio with a smooth curved floor-to-wall transition, cool periwinkle grey and night blue tones (around #8992B9 and #213065), two or three soft spotlights shining down from the top center creating gentle cones of light and a bright pool of light on the floor at the bottom center, smooth soft gradients, darker soft falloff toward the corners, subtle vignette, polished glossy cartoon render quality, completely empty, no objects, no props, no text, no characters
```
**Taş zemin**
```
Bright glossy stylized 3D cartoon mobile game asset, front view of a long flat stone ledge platform, wide 4:1, transparent background, middle made of smooth cut stone slabs in warm peach #F8C487, both ends have raised rounded moon rock caps in periwinkle grey #8992B9 and slate blue #5B648D with pale #BFC8E8 highlights, small craters and glowing ice blue crystals, lit by soft studio spotlights from above with a gentle glossy highlight and a soft contact shadow, crisp cool colors, clean outline, no text, isolated
```

---

Ürettiğin görselleri `docs/varliklar/gorseller/dunya/` klasörüne koy (ör. `cave_tepe.png`, `ledge_tepe.png`). Ton yine biraz kayarsa oyuna koyarken bu renk kodlarına göre ben de düzeltebilirim.
