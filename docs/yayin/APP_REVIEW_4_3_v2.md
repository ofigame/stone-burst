# App Review — 4.3(a) ikinci yanıt ve yeni yapı (2026-11-29)

Durum: Apple 2026-11-29 21:18'de 1.0 (yapı 14, 14 Kasım gönderimi) için "The issues we previously identified still need your attention" yazdı (4.3(a) Design – Spam; inceleme iPad Air 11"). O günden beri incelemeye yeni yapı gitmemişti.

Kullanıcı (2026-11-29): "Oyunda özgünlüğe özen gösterelim ve spama düşmesin diğer oyunlarla çakışmasın. Oyunumuzdaki diğer oyunlardan en büyük farklılığı katmanlı yapısı ve sürükle bırak ile patlatma yok direkt grupları patlatıp katmanlar soyuluyor ve su bölümleri taş toplama bölümleri var. Oyunumuzun özgün oluşunu en iyi şekilde vurgulayalım. Video çekelim videoyu youtube da liste dışı yayınlayıp ekleyelim. Videoda özellikle sulu bölümleri çakıllı bölümleri ve taş toplama bölümlerini koyalım."; "inceleme ekibi gerçek sürüm istiyorsa reklamlı tam sürüm gönder".

Yeni yapı: test altını kapalı (gerçek AdMob birimleri), gerçek para kapalı; mağazada yalnız SB Gold ile alınan kalpler ve güçlendiriciler ("Yakında" kartları kaldırıldı).

Video: `Builds/Video/StoneBurst_review_gameplay_en.mp4` (gerçek oynanış, yazısız, kapaksız; kullanıcı: 'App Store Connect videosu gerçek video olacak'), YouTube'da liste dışı: https://www.youtube.com/watch?v=scb5WnpZoMk.

---

## (A) Reply to App Review

Kullanıcı (2026-11-29): "Oyunun özgün olduğunu diğer bu tarzdaki oyunlar gibi sürükle bırak ile değil grupları patlatıp alt katmanlar ile geniş gruplar elde edip oyunu kısıtlı hamlelerle veya süre ile bitirmeye çalışmak … Bunları detaylı şekilde belirtelim". Kurallar koddan doğrulandı (RulesEngine: otomatik zincir yok; grup 4 + çakıl → Kürek, 5–6 Roket, 7 Çift Roket, 8+ Altın Rulo; çakıl 3 sessiz hamlede yayılır, yalnız Kürek siler).

```
Hello App Review team,

Thank you for the review. We have submitted a new build, the full release version with live ads, and would like to explain in detail why Stone Burst is not a repackaged tile or match-3 game.

1. No swapping, no sliding, no matching by moving stones
In most games of this genre the player swaps or drags pieces to line them up. In Stone Burst stones are never moved to make a match. The player taps a group of three or more touching stones of the same color, and that group is peeled, not simply removed.

2. Layered stacks: the board has depth
Every cell is a stack of stone layers and only the top layer is visible. A tap peels exactly one layer from each stone in the group and reveals the colors underneath. The real puzzle is reading what lies below: peeling small groups in the right order joins hidden layers into larger groups.

3. No automatic cascades
Nothing bursts by itself. There are no gravity chains and no lucky cascades: every burst is the result of the player's tap or of a special stone the player chose to use. Each level is a planning puzzle, not a game of chance.

4. Bigger groups, better tools
The size of the group the player builds decides the reward: 5-6 stones create a Rocket, 7 a Double Rocket and 8 or more a Golden Roll that clears every stone of a chosen color. On gravel levels a group of 4 creates a Shovel. Special stones wait in a tray and are used whenever the player decides, without spending a move.

5. Level types built on the layers
- Water Bucket levels: water-filled stones drain into a bucket as their layers are peeled; the player sends the bucket to fill the water goal before the timer runs out, and must avoid tapping bomb stacks that crack the bucket.
- Gravel levels: gravel blocks cells and spreads to a neighbouring cell when that area is left alone for three moves; only the Shovel clears it.
- Bag levels: peeled stones are collected into a bag with its own goal.
- Every level must be finished within a limited number of moves or before a timer runs out.

6. Content
A globe-shaped Journey map with 1,000 handcrafted levels, each verified to be solvable by our own solver, rule levels (Exact Moves, Don't Touch the Bombs, Scarce Color and more), a daily puzzle, collection stones and leaderboards.

This gameplay video, recorded from the submitted build, starts on the Journey map and plays three levels from start to finish: a gravel level (level 120, Rocket, Golden Roll and the Shovel), a Water Bucket level (level 123) and a regular level (level 125):
https://www.youtube.com/watch?v=scb5WnpZoMk

Stone Burst is an original game designed and built from scratch by our studio. It is not based on a template and shares no code or assets with other apps.

Best regards,
The Ofigame team
```

