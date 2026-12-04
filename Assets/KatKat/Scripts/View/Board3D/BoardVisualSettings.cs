using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// Gerçek 3D oyun tahtasının görsel ayarları (2026-12-04, "Stone Burst – Gerçek 3D Katmanlı Oyun Tahtası Mimarisi" §16).
    /// Resources/Board3D/BoardVisualSettings; kod değiştirmeden ölçü, kamera ve ışık denenir. Oyun mantığını etkilemez.
    /// </summary>
    [CreateAssetMenu(menuName = "KatKat/Board Visual Settings", fileName = "BoardVisualSettings")]
    public sealed class BoardVisualSettings : ScriptableObject
    {
        [Header("Taş (prefab ölçüsü, Unity birimi)")]
        public float StoneWidth = 1f;
        public float StoneDepth = 1f;
        // 2026-12-04 (kullanıcı: "Taşları daha kalın yapalım"): 0,32 → 0,42.
        public float StoneHeight = 0.40f;
        public float CellGap = 0.025f;
        public float LayerGap = 0.005f;

        [Header("Tepsi")]
        /// <summary>
        /// 2026-12-04 (kullanıcı: "tahtayı kaldırıp arkaplan görselinde zemine oturt taşları"): kapalıyken tepsi, yuvalar ve tepsi
        /// gölgesi çizilmez; taşlar oyunun arka plan resmine oturur. Taş gölgeleri görünmez bir zemine (yalnız gölgeyi basan dörtgen) düşer.
        /// </summary>
        public bool ShowTray = true;
        /// <summary>Tepsi kapalıyken görünmez zemine düşen gerçek gölgenin koyuluğu (0–1).</summary>
        [Range(0f, 1f)] public float GroundShadow = 0.6f;
        /// <summary>Tepsinin iç tabanı ile en alttaki taşın tabanı arası (0: taş tabana oturur).</summary>
        public float BoardFloorOffset = 0f;
        /// <summary>Taşların dış kenarı ile tepsi iç duvarı arası.</summary>
        // 2026-12-04 (kullanıcı: "tepsinin köşelerine tam yanaşmasın en az 1 hücre boşluk olsun"): bir hücre adımından biraz fazla.
        // 2026-12-04 ikinci tur (kullanıcı: "Ben taşları mutlaka büyük istiyorum. Kenar boşluk olmak zorunda değil, yada biraz boşluk
        // vermen yeterli az"): çeyrek hücre.
        // Üçüncü tur (kullanıcı: "Yanları 4'te 1'e indirebilirsin"): çeyrek hücrenin dörtte biri.
        public float TrayPadding = 0.55f;
        [Min(0f)] public float TrayBackPadding;
        /// <summary>Tepsi kenarının (dudak) dünya genişliği; tepsi modeli bu kenarı verecek ölçekte büyütülür, iç taban esner.</summary>
        public float TrayRimWidth = 0.16f;
        /// <summary>
        /// 2026-12-04 (kullanıcı: "tepsinin derinliğini azaltalım kenarlar çok yüksek. Çok az yüksekliği olsun"): kenar dudağının iç
        /// tabandan yüksekliği ve tabanın tepsi altından yüksekliği (dünya). Model bu yüksekliklere parça parça indirilir.
        /// </summary>
        public float TrayRimHeight = 0.12f;
        // 2026-12-04 (kullanıcı: "taşlara verdiğin eğimi tepsiye de ver"): tepsi gövdesi taş kalınlığında; eğik kamerada taşlar gibi
        // ön yüzü görünür, kenar dudağı yine alçak kalır.
        public float TrayBaseHeight = 0.34f;
        /// <summary>Tepsi renk çarpanı: açık turkuaz kenar ışıkta beyaza patlamasın, kavisi (eğimi) taşlardaki gibi gölgeyle okunsun.</summary>
        [Range(0.4f, 1f)] public float TrayShade = 1f;
        /// <summary>Tepsi pürüzsüzlüğü: mat (taban açık renk yansımayla beyazlaşmasın; kullanıcı görselindeki gibi mat zemin).</summary>
        [Range(0f, 1f)] public float TraySmoothness = 0.45f;

        [Header("Hücre yuvaları")]
        // 2026-12-04 (kullanıcı, görselle: "tepside boş alanları ekteki boş alanlar gibi hücre alanı yap", "bire bir aynı yap"): tepsi
        // tabanında her etkin hücrede açık mavi-gri, yuvarlak köşeli, pahlı karo; aralarında ince oluk.
        /// <summary>Karo kenarı / taş genişliği (oluk = hücre adımı − karo).</summary>
        public float SlotSize = 0.955f;
        public float SlotCorner = 0.16f;
        public float SlotBevel = 0.006f;
        public float SlotHeight = 0.008f;
        // Gamma uzayında yatay yüzey ~1,45 kat aydınlanır: görünen renk ≈ (0,70, 0,80, 0,86) — kullanıcı görselindeki açık mavi-gri.
        public Color SlotColor = new Color(0.42f, 0.55f, 0.66f);
        // 2026-12-04 (kullanıcı: "Tepside boş alanlarıda hücre alanı ile doldur. Taştan boşalan hücreye göre daha sönük yap"): oyun
        // dışı hücreler (şekil boşlukları ve tepsi kenarına kadar olan halka) aynı karo, daha koyu ve gri.
        public Color SlotDimColor = new Color(0.27f, 0.38f, 0.47f);

        [Header("Kamera")]
        // 2026-12-04 (kullanıcı: "Taşlarda 3d görünümü zayıf"): 55° → 48°; taşların yan yüzü ve yığın yüksekliği daha çok görünür.
        // 2026-12-04 (kullanıcı: "kamerayı biraz daha dik açıya alalım, biraz ama çok değil"): 48 → 54.
        [Range(40f, 75f)] public float CameraElevation = 55f;
        /// <summary>Orthographic boyuta eklenen pay (dünya birimi).</summary>
        public float CameraPadding = 0.02f;
        /// <summary>
        /// 2026-12-04 (kullanıcı: "tepside bir eğim olmadığı için dik açıdan tepeden bakılan tepsiye yan açıdan eğimli bakılan taşlar var gibi
        /// duruyor" → "Dene"): perspektifli kamera; uzak kenar daralır, tepsinin eğimi okunur. Kapalıysa dik izdüşüm.
        /// </summary>
        public bool Perspective = false;
        [Range(12f, 60f)] public float FieldOfView = 26f;
        /// <summary>
        /// 2026-12-04 (kullanıcı: "Ekranın en altına tahtanın alt sağ ve sol köşelerini sıfırla"): perspektifte tahta dikeyde ortalanmaz,
        /// tepsinin ön alt köşeleri görünür alanın alt kenarına oturur.
        /// </summary>
        public bool AnchorBottom = false; // 2026-12-04 kullanıcı: "tepsiyi ekranın ortasına doğru çıkart" (alanda ortalı)
        /// <summary>Ekranın tahtaya ayrılan normalize alanı (x, y alttan, genişlik, yükseklik): üst görev paneli ve alt güçlendirici paneli dışında.</summary>
        public Rect BoardViewport = new Rect(0.03f, 0.16f, 0.94f, 0.58f);

        [Header("Işık")]
        // 2026-12-04 (kullanıcı: "gölgeler hatalı"): gölge haritası çok yüksek çözünürlük, gölge mesafesi tahtaya sıkı (BoardRenderer3D),
        // küçük sapma (bias): gölge taşın dibinden başlar, kopuk bulanık leke olmaz.
        public UnityEngine.Rendering.LightShadowResolution ShadowQuality = UnityEngine.Rendering.LightShadowResolution.Medium; // 2026-12-04 kullanıcı: "Gölgelerin uç kısımlarını yumuşatalım" sonra "yüksekteki taşın gölgesi altındaki taşa da düşsün" (orta: yumuşak ama taş üstünde görünür)
        public float ShadowBias = 0.02f;
        public float ShadowNormalBias = 0.04f;
        // 2026-12-04 (kullanıcı: "taşlar çok sönük görünüyor. derinlik daha iyi hissedilmeli"): daha güçlü ve daha yatık ana ışık
        // (uzun gölge çukurlara düşer), güçlü gölge. 2026-12-04 ikinci tur: Gamma renk uzayında ortam + ana ışık toplamı açık renkleri beyaza
        // patlatıyordu (pastel, sönük); ortam kısıldı, ana ışık güçlü: doygun renk, keskin parlama (kullanıcı görseli).
        public float KeyLightIntensity = 1.2f;
        // 2026-12-04 (kullanıcı: "taşların yan kısımlarında gölge var … alttaki taşların renkleri anlaşılmıyor"): kameradan gelen dolgu
        // ışığı güçlü, gölge ve derinlik tonu hafif, metaliklik düşük (metalik yüzey yayınık ışığı yarıya indiriyordu).
        public float FillLightIntensity = 0.4f;
        public Vector2 KeyLightAngles = new Vector2(52f, 135f); // 2026-12-04 kullanıcı: "Taşların gölgesi öne düşsün" — ışık sol arkadan, gölge sağ öne; tam karşıdan değil ki taş üstü kameraya ayna gibi parlamasın
        [Range(0f, 1f)] public float ShadowStrength = 0.75f;
        public Color AmbientSky = new Color(0.52f, 0.55f, 0.60f);
        public Color AmbientEquator = new Color(0.40f, 0.42f, 0.46f);
        public Color AmbientGround = new Color(0.22f, 0.22f, 0.25f);
        [Range(0f, 1.5f)] public float ReflectionIntensity = 0.8f;

        [Header("Derinlik")]
        /// <summary>
        /// Yüksekliğe göre ton: en alttaki katman (taban seviyesi) bu çarpanla koyulaşır, DepthShadeLayers katmanda tam parlaklığa
        /// varır. Az taşlı alanlar çukur gibi okunur (gerçek ortam örtmesine yakın, ucuz).
        /// </summary>
        // 2026-12-04 (kullanıcı: "renkleri sönük"): 0,66 → 0,84; derinliği artık gerçek gölge ve tepsi zemini taşır, renk soluklaşmaz.
        [Range(0.4f, 1f)] public float DepthShadeBottom = 1f;
        /// <summary>2026-12-04 örnek görsel: gerçek zamanlı gölge kapalı, zeminde yumuşak gölge lekesi (taşların üstüne gölge düşmez).</summary>
        public bool SoftShadows = false;
        public bool ContactShadows;
        /// <summary>Tahta ile ekranın yan kenarları arası pay (ekran genişliği oranı) ve alttan kaldırma (ekran boyu oranı).</summary>
        public float ScreenSideMargin = 0.025f;
        public float ScreenBottomLift = 0.03f;
        /// <summary>Gölge lekesi boyu (taş genişliği katı) ve yükseklik başına kayma (x sağa, y kameraya doğru).</summary>
        public float BlobSize = 1.45f;
        public Vector2 BlobOffset = new Vector2(0.025f, 0.08f);
        /// <summary>Tepsi zemininin kenara doğru koyulaşması (0 kapalı).</summary>
        [Range(0f, 1f)] public float FloorVignette = 0f;
        /// <summary>Tepsi iç zemini düz tek renk (ışıksız) ve taşların su yansıması gücü (0 kapalı).</summary>
        public bool FlatFloor = false;
        public Color FloorColor = new Color(0.16f, 0.42f, 0.45f, 1f);
        [Range(0f, 1f)] public float FloorReflection = 0f;
        /// <summary>2026-12-04 (kullanıcı: "Gölge su yansıması gibi olsun ama taş renginde değil gölge renginde olsun ... tahtaya düşen
        /// gölge"): zemine taşların aynalı yansıması biçiminde, gölge renginde bulanık leke (0 kapalı; açıkken tepsi gerçek gölge almaz).</summary>
        [Range(0f, 1f)] public float ReflectionShadow = 0.75f;
        public Color ReflectionShadowColor = new Color(0.0f, 0.10f, 0.12f, 1f);
        /// <summary>Yansıma gölgesinin zeminden sönene dek boyu (dünya birimi; taş katı 0,4 kadar).</summary>
        public float ReflectionShadowFade = 1.6f;
        public int DepthShadeLayers = 4;

        [Header("Malzeme")]
        // 2026-12-04 (kullanıcı: "kendi renk tonlarında parlak ve yansıyan renkte olmalı yüzeyleri"): cilalı (pürüzsüzlük 0,92), biraz
        // metalik (yansıma taşın renginde tonlanır), kendi renginde hafif ışıma (gölgede de doygun).
        // 2026-12-04 üçüncü tur (kullanıcı: "beyaz parlaklık olmasın. Her taş kendi renginde canlı ve parlak olacak"): yarı metalik; yansıma
        // ve parlama taşın kendi renginde tonlanır (metalik olmayan yüzeyde parlama beyazdır).
        [Range(0f, 0.8f)] public float StoneMetallic = 0.05f;
        [Range(0.7f, 0.98f)] public float StoneSmoothness = 0.84f;
        [Range(0.7f, 0.98f)] public float StoneSideSmoothness = 0.84f;
        [Range(0f, 0.6f)] public float StoneEmission = 0.18f;

        [Header("Fizik")]
        /// <summary>Üst taş çarpıştırıcılarının katmanı (dokunma ışını yalnız bu katmana).</summary>
        public int StoneLayer = 30;

        public float CellSizeX => StoneWidth + CellGap;
        public float CellSizeZ => StoneDepth + CellGap;
        public float LayerStep => StoneHeight + LayerGap;

        private static BoardVisualSettings _default;
        public static BoardVisualSettings Default
        {
            get
            {
                if (_default != null) return _default;
                _default = Resources.Load<BoardVisualSettings>("Board3D/BoardVisualSettings");
                if (_default == null) _default = CreateInstance<BoardVisualSettings>();
                return _default;
            }
        }

        /// <summary>Kamera/ışık ayarı değişti mi (yeniden sığdırma için; her karede taş başına iş yok).</summary>
        public int ViewHash()
        {
            unchecked
            {
                int h = CameraElevation.GetHashCode();
                h = h * 31 + CameraPadding.GetHashCode();
                h = h * 31 + Perspective.GetHashCode();
                h = h * 31 + FieldOfView.GetHashCode();
                h = h * 31 + AnchorBottom.GetHashCode();
                h = h * 31 + BoardViewport.GetHashCode();
                h = h * 31 + KeyLightIntensity.GetHashCode();
                h = h * 31 + FillLightIntensity.GetHashCode();
                h = h * 31 + KeyLightAngles.GetHashCode();
                h = h * 31 + ShadowStrength.GetHashCode();
                h = h * 31 + SoftShadows.GetHashCode();
                h = h * 31 + ScreenSideMargin.GetHashCode();
                h = h * 31 + ScreenBottomLift.GetHashCode();
                h = h * 31 + ReflectionIntensity.GetHashCode();
                h = h * 31 + ShadowBias.GetHashCode();
                h = h * 31 + ShadowNormalBias.GetHashCode();
                return h;
            }
        }

        public int LayoutHash()
        {
            unchecked
            {
                int h = StoneHeight.GetHashCode();
                h = h * 31 + CellGap.GetHashCode();
                h = h * 31 + LayerGap.GetHashCode();
                h = h * 31 + BoardFloorOffset.GetHashCode();
                h = h * 31 + TrayPadding.GetHashCode();
                h = h * 31 + TrayBackPadding.GetHashCode();
                h = h * 31 + (ShowTray, GroundShadow).GetHashCode();
                h = h * 31 + TrayRimWidth.GetHashCode();
                h = h * 31 + TrayRimHeight.GetHashCode();
                h = h * 31 + TrayBaseHeight.GetHashCode();
                h = h * 31 + TrayShade.GetHashCode();
                h = h * 31 + TraySmoothness.GetHashCode();
                h = h * 31 + DepthShadeBottom.GetHashCode();
                h = h * 31 + BlobSize.GetHashCode();
                h = h * 31 + BlobOffset.GetHashCode();
                h = h * 31 + FloorVignette.GetHashCode();
                h = h * 31 + FlatFloor.GetHashCode();
                h = h * 31 + FloorColor.GetHashCode();
                h = h * 31 + FloorReflection.GetHashCode();
                h = h * 31 + (ReflectionShadow, ReflectionShadowColor, ReflectionShadowFade).GetHashCode();
                h = h * 31 + DepthShadeLayers;
                h = h * 31 + StoneEmission.GetHashCode();
                h = h * 31 + (SlotSize, SlotCorner, SlotBevel, SlotHeight, SlotColor, SlotDimColor).GetHashCode();
                h = h * 31 + StoneSmoothness.GetHashCode();
                h = h * 31 + StoneMetallic.GetHashCode();
                return h;
            }
        }
    }
}
