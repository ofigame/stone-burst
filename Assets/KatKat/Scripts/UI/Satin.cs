using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 Crystal Satin arayüzü (kullanıcı: "tasarımı bire bir uygula ölçüler boşluklar aynı olsun"). Parçalar ChatGPT'nin
    /// görsel aracıyla üretilen paftalardan kesildi (tools/pafta_kes.ps1) ve Resources/DropSatin altında. Ölçüler onaylı dört maketten
    /// (Logs/oyun_yazarligi/maketler) maket genişliği 686 px = tuval 1080 birim oranıyla alındı (<see cref="K"/>).
    /// </summary>
    public static class Satin
    {
        /// <summary>Maket pikseli → tuval birimi (686 → 1080).</summary>
        public const float K = 1080f / 686f;

        private static int _ready; // 0 bilinmiyor, 1 var, 2 yok
        /// <summary>Parçalar yüklü mü (yoksa eski görünüm).</summary>
        public static bool On
        {
            get
            {
                if (_ready == 0) _ready = Resources.Load<Sprite>("DropSatin/top_panel_bg") != null ? 1 : 2;
                return _ready == 1;
            }
        }

        public static Sprite Sprite(string name) => Resources.Load<Sprite>("DropSatin/" + name);

        // Maketin renk paleti (ChatGPT "Crystal Satin": metin #203C49, turkuaz #087F83, aktif #16B8B5, krem #FFF4DF, saten altın #E6BD70).
        public static readonly Color Ink = new Color32(0x20, 0x3C, 0x49, 0xFF);
        public static readonly Color Teal = new Color32(0x08, 0x7F, 0x83, 0xFF);
        public static readonly Color TealDeep = new Color32(0x0A, 0x4A, 0x52, 0xFF);
        public static readonly Color Cream = new Color32(0xFF, 0xF4, 0xDF, 0xFF);
        public static readonly Color Gold = new Color32(0xE6, 0xBD, 0x70, 0xFF);
        /// <summary>Panel üstündeki küçük başlıkların (Görevler, Hamle) rengi: maketteki açık krem.</summary>
        public static readonly Color Label = new Color32(0xF4, 0xFB, 0xF8, 0xFF);
    }
}
