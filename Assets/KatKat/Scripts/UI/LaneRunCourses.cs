using UnityEngine;
using K = KatKat.UI.RunItemKind;

namespace KatKat.UI
{
    /// <summary>
    /// Tasarlanmış parkurlar. 2026-12-02 ilk örnek (kullanıcının koşu tanımı: "İlk aşamada … bir adet yüksek kaliteli, tamamen
    /// oynanabilir örnek parkur … düz yol, S virajı, yokuş, iniş, köprü, büyük rampa, sabit ve hareketli engeller, yıldızlar,
    /// ekstra hamle ve roket ödülleri birlikte"). Şerit: 0 sol, 1 orta, 2 sağ. Hız ≈ 9,4 m/sn, zıplama tepesi 1,2 m, havası ≈ 0,69 sn
    /// (≈6,5 m; 2026-12-03 teknik belge §8: 0,9–1,2 m / 0,65–0,85 sn, kullanıcı: "belgeye göre yapalım sonra beğenmezsem düzeltiriz";
    /// önceki 2,3 m), şerit değiştirme ≈ 0,15 sn. Zıplama yayları ve ödül yerleri bu sabitlerden hesaplanır.
    /// </summary>
    public static class LaneRunCourses
    {
        public const float JumpV = 6.93f, Gravity = 20f;
        /// <summary>Zıplama tepesi (m) ve havada kalma (sn).</summary>
        public static float JumpApex => JumpV * JumpV / (2f * Gravity);
        public static float JumpAir => 2f * JumpV / Gravity;
        /// <summary>2026-12-03: şerit kapatan (A tipi) engelin çarpışma tepesi; zıplama tepesinin (1,2 m; önce 2,33 m) çok üstünde,
        /// böylece tam tepede zıplayan da geçemez (belge §10: A tipi engel zıplanmaz).</summary>
        public const float BlockTop = 3.0f;
        /// <summary>Küçük ve büyük rampanın fırlatma hızı (yerçekimi 26 → 20 iken uçuş tepesi aynı kalsın: ≈1,9 m ve ≈2,8 m).</summary>
        public const float RampVy = 8.8f, BigRampVy = 10.5f;

