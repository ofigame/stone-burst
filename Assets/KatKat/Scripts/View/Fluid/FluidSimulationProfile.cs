using KatKat.Core.Fluid;
using UnityEngine;

namespace KatKat.View.Fluid
{
    /// <summary>
    /// 2026-12-01 tank prototipi: sıvı simülasyonu ve görünüm ayarları (Inspector'dan düzenlenir; kod değişmeden). Varlıklar:
    /// Resources/Fluid/FluidProfile_Low|Medium|High (menü "KatKat/Sıvı profillerini oluştur"). Düşük kalite önce görsel ayrıntıyı ve
    /// çözünürlüğü azaltır; fizik kuralları aynı kalır.
    /// </summary>
    [CreateAssetMenu(menuName = "KatKat/Fluid Simulation Profile", fileName = "FluidProfile")]
    public sealed class FluidSimulationProfile : ScriptableObject
    {
        [Header("Simülasyon")]
        [Tooltip("Taş hücresi başına alt hücre (8, 12, 16).")] public int Resolution = 12;
        [Tooltip("Sabit simülasyon adımı (sn).")] public float TimeStep = 1f / 240f;
        [Tooltip("Kare başına en çok adım (yavaş karede simülasyon geride kalır, patlamaz).")] public int MaxSubsteps = 8;
        [Tooltip("Yer çekimi: aşağı akış oranı (1 = durağan dağılıma kadar).")] [Range(0.1f, 1f)] public float Gravity = 1f;
        [Tooltip("Bir yüzden adım başına en çok kütle.")] [Range(0.1f, 1f)] public float MaxFlowRate = 1f;
        [Tooltip("Aşağı akış oranı (yer çekimiyle çarpılır).")] [Range(0.1f, 1f)] public float DownwardFlowRate = 1f;
        [Tooltip("Yatay akış oranı (komşu farkının payı).")] [Range(0.02f, 0.5f)] public float HorizontalFlowRate = 0.25f;
        [Tooltip("Basınç dengelemesi (yukarı akış oranı).")] [Range(0f, 1f)] public float PressureEqualization = 1f;
        [Tooltip("Yapışkanlık (yatay akışı azaltır).")] [Range(0f, 0.9f)] public float Viscosity = 0.1f;
        [Tooltip("Akış yumuşatma (salınımı söndürür).")] [Range(0.1f, 1f)] public float Damping = 0.5f;
        [Tooltip("Hücre kapasitesi.")] public float MaxCellCapacity = 1f;
        [Tooltip("Basınç sıkışması.")] [Range(0f, 0.3f)] public float Compression = 0.08f;
        [Tooltip("Hidrostatik dengeleme: oturmuş su sıralarında yüzeyin düzleşme hızı.")] [Range(0f, 1f)] public float PressureLeveling = 0.5f;
        [Tooltip("Serbest düşüş başlangıç hızı (adım başına pay): açıklıktan önce süzülme.")] [Range(0.02f, 1f)] public float FreeFallStart = 0.3f;
        [Tooltip("Serbest düşüş ivmesi (adım başına; yer çekimiyle çarpılır).")] [Range(0f, 0.1f)] public float FreeFallAcceleration = 0.04f;
        [Tooltip("Yerel yüzey dengeleme yinelemesi (yalnız komşular arası).")] [Range(0, 6)] public int LevelIterations = 2;
        [Tooltip("Birleşik kaplar: bağlı su ceplerinde seviyelerin eşitlenme hızı.")] [Range(0f, 1f)] public float VesselEqualization = 0f;

        [Header("Kaynak / tahliye")]
        [Tooltip("Tank birimi başına alt hücre hacmi (görünenden çok).")] public int TankUnitsPerAmount = 1800;
        [Tooltip("Tanktan saniyede çıkan en çok kütle (tam basınçta).")] public float SourceFlowRate = 1300f;
        [Tooltip("Tahliye satırının adım başına çıkardığı oran (1 = hepsi).")] [Range(0.1f, 1f)] public float DrainFlowRate = 1f;

        [Header("Yüzey")]
        [Tooltip("Yoğunluk bulanıklaştırma yarıçapı (alt hücre).")] [Range(0f, 3f)] public float SurfaceSmoothing = 1.8f;
        [Tooltip("Yüzey eşiği (yoğunluk).")] [Range(0.05f, 0.9f)] public float SurfaceThreshold = 0.32f;
        [Tooltip("Yüzey gerilimi görünümü (kenar keskinliği/yuvarlaklık).")] [Range(0.02f, 0.5f)] public float SurfaceTension = 0.14f;
        [Tooltip("Kütle → yoğunluk kazancı (ince akıntılar kaybolmasın).")] public float DensityGain = 2.4f;

        [Header("Görünüm")]
        [Range(0f, 1f)] public float WaterTransparency = 0.5f;
        public Color WaterColor = new Color(0.36f, 0.82f, 1f, 1f);
        public Color WaterDepthColor = new Color(0.05f, 0.36f, 0.82f, 1f);
        [Range(0f, 2f)] public float SurfaceHighlight = 0.9f;
        [Range(0f, 0.5f)] public float WaveAmplitude = 0.08f;
        [Range(0f, 10f)] public float WaveFrequency = 2.2f;
        [Range(0f, 5f)] public float FlowTextureSpeed = 1.4f;
        [Range(0f, 0.08f)] public float RefractionIntensity = 0.025f;
        [Range(0f, 1f)] public float FoamThreshold = 0.28f;
        [Range(0f, 1f)] public float BubbleDensity = 0.25f;
        [Range(0f, 3f)] public float SplashIntensity = 1f;
        [Tooltip("Yoğunluk dokusunun ekran çözünürlüğüne oranı.")] [Range(0.25f, 1f)] public float RenderScale = 0.5f;

        public FluidSimSettings ToSettings() => new FluidSimSettings
        {
            MaxMass = MaxCellCapacity,
            MaxCompress = Compression,
            MaxFlow = MaxFlowRate,
            DownRate = DownwardFlowRate * Gravity,
            SideRate = HorizontalFlowRate,
            UpRate = PressureEqualization,
            FlowSmoothing = Damping,
            Viscosity = Viscosity,
            LevelRate = PressureLeveling,
            EqualizeRate = VesselEqualization,
            FallStart = FreeFallStart,
            FallAccel = FreeFallAcceleration * Gravity,
            LevelIterations = LevelIterations,
        };

        /// <summary>Kalite profili: Resources/Fluid/FluidProfile_{Low|Medium|High}; yoksa varsayılan (kalitenin ayarlarıyla).</summary>
        public static FluidSimulationProfile Load(string quality)
        {
            var p = Res.Load<FluidSimulationProfile>("Fluid/FluidProfile_" + quality);
            if (p != null) return p;
            p = CreateInstance<FluidSimulationProfile>();
            p.ApplyQuality(quality);
            return p;
        }

        public void ApplyQuality(string quality)
        {
            switch (quality)
            {
                case "Low": Resolution = 8; MaxSubsteps = 5; RenderScale = 0.35f; RefractionIntensity = 0f; BubbleDensity = 0f; SplashIntensity = 0.5f; SurfaceSmoothing = 0.9f; break;
                case "High": Resolution = 16; MaxSubsteps = 10; RenderScale = 0.75f; RefractionIntensity = 0.03f; break;
                default: Resolution = 12; break;
            }
        }
    }
}