## (B) App Review Information → Notes

```
Stone Burst is a single-player puzzle game built on layered stone stacks.

HOW IT IS DIFFERENT
- No swapping, sliding or dragging stones to make matches. The player taps a group of 3+ touching stones of the same color.
- Every cell is a stack of layers. A tap peels only the top layer of each stone in the group and reveals the color underneath, so peeling in the right order joins hidden layers into larger groups.
- No automatic cascades: every burst comes from the player's tap or a special stone the player uses.
- Group size decides the reward: 5-6 = Rocket, 7 = Double Rocket, 8+ = Golden Roll; on gravel levels 4 = Shovel. Specials wait in a tray and cost no move.
- Each level must be finished within limited moves or before a timer runs out.

WHERE TO SEE IT
- Levels 1-5: short tutorial on small boards.
- Level 15: Bag level (peeled stones are collected into a bag).
- Level 19: Water Bucket level (water drains into the bucket; tap Send to fill the goal; do not tap bomb stacks).
- Level 45: Gravel level (gravel spreads if left alone; only the Shovel clears it).
- Map > Daily: a new rule puzzle every day.
Gameplay video recorded from this build (levels 120 gravel, 123 water bucket, 125 regular): https://www.youtube.com/watch?v=scb5WnpZoMk

This is the full release build with live ads (optional rewarded ads and ads between levels). No account or login is needed; regular levels play offline. There are no real-money purchases: SB Gold is earned from daily puzzles and collection stones and spent on hearts and boosters.

ABOUT THE 4.3(a) REJECTION
We understand the app was rejected for similarity, but we respectfully disagree. Stone Burst was designed from scratch around its own mechanics: layered stone stacks that are peeled one layer per tap, no swapping or dragging, no automatic cascades, and Water Bucket, Gravel and Bag levels built on those layers. Could you please tell us which apps you consider Stone Burst to be similar to, and which parts (binary, metadata or concept) you find similar? This would help us address your concerns directly.
```

Son paragraf 2026-11-30'da eklendi (kullanıcı: "benzerlikten dolayı reddediyorsunuz fakat oyunumda özgün birçok özellik var ve hangi oyunlara benzettiğinizi öğrenmek isterim"; "Nota ekle"). Yapı incelemedeyken yazışmada yanıt düğmesi olmadığı için mesaj yerine nota eklendi; not 2071 karakter.

## (C) en-US Promotional Text (170)

```
Tap a group, peel a layer, reveal the colors below. No swapping, no sliding: plan every layer in water, gravel and bag levels.
```

## (D) en-US Description

```
Stone Burst is a puzzle game about peeling layered stone stacks.

You never swap or slide stones to make matches. Every cell is a stack of stone layers. Tap three or more touching stones of the same color: only their top layer peels off and the colors underneath are revealed. Moves are limited, so plan which layer to uncover next.

Level types built on layers:
• Water Bucket levels: peel water-filled stones, let the water drain into the bucket and send it to fill the goal before time runs out
• Bag levels: collect the peeled stones into the bag
• Gravel levels: clear the gravel with the Shovel
• Rule levels such as Exact Moves, Don't Touch the Bombs and Scarce Color, plus boss levels

Also inside:
• 1,000 handcrafted levels on a globe-shaped Journey map, every one verified to be solvable
• Special stones: the Rocket and the Golden Roll, kept in a tray and used without spending a move
• Boosters: +3 Moves, Recolor and Bomb
• A new daily puzzle every day
• Collection stones, world and country leaderboards
• Regular levels play without an internet connection

Stone Burst is free to play. It contains optional rewarded ads (extra moves, hints, hearts) and ads between levels.
```