        /// <summary>Yeşil Vadi: S virajı → yokuş ve manzara → uzun iniş → nehir köprüsü → geniş viraj ve hareketliler →
        /// hendek → büyük vadi sıçraması → üç güzergâh → bitiş kapısı. ≈354 m, ≈36 sn.</summary>
        /// <param name="mirror">Virajlar ve şeritler aynalanır (tek sıralı gezegenlerde farklı yön).</param>
        public static RunCourse GreenValley(int levelNumber, bool mirror = false)
        {
            float d = Mathf.Clamp01((levelNumber - 22) / 280f);
            var c = new RunCourse { Name = "Yeşil Vadi", Speed = Mathf.Lerp(9.4f, 10.6f, d) };
            c.Seg(28)                              //   0– 28 başlangıç düzlüğü
             .Seg(22, 26f)                         //  28– 50 sağa viraj
             .Seg(22, -30f)                        //  50– 72 sola (S)
             .Seg(12)                              //  72– 84 kısa düz
             .Seg(26, 0f, 5.5f)                    //  84–110 yokuş
             .Seg(8)                               // 110–118 zirve (manzara)
             .Seg(30, 0f, -7.5f)                   // 118–148 uzun iniş
             .Seg(6)                               // 148–154 kıyı
             .Seg(40, 0f, 0f, RunSurf.Bridge)      // 154–194 nehir köprüsü
             .Seg(10)                              // 194–204
             .Seg(36, 40f)                         // 204–240 geniş sağ viraj
             .Seg(6)                               // 240–246
             .Seg(2.4f, 0f, 0f, RunSurf.Gap)       // 246–248,4 hendek (zıpla)
             .Seg(9.6f)                            // 248,4–258
             .Seg(20, 0f, -3.5f)                   // 258–278 rampaya hızlanan iniş
             .Seg(3)                               // 278–281 büyük rampa sonu
             .Seg(7, 0f, 0f, RunSurf.Gap)          // 281–288 vadi (sıçra)
             .Seg(14)                              // 288–302 iniş alanı
             .Seg(34)                              // 302–336 üç güzergâh
             .Seg(18, -15f);                       // 336–354 bitiş

            // ---- 0–28: başlangıç: orta şeritte yıldız, ilk engel şerit değiştirmeyi öğretir.
            c.Stars(8f, 1, 6).Add(K.Block, 22f, 1).Stars(19.5f, 0, 4);

            // ---- 28–72: S virajı. Zikzak yıldızlar; engeller her zaman yıldızın karşı şeridinde (orta şerit hep açık).
            c.ZigZag(31f, 0, 2, 16, 2.4f);
            c.Add(K.Crate, 35.8f, 0).Add(K.Rock, 40.6f, 2).Add(K.Block, 45.4f, 0).Add(K.Mushroom, 50.2f, 2)
             .Add(K.Crate, 55f, 0).Add(K.Ice, 59.8f, 2).Add(K.Rock, 64.6f, 0);
            c.Add(K.BigRock, 39f, 0, param: 6.5f).Add(K.BigRock, 61f, 0, param: -6.8f) // yol kayaların çevresinden dolaşır
             .Add(K.Tree, 33f, 0, param: -5.5f).Add(K.Tree, 45f, 0, param: 5.2f).Add(K.Tree, 52f, 0, param: -5f).Add(K.Tree, 68f, 0, param: 5.4f);

            // ---- 72–84: dar geçit: orta şeritte iki blok arası 5,5 m (≈0,58 sn) → +1 hamle (ekstra hamle 1).
            c.Add(K.Block, 76f, 1).Add(K.Block, 81.5f, 1).Add(K.Moves, 78.75f, 1, 0.9f).Stars(73f, 0, 5).Stars(73f, 2, 5);

            // ---- 84–110: yokuş. Üç şeridi kapatan alçak duvar (zıpla, yay yıldız), sonra iki sütun arası.
            // Duvar yokuşun başında (eğim küçük): 1,2 m zıplamayla dik yokuşta 0,6 m duvar aşılamaz (doğrulayıcı, 2026-12-03).
            c.Add(K.LowWall, 87f, 0, lane2: 2); Jump(c, 87f, 1);
            c.Add(K.Column, 100f, 0).Add(K.Column, 100f, 2).Stars(97.5f, 1, 4).Add(K.Block, 106f, 1).Stars(104f, 0, 3);

            // ---- 110–118: zirve: engel yok (tepe arkasında görülmeyen engel olmasın), manzara.
            c.Stars(111f, 1, 4);

            // ---- 118–148: uzun iniş, sıra sıra engeller. Her sırada iki şerit kapalı, açık şerit her sırada yalnız bir şerit kayar
            //      (sol → orta → sağ → orta), sıralar arası 6,5 m (≈0,55 sn; iki şerit birden geçmek gerekmez). Kullanıcı:
            //      "art arda ve bütün yolu kapatan engeller var … geçebilmek imkansız" → eski dizide açık şerit soldan sağa atlıyordu.
            //      Son sıranın açık şeridi ortada; düz devam edince +1 (ekstra hamle 2).
            c.Add(K.Block, 123f, 1).Add(K.Crate, 123f, 2).Stars(119.5f, 0, 3, 1.5f)
             .Add(K.Rock, 129.5f, 0).Add(K.Block, 129.5f, 2).Stars(125.8f, 1, 3, 1.5f)
             .Add(K.Crate, 136f, 0).Add(K.Block, 136f, 1).Stars(132.3f, 2, 3, 1.5f)
             .Add(K.Block, 142.5f, 0).Add(K.Mushroom, 142.5f, 2).Stars(138.8f, 1, 3, 1.5f)
             .Add(K.Moves, 147.4f, 1, 0.9f);
            c.Stars(149.5f, 1, 3);

            // ---- 154–194: nehir köprüsü. Sol şeritte 6 m eksik tahta; üstünde zıplayarak alınan +1 (zıplama ≈6,5 m; deliğin hemen önünde zıpla)
            //      (ekstra hamle 4). Kütük (zıpla). Sağ şeritte küçük rampa; havada yalnız rampayla ulaşılan +1 (ekstra hamle 3).
            c.Add(K.Hole, 164f, 0, len: 6f).Add(K.Moves, 167f, 0, JumpApex + 0.75f); Jump(c, 167f, 0, skipMiddle: true);
            c.Stars(158f, 1, 4);
            c.Add(K.Log, 178f, 0, lane2: 2); Jump(c, 178f, 1);
            c.Add(K.Ramp, 180f, 2, 0.7f, 3f, RampVy).Stars(177.2f, 2, 2);
            Flight(c, 183f, 2, c.Speed, RampVy, 0.7f, 5, 0.15f, 0.75f); // rampa uçuşu boyunca yıldız
            c.Add(K.Moves, 183f + c.Speed * (RampVy / Gravity), 2, 0.7f + RampVy * RampVy / (2f * Gravity) + 0.9f);
            c.Add(K.Waterfall, 172f, 0, param: 24f);

            // ---- 194–204: alçak kemer (eğil / kay), altında yıldızlar.
            c.Add(K.Arch, 200f, 0, lane2: 2).Stars(198.4f, 1, 3, 1.6f, 0.45f);

            // ---- 204–240: geniş sağ viraj. İç ve dış kenarı izleyen yıldızlar, iki hareketli blok; ikincinin ardında orta şeritte +1
            //      (blok 2,4 sn'de bir gidip gelir; orta şerit yarım periyot açık) (ekstra hamle 5). Sarkan dal (eğil) + blok.
            c.Stars(205f, 2, 4).Add(K.Mover, 212f, 0, lane2: 1, param: 2.4f).Stars(214.5f, 0, 4);
            c.Add(K.Mover, 222f, 1, lane2: 2, param: 2.4f, phase: 0.5f).Add(K.Moves, 225.2f, 1, 0.9f);
            c.Add(K.Branch, 232f, 2).Add(K.Block, 232f, 0).Stars(229f, 2, 2, 1.5f, 0.45f).Stars(235f, 1, 3);
            c.Add(K.Tree, 210f, 0, param: 5.5f).Add(K.Tree, 220f, 0, param: 5.8f).Add(K.Tree, 236f, 0, param: -5.6f);

            // ---- 246–248,4: hendek (zıpla).
            Jump(c, 247.2f, 1);
            c.Add(K.Crate, 252f, 0).Add(K.Crate, 252f, 2).Stars(250.5f, 1, 4);

            // ---- 258–281: hızlanan iniş ve büyük rampa (üç şerit). Vadi 7 m; sıçrama ≈10 m (yatay hız sıçramada en az 9,9 m/sn tutulur).
            c.Stars(259f, 1, 8, 1.6f).Add(K.Rock, 266f, 0).Add(K.Rock, 270f, 2);
            c.Add(K.BigRamp, 275f, 0, 1.3f, 6f, BigRampVy, lane2: 2);
            Flight(c, 281f, 1, Mathf.Max(9.9f, c.Speed * 1.05f), BigRampVy, 1.3f, 8, 0.08f, 1.0f);
            // Roket 1: tepe noktasında sağ şeritte; havada sağa geçerek alınır.
            float vb = Mathf.Max(9.9f, c.Speed * 1.05f), ta = BigRampVy / Gravity;
            c.Add(K.Rocket, 281f + vb * ta, 2, 1.3f + BigRampVy * BigRampVy / (2f * Gravity) + 0.9f);

            // ---- 288–302: iniş alanında kısa yıldız şöleni.
            c.Stars(292f, 0, 5, 1.4f).Stars(292f, 1, 5, 1.4f).Stars(292f, 2, 5, 1.4f);

            // ---- 302–336: üç güzergâh. Sol: güvenli, az yıldız. Orta: alçak duvar + kemer, yoğun yıldız. Sağ: açılıp kapanan
            //      kapı ve hareketli blok, sonunda roket (roket 2).
            c.Add(K.Star, 306f, 0, 0.9f).Add(K.Star, 316f, 0, 0.9f).Add(K.Star, 326f, 0, 0.9f);
            c.Stars(303f, 1, 3).Add(K.LowWall, 310f, 1).Add(K.Arch, 316.5f, 1).Stars(314.5f, 1, 3, 1.4f, 0.45f)
             .Add(K.LowWall, 322f, 1).Stars(326f, 1, 4);
            Jump(c, 310f, 1); Jump(c, 322f, 1);
            c.Stars(303.5f, 2, 5, 1.3f).Add(K.Gate, 314f, 2, param: 2.6f).Stars(317f, 2, 3, 1.4f)
             .Add(K.Mover, 327f, 1, lane2: 2, param: 2.2f, phase: 0.25f).Add(K.Rocket, 332.5f, 2, 0.95f);

            // ---- 336–354: bitiş.
            c.Stars(338f, 1, 6, 1.4f);
            if (mirror) c.Mirror();
            return c;
        }

