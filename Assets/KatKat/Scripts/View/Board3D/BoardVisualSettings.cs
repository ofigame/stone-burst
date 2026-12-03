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
        public float StoneHeight = 0.32f;
        public float CellGap = 0.025f;
        public float LayerGap = 0.005f;

        [Header("Tepsi")]
        /// <summary>Tepsinin iç tabanı ile en alttaki taşın tabanı arası (0: taş tabana oturur).</summary>
        public float BoardFloorOffset = 0f;
        /// <summary>Taşların dış kenarı ile tepsi iç duvarı arası.</summary>
        public float TrayPadding = 0.22f;
        /// <summary>Tepsi kenarının (dudak) dünya genişliği; tepsi modeli bu kenarı verecek ölçekte büyütülür, iç taban esner.</summary>
        public float TrayRimWidth = 0.42f;
        /// <summary>
        /// 2026-12-04 (kullanıcı: "tepsinin derinliğini azaltalım kenarlar çok yüksek. Çok az yüksekliği olsun"): kenar dudağının iç
        /// tabandan yüksekliği ve tabanın tepsi altından yüksekliği (dünya). Model bu yüksekliklere parça parça indirilir.
        /// </summary>
        public float TrayRimHeight = 0.12f;
        // 2026-12-04 (kullanıcı: "taşlara verdiğin eğimi tepsiye de ver"): tepsi gövdesi taş kalınlığında; eğik kamerada taşlar gibi
        // ön yüzü görünür, kenar dudağı yine alçak kalır.
        public float TrayBaseHeight = 0.34f;
        /// <summary>Tepsi renk çarpanı: açık turkuaz kenar ışıkta beyaza patlamasın, kavisi (eğimi) taşlardaki gibi gölgeyle okunsun.</summary>
        [Range(0.4f, 1f)] public float TrayShade = 0.78f;

        [Header("Kamera")]
        [Range(40f, 75f)] public float CameraElevation = 55f;
        /// <summary>Orthographic boyuta eklenen pay (dünya birimi).</summary>
        public float CameraPadding = 0.15f;
        /// <summary>Ekranın tahtaya ayrılan normalize alanı (x, y alttan, genişlik, yükseklik): üst görev paneli ve alt güçlendirici paneli dışında.</summary>
        public Rect BoardViewport = new Rect(0.03f, 0.16f, 0.94f, 0.58f);

        [Header("Işık")]
        public UnityEngine.Rendering.LightShadowResolution ShadowQuality = UnityEngine.Rendering.LightShadowResolution.High;
        // 2026-12-04 (kullanıcı: "taşlar çok sönük görünüyor. derinlik daha iyi hissedilmeli"): daha güçlü ve daha yatık ana ışık
        // (uzun gölge çukurlara düşer), aydınlık ortam, güçlü gölge.
        public float KeyLightIntensity = 1.15f;
        public float FillLightIntensity = 0.3f;
        public Vector2 KeyLightAngles = new Vector2(42f, 145f); // sol arka üstten: gölge sağ öne, ön duvarlar koyu
        [Range(0f, 1f)] public float ShadowStrength = 0.9f;
        public Color AmbientSky = new Color(0.74f, 0.76f, 0.80f);
        public Color AmbientEquator = new Color(0.56f, 0.57f, 0.60f);
        public Color AmbientGround = new Color(0.30f, 0.30f, 0.32f);
        [Range(0f, 1f)] public float ReflectionIntensity = 0.7f;

        [Header("Derinlik")]
        /// <summary>
        /// Yüksekliğe göre ton: en alttaki katman (taban seviyesi) bu çarpanla koyulaşır, DepthShadeLayers katmanda tam parlaklığa
        /// varır. Az taşlı alanlar çukur gibi okunur (gerçek ortam örtmesine yakın, ucuz).
        /// </summary>
        [Range(0.4f, 1f)] public float DepthShadeBottom = 0.66f;
        public int DepthShadeLayers = 4;

        [Header("Malzeme")]
        [Range(0f, 0.15f)] public float StoneMetallic = 0.06f;
        [Range(0.7f, 0.9f)] public float StoneSmoothness = 0.82f;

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
                h = h * 31 + BoardViewport.GetHashCode();
                h = h * 31 + KeyLightIntensity.GetHashCode();
                h = h * 31 + FillLightIntensity.GetHashCode();
                h = h * 31 + KeyLightAngles.GetHashCode();
                h = h * 31 + ShadowStrength.GetHashCode();
                h = h * 31 + ReflectionIntensity.GetHashCode();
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
                h = h * 31 + TrayRimWidth.GetHashCode();
                h = h * 31 + TrayRimHeight.GetHashCode();
                h = h * 31 + TrayBaseHeight.GetHashCode();
                h = h * 31 + TrayShade.GetHashCode();
                h = h * 31 + DepthShadeBottom.GetHashCode();
                h = h * 31 + DepthShadeLayers;
                return h;
            }
        }
    }
}
