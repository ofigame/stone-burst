# 1.0.27 (kod 28) — Google Play üretim sürüm notları

Kullanıcı (2026-11-30, Play'deki gerçek sürüm, Android): "Kalpler bitti reklam izleyerek 1 can almak istedim. reklamı izledim
fakat can vermedi. günlük bulmacaya girmek için reklam izlemek gerekiyor izledim ama girmedi"; "sen sorunu bulduğundan eminsen
androide versiyon yolla".
Neden: Android'de (AdMob + Unity Ads arabulucu) ödül geri çağrısı reklamın kapanma olayından sonra gelebiliyor; oyun kapanınca
hemen karar verdiği için ödül "iptal" sayılıyordu. Düzeltme a25d1f05 (kapanınca ödül 2 sn beklenir, tanı günlüğü). AdMob
eşlemesi denetlendi: "Stone Burst Ödüllü Android - Unity" grubu, ödüllü birim 9721541294 ↔ Unity BP_Rewarded_Android (doğru).
Ayrıca a84a24ff: tablette küre harita kenardan kenara.
Derleme: `KATKAT_ANDROID_VERSION_CODE=28 KATKAT_ANDROID_VERSION_NAME=1.0.27` + BuildAndroidStore (gerçek reklam birimleri).
Paket: `Builds/Android/StoneBurst-1.0.27-28.aab`.

## Yenilikler

<tr-TR>
• Reklam izleyerek kalp alma ve günlük bulmacaya giriş düzeltildi
• Tablette harita artık ekranı kenardan kenara dolduruyor
</tr-TR>

<en-US>
• Fixed: watching an ad now always gives the heart or opens the daily puzzle
• On tablets the map now fills the screen edge to edge
</en-US>

<de-DE>
• Behoben: Nach einem Werbevideo gibt es jetzt immer das Herz bzw. den Zugang zum Tagesrätsel
• Auf Tablets füllt die Karte jetzt den ganzen Bildschirm
</de-DE>

<es-ES>
• Corregido: ver un anuncio ahora siempre da el corazón o abre el puzle diario
• En tabletas el mapa ahora ocupa toda la pantalla
</es-ES>

<ar>
• تم الإصلاح: مشاهدة الإعلان تمنحك الآن القلب أو تفتح اللغز اليومي دائمًا
• على الأجهزة اللوحية تملأ الخريطة الشاشة بالكامل الآن
</ar>

<it-IT>
• Corretto: guardare un video ora dà sempre il cuore o apre il puzzle del giorno
• Sui tablet la mappa ora riempie tutto lo schermo
</it-IT>

<fr-FR>
• Corrigé : regarder une pub donne maintenant toujours le cœur ou ouvre le puzzle du jour
• Sur tablette, la carte remplit maintenant tout l'écran
</fr-FR>

<ja-JP>
• 修正:広告を見るとハートの獲得やデイリーパズルへの参加が必ずできるようになりました
• タブレットでマップが画面いっぱいに表示されるようになりました
</ja-JP>

<ko-KR>
• 수정: 광고를 보면 이제 항상 하트를 받거나 데일리 퍼즐에 들어갈 수 있어요
• 태블릿에서 지도가 화면 전체를 채워요
</ko-KR>