        /// <summary>Zıplama yayı: engelin (center) üstünde ortalanmış, gerçek zıplama eğrisini izleyen 5 yıldız.</summary>
        internal static void Jump(RunCourse c, float center, int lane, bool skipMiddle = false)
        {
            float len = c.Speed * JumpAir;
            for (int i = 0; i < 5; i++)
            {
                if (skipMiddle && i == 2) continue;
                float t = 0.1f + 0.8f * i / 4f;
                c.Add(K.Star, center - len * 0.5f + t * len, lane, 0.9f + 4f * JumpApex * t * (1f - t));
            }
        }

        /// <summary>Sıçrama yayı boyunca yıldızlar (s0'dan v hızla, vy ile; y0 sıçrama yüksekliği). t0–t1: uçuş oranı.</summary>
        internal static void Flight(RunCourse c, float s0, int lane, float v, float vy, float y0, int n, float t0, float t1)
        {
            float tLand = (vy + Mathf.Sqrt(vy * vy + 2f * Gravity * y0)) / Gravity;
            for (int i = 0; i < n; i++)
            {
                float t = Mathf.Lerp(t0, t1, n == 1 ? 0.5f : i / (float)(n - 1)) * tLand;
                float y = y0 + vy * t - 0.5f * Gravity * t * t;
                c.Add(K.Star, s0 + v * t, lane, y + 0.9f);
            }
        }
    }
}
