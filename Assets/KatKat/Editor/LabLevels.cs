using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KatKat.Core;
using KatKat.Levels;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 10 yeni özellik test bölümü (kullanıcı, 2026-11-21: "10 tane test bölümü oluştur tüm özelliklerin olduğu"): çakıl,
    /// Kürek (4'lü grup), çakıl yayılması, patlatılması yasak bomba yığınları, sürükle-değiştir, özel taşlar; bazılarında ataş,
    /// buz, dip yıldızı ve şekilli tahta. Çıktı Resources/Lab/lab_NN.json; Test Bölümleri listesinin ilk 10'u.
    /// <para>Her bölüm: önce doğrulayıcı; sonra kural motoruyla açgözlü oyuncu (Kürek → en çok taş toplayan güvenli dokunuş →
    /// güvenli sürükle-değiştir) hamle sınırı kadar oynar; hedefler onun topladığının altında, yıldız eşikleri puanından.
    /// Son olarak aynı oyuncu gerçek hedeflerle bölümü kazanmalı (kazanamazsa hedefler küçültülür).</para>
    /// tools/unity.ps1 lab-levels
    /// </summary>
    public static class LabLevels
    {
        private const string OutDir = "Assets/KatKat/Resources/Lab";
        private static readonly string[] Palette = { "coral", "blue", "yellow", "purple", "navy" }; // 2026-11-21: yeşil yok

        private sealed class Spec
        {
            public string Title;
            public int W = 7, H = 8, Colors = 4, MinL = 1, MaxL = 3, Moves = 20, Seed;
            public Func<int, int, bool> Gravel = (x, y) => false;
            public Func<int, int, bool> Hole = (x, y) => false;
            public int Protect, Clips, Ice, Stars, GoalColors = 2;
            /// <summary>Süreli bölüm (sn); 0 → hamleli. Süreli bölümde hamle sınırsız; açgözlü oyuncu süre/4 hamle oynar.</summary>
            public int Timed;
            public int SimMoves => Timed > 0 ? Timed / 4 : Moves;
            public float GoalShare = 0.7f;
            /// <summary>2026-11-23 kova kipi: sipariş (kova) sayısı; 0 → kovasız. Kova renkleri ve miktar aralığı.</summary>
            public int Orders, BucketColors = 3;
            /// <summary>2026-11-23 (kullanıcı: "10 tane 15 tane değil 50 60 gibi büyük adetlerde görev olsun"): renk başına görev aralığı.</summary>
            public int TargetMin = 50, TargetMax = 60;
            /// <summary>2026-11-24 yukarıdan dolma (kullanıcı: "Belli sayıda yeni taşlar da en üstten oyuna girsin"): girecek yeni yığın sayısı.</summary>
            public int Refill = 24;
            /// <summary>Üst rengin komşusunu kopyalama olasılığı (&lt;0: eski kural). 2026-11-24 (kullanıcı: "aynı taşlar çok fazla büyük
            /// gruplarla oluşturulmuş"): torba bölümlerinde düşük, gruplar küçük.</summary>
            public double Copy = -1;
            /// <summary>Torba bölümü süresi: açgözlü oyuncunun eylem sayısı × bu (sn). 2026-11-24 (kullanıcı: "süre çok uzun … zor ve
            /// eğlence odaklı olmalı").</summary>
            public float Pace = 2.2f;
            /// <summary>Katalog bölümü (2026-11-24): başlıksız, trialType "bag", çözüm kaydı; renkler o bölümde açılmış olanlar.</summary>
            public bool Catalog;
            public string[] Palette;
            public bool IsBucket => Orders > 0;
            /// <summary>2026-11-25 su kipi: sulu hücre sayısı (0 → susuz), aday hücre, birim kuralı (x, y, katman, rng → 1–3),
            /// derin yığınları yeğleme, görev payı (tahtadaki suyun), hamle payı (açgözlü oyuncunun hamlesi × bu), örtüler sulu
            /// hücrelerde mi, ek renk görevi.</summary>
            public int WaterCells;
            public Func<int, int, bool> WaterAt = (x, y) => true;
            public Func<int, int, int, System.Random, int> WaterUnits = (x, y, l, r) => 1;
            public bool WaterDeep, CoverOnWater, ColorGoal;
            public float WaterShare = 0.85f, Slack = 1.2f;
            public bool IsWater => WaterCells > 0;

            /// <summary>Torba oyuğu (kullanıcı çizimi): üst ortada basamaklı boşluk; satır r'de r+1..W-2-r sütunları boş (3 satır).</summary>
            /// <summary>
            /// Oyuk biçimi (2026-11-24, kullanıcı: "tahtanın üst tasarımı hep aynı. Yine üst kısım torba kadar boşluk olsun fakat
            /// tahtaların tasarımları farklı olsun"): 0 basamaklı üçgen, 1 dikdörtgen (2 satır), 2 dar kuyu (3 satır), 3 sığ basamak
            /// (2 satır), 4 kâse (geniş ağız, 4 hücrelik dip), 5 T (geniş ağız, dar kuyu). d: hücrenin tahta ortasına uzaklığı.
            /// </summary>
            public int NotchKind;

            /// <summary>2026-11-26 (kullanıcı çizimi: kova tepsinin alt ortasındaki oyukta): oyuk alttan; biçimler aynı (y aynalanır).
            /// 6: alttan 3 satır derin dikdörtgen.</summary>
            public bool NotchBottom;

            public bool Notch(int x, int y)
            {
                // 2026-11-26 (kullanıcı: "Torba ise tahtanın üst kısmındaki altın ve roket rulolarının yerine gelsin"): torba üst bantta; tahtada
                // üst oyuk yok. Oyuk yalnız su kovası için (alttan).
                if (!NotchBottom) return false;
                if (NotchBottom) y = H - 1 - y;
                if (NotchKind == 6) return y < 3 && Math.Abs(x - (W - 1) * 0.5f) <= 1.5f;
                float d = Math.Abs(x - (W - 1) * 0.5f);
                float well = W % 2 == 0 ? 0.5f : 1f; // en dar kuyu: çift genişlikte 2, tekte 3 hücre
                switch (NotchKind)
                {
                    case 1: return y < 2 && d <= 1.5f;
                    case 2: return y < 3 && d <= well;
                    case 3: return y < 2 && d <= 2.5f - y;
                    case 4: return (y == 0 && d <= 2.5f) || (y >= 1 && y < 3 && d <= 1.5f);
                    case 5: return (y == 0 && d <= 2.5f) || (y >= 1 && y < 3 && d <= well);
                    default: return W % 2 == 1 ? y < 2 && d <= W * 0.5f - 1f - y : y < 3 && d <= W * 0.5f - 1.5f - y; // tek genişlikte iki basamak (dip 3 hücre)
                }
            }
            public bool Empty(int x, int y) => Hole(x, y) || Notch(x, y);
            /// <summary>2026-11-26: açılışta tahtada hazır özel taşlar (x, y, "row" / "col" / "row2" / "col2" / "rainbow" / "shovel").</summary>
            public (int X, int Y, string K)[] Pre = new (int, int, string)[0];
        }

        // 2026-11-23 (kullanıcı: "bazı bölümlerde roket ve altın rulonun olduğu alana kovalar gelecek … test alanımıza örnek bölümler
        // oluştur. animasyonlarına oynanışına bakacağım"; 2026-11-21: "eski testler kalmasın"): 10 kovalı süreli bölüm. Kova ortada,
        // solda Altın Rulo, sağda roket yuvası; kovanın rengindeki taşlar kovaya akar, yarım kova dokunarak gönderilir.
        // 2026-11-25 (kullanıcı: "her hücrenin içinde su olacak ve hücredeki taşlar gittiğinde dipteki su … kovaya dolacak. O
        // bölümün görevi kovayı su doldurmak olacak"; "şimdi test alanımıza bölümleri oluştur test edeyim"): 10 su bölümü. Su yalnız
        // bazı hücrelerde, 1–3 birim; hücre dibine kadar boşalınca akar. 2026-11-25: süreli; bombalı yığın patlarsa tepsi yarılır ve
        // su sızar (yarık onarılır); tahtadaki su görevin ~1,5 katı (sızıntıdan sonra yeniden doldurmaya yeter).
        // 2026-11-26 (kullanıcı: "Roket ve altın rulolar tıkladığımız taşın olduğu yere konacak … çift rokette getirelim … Tuzaklı
        // bombaları imha edecekler … Test bölümlerde 10 adet tüm özellikleri içeren ve bu son istediğimide içeren testler yap"): 10 test
        // bölümü. Her birinde açılışta tahtada hazır özel taşlar (Pre: x, y, tür) ve yeni özel taş doğuracak gruplar; 1. bölüm su
        // (oyun içi test), torba, çakıl/Kürek, tuzaklı bomba, buz, ataş, dip yıldızı ve yukarıdan dolma bölümlere dağılmış.
        private static List<Spec> Specs() => new List<Spec>
        {
            new Spec { Title = "Su: İlk Damlalar", NotchBottom = true, NotchKind = 1, Timed = 300, Pace = 3.2f, Protect = 2, Seed = 2101, W = 8, H = 9, MinL = 2, MaxL = 3, Colors = 3, Copy = 0.4, Pre = new[] { (2, 2, "row"), (5, 3, "col"), (4, 1, "rainbow") }, WaterCells = 10, WaterShare = 0.66f, Slack = 1.4f },
            new Spec { Title = "Roketler", Seed = 4101, W = 8, H = 9, MinL = 2, MaxL = 3, Colors = 3, Moves = 20, Protect = 2,
                Pre = new[] { (1, 2, "row"), (6, 5, "col"), (3, 7, "row") } },
            new Spec { Title = "Çift Roket", Seed = 4202, W = 8, H = 9, MinL = 2, MaxL = 3, Colors = 3, Moves = 20, Protect = 2,
                Pre = new[] { (3, 4, "row"), (4, 4, "col"), (1, 1, "row2"), (6, 6, "col2") } },
            new Spec { Title = "Altın Rulo", Seed = 4303, W = 8, H = 9, MinL = 2, MaxL = 3, Colors = 4, Moves = 20, Protect = 2,
                Pre = new[] { (3, 3, "rainbow"), (5, 6, "rainbow"), (1, 7, "row") } },
            new Spec { Title = "Tuzaklı Bombalar", Seed = 4404, W = 8, H = 9, MinL = 2, MaxL = 4, Colors = 3, Moves = 22, Protect = 6,
                Pre = new[] { (0, 4, "row"), (4, 0, "col"), (6, 2, "rainbow"), (2, 7, "row2") } },
            new Spec { Title = "Kürek ve Çakıl", Seed = 4505, W = 8, H = 9, MinL = 2, MaxL = 3, Colors = 3, Moves = 22, Protect = 2,
                Gravel = (x, y) => y >= 5 && x >= 2 && x <= 5, Pre = new[] { (1, 3, "shovel"), (6, 2, "row") } },
            new Spec { Title = "Buz ve Ataş", Seed = 4606, W = 8, H = 9, MinL = 2, MaxL = 4, Colors = 3, Moves = 22, Ice = 6, Clips = 5, Protect = 2,
                Pre = new[] { (2, 2, "col"), (5, 4, "row2"), (3, 6, "rainbow") } },
            new Spec { Title = "Torba ve Roketler", Seed = 4707, W = 8, H = 9, MinL = 3, MaxL = 4, Colors = 3, Timed = 240, Orders = 4, BucketColors = 2, TargetMin = 40, TargetMax = 40, Copy = 0.3, Pace = 2.6f,
                Pre = new[] { (1, 5, "row"), (6, 6, "col"), (3, 7, "rainbow") } },
            new Spec { Title = "Dip Yıldızı ve Birleşim", Seed = 4808, W = 8, H = 9, MinL = 2, MaxL = 4, Colors = 3, Moves = 22, Stars = 6, Protect = 2,
                Pre = new[] { (3, 3, "row"), (3, 4, "col"), (5, 3, "rainbow"), (6, 3, "row") } },
            new Spec { Title = "Özel Taş Patronu", Seed = 5010, W = 8, H = 9, MinL = 3, MaxL = 4, Colors = 4, Moves = 25, Protect = 5, Ice = 4, Clips = 3, Stars = 3,
                Gravel = (x, y) => y >= 6 && (x <= 1 || x >= 6), Hole = (x, y) => y == 0 && (x == 0 || x == 7), Pre = new[] { (3, 4, "row"), (4, 4, "row"), (2, 1, "rainbow"), (6, 2, "col2"), (1, 4, "shovel") } },
        };

        /// <summary>Eski torba deneme bölümleri (2026-11-23/24); test alanında artık su bölümleri var. Katalog torba bölümleri
        /// <see cref="CatalogSpec"/>'ten.</summary>
        private static List<Spec> BagSpecs() => new List<Spec>
        {
            new Spec { Title = "Torba: İlk Tanışma", Seed = 111, W = 8, H = 9, MinL = 3, MaxL = 4, Colors = 3, Timed = 240, Orders = 4, BucketColors = 2, TargetMin = 50, TargetMax = 50, Copy = 0.3, Pace = 2.6f },
            new Spec { Title = "Torba: Üç Renk", Seed = 222, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 240, Orders = 6, BucketColors = 3, Copy = 0.4 },
            new Spec { Title = "Torba: Derindeki Renk", Seed = 333, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 300, Orders = 4, BucketColors = 2, Copy = 0.25 },
            new Spec { Title = "Torba: Hızlı Sipariş", Seed = 444, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 300, Orders = 6, BucketColors = 2, Copy = 0.22, Pace = 2.0f },
            new Spec { Title = "Torba: Yan Boşluklar", Seed = 555, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 200, Orders = 4, BucketColors = 2, Copy = 0.25, Hole = (x, y) => y >= 3 && ((x == 0 && y % 2 == 0) || (x == 7 && y % 2 == 1)) },
            new Spec { Title = "Torba: Köşeli Tahta", Seed = 666, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 300, Orders = 4, BucketColors = 2, Copy = 0.25, Hole = (x, y) => y >= 7 && (x <= 1 || x >= 6) },
            new Spec { Title = "Torba: Roket ve Rulo", Seed = 777, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 300, Orders = 4, BucketColors = 2, Copy = 0.3 },
            new Spec { Title = "Torba: Büyük Torbalar", Seed = 888, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 300, Orders = 2, BucketColors = 2, TargetMin = 60, TargetMax = 60, Copy = 0.25 },
            new Spec { Title = "Torba: Uzun Zincir", Seed = 999, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 240, Orders = 9, BucketColors = 3, Copy = 0.35, Refill = 32 },
            new Spec { Title = "Torba: Patron", Seed = 1212, W = 8, H = 9, MinL = 4, MaxL = 4, Colors = 3, Timed = 200, Orders = 6, BucketColors = 2, Copy = 0.3, Refill = 32, Pace = 2.2f,
                Hole = (x, y) => y >= 3 && Math.Min(x, 7 - x) + Math.Min(y, 8 - y) < 2 },
        };

        /// <summary>Katalogdaki torba bölümleri: 15'ten başlayıp 8'de bir (2026-11-24, kullanıcı: "süreli bölümleri torba bölümüne
        /// çevirelim, ve ilk bölüm 15 te olsun. zorluğu bölüm seviyesine göre olsun. ve 8 bölümde bir olsun süreli bölümler. tüm 1000
        /// bölümü yeniden üretme 15. bölümden +8 yaparak o bölümleri yeniden üret").</summary>
        public static bool IsCatalogBag(int n) => n >= 15 && (n - 15) % 8 == 0;

        /// <summary>Bölüm numarasına göre torba bölümü ayarı: hedef, renk sayısı, grup boyu, tempo ve yeni yığın hakkı ilerledikçe zorlaşır.</summary>
        private static Spec CatalogSpec(int n)
        {
            float t = Mathf.Clamp01((n - 15) / 600f);
            // O bölümde açılmış renkler (LevelLab V14ColorIntro, 2026-11-30: mercan, turkuaz, mor 1; inci 21; lacivert 61).
            var open = new List<string> { "coral", "blue", "purple" };
            if (n >= 21) open.Add("yellow");
            if (n >= 61) open.Add("navy");
            // Toplam görev taşı ilerledikçe 60 → 110; üç torba rengi yalnız 500 sonrası iki bölümde bir (toplam aynı, renk başına az).
            int bagColors = n >= 500 && ((n - 15) / 8) % 2 == 1 ? 3 : 2;
            int colors = Math.Min(open.Count, bagColors == 3 ? 3 : bagColors + 1); // üç torba renginde fazladan renk yok (gruplar büyük kalsın)
            bagColors = Math.Min(bagColors, colors - 1);
            float per = Mathf.Lerp(60f, 110f, t) / bagColors;
            int tmin = Math.Max(15, (int)Math.Round(per * 0.92f / 5f) * 5), tmax = Math.Max(tmin, (int)Math.Round(per * 1.08f / 5f) * 5);
            int kind = ((n - 15) / 8) % 3;
            // Tahta çeşitleri (2026-11-24): oyuk biçimi, genişlik/yükseklik ve alt-yan boşluk deseni bölümden bölüme değişir
            // (aynı sıra tekrar etmesin diye farklı adımlarla döner). Oyuk hep üst ortada, torba sığar.
            int idx = (n - 15) / 8;
            int notch = n < 40 ? 0 : (idx * 5 + 1) % 6;
            int w = idx % 4 == 3 ? 7 : 8, h = idx % 3 == 1 ? 8 : 9;
            if (n <= 100) { w = 6; h = 8; } // 2026-12-02 küçük tahta (1–100): iri taşlar
            if (n == 15) h = 7; // 2026-12-02 (kullanıcı: "ilk seviye su ve torba bölümlerinde de tahta küçük taşlar büyük olsun")
            int pat = n < 40 ? 0 : (idx * 7 + 2) % 7;
            float cx = (w - 1) * 0.5f;
            Func<int, int, bool> hole = (x, y) => false;
            switch (pat)
            {
                case 1: hole = (x, y) => y >= h - 2 && (x <= 1 || x >= w - 2); break; // alt köşeler
                case 2: hole = (x, y) => y >= 3 && ((x == 0 && y % 2 == 0) || (x == w - 1 && y % 2 == 1)); break; // yanlarda dişler
                case 3: hole = (x, y) => y >= 3 && Math.Min(x, w - 1 - x) + (h - 1 - y) < 2; break; // alt pahlı köşeler
                case 4: hole = (x, y) => y == h / 2 + 1 && Math.Abs(x - cx) <= 0.5f; break; // ortada küçük ada boşluğu
                case 5: hole = (x, y) => (y == h / 2 && (x == 0 || x == w - 1)) || (y == h - 1 && Math.Abs(x - cx) <= 0.5f); break; // yan girintiler, alt orta kapı
                case 6: hole = (x, y) => y >= 3 && y <= h - 2 && (x == 0 || x == w - 1) && y % 3 == 0; break; // seyrek yan pencereler
            }
            return new Spec
            {
                Title = "level_" + n, Seed = n * 7919, W = w, H = h, NotchKind = notch, MinL = n == 15 ? 2 : n < 100 ? 3 : 4, MaxL = n == 15 ? 3 : 4, Colors = colors,
                Timed = 300, Orders = bagColors * 2 + (n > 300 ? 1 : 0), BucketColors = bagColors,
                TargetMin = tmin, TargetMax = Math.Max(tmin, tmax), Copy = Mathf.Lerp(0.3f, 0.2f, t), Pace = Mathf.Lerp(3.0f, 2.1f, t),
                Refill = (int)Mathf.Lerp(16f, 32f, t), Catalog = true, Palette = open.ToArray(), Hole = hole,
            };
        }

        /// <summary>Katalog torba/su üretiminin üst sınırı (2026-12-02: yalnız ilk 100 yeniden üretilir).</summary>
        public static int CatalogMax = 1000;
        /// <summary>Alt sınır (2026-12-02: yalnız ilk torba 15 ve ilk su 19 yeniden üretilir).</summary>
        public static int CatalogMin = 0;

        /// <summary>2026-12-02: ilk torba (15) ve ilk su (19) bölümü küçük tahtayla (batch).</summary>
        public static void BuildFirstFeatureLevels()
        {
            CatalogMin = 15; CatalogMax = 19;
            try { BuildCatalogBags(); BuildCatalogWater(); }
            finally { CatalogMin = 0; CatalogMax = 1000; }
        }

        /// <summary>2026-12-02: ilk 100 bölümdeki torba ve su bölümleri küçük tahtayla (batch).</summary>
        public static void BuildCatalogFirst100()
        {
            CatalogMax = 100;
            try { BuildCatalogBags(); BuildCatalogWater(); }
            finally { CatalogMax = 1000; }
        }

        [MenuItem("KatKat/Katalog torba bölümlerini üret")]
        public static void BuildCatalogBags()
        {
            const string Dir = "Assets/KatKat/Resources/Levels";
            var report = new StringBuilder("# Katalog torba bölümleri\n\n| Bölüm | Görev | Süre |\n|---|---|---|\n");
            int made = 0;
            for (int n = 15; n <= CatalogMax; n += 8)
            {
                if (n < CatalogMin) continue;
                var sp = CatalogSpec(n);
                string id = $"level_{n:000}";
                string json = BucketLevel(sp, id, out var d, out var v, out var orders);
                File.WriteAllText(Path.Combine(Dir, id + ".json"), json, new UTF8Encoding(false));
                report.Append($"| {n} | {orders} | {d.TimeLimit} sn |\n");
                Debug.Log($"[Katalog] {id}: {orders}");
                made++;
            }
            // Eski süreli bölümler (41'den 15'te bir) torba dizisinde değilse süresiz olur (kendi hamle sınırıyla).
            int untimed = 0;
            for (int n = Math.Max(4, CatalogMin); n <= CatalogMax; n++) // 2026-12-02: yalnız üretilen aralık; 1–3 elle tasarlanmış (2 su, 3 torba süreli kalır)
            {
                if (IsCatalogBag(n)) continue;
                string path = Path.Combine(Dir, $"level_{n:000}.json");
                if (!File.Exists(path)) continue;
                string text = File.ReadAllText(path);
                var m = System.Text.RegularExpressions.Regex.Match(text, "\n  \"timeLimit\": *[0-9]+,\r?");
                if (!m.Success) continue;
                File.WriteAllText(path, text.Remove(m.Index, m.Length), new UTF8Encoding(false));
                untimed++;
            }
            File.WriteAllText("Logs/catalog_bags.md", report.ToString());
            AssetDatabase.Refresh();
            Debug.Log($"[Katalog] {made} torba bölümü yazıldı; {untimed} eski süreli bölüm süresiz oldu");
        }

        /// <summary>
        /// Katalogdaki su (kova) bölümleri (2026-11-26, kullanıcı: "Bölümlerin içerisine al sulu oyunu"): 19'dan başlayıp 8'de bir
        /// (torba bölümlerinin tam ortası; dört bölümde bir torba ya da su). Yalnız bu bölümler yeniden üretilir.
        /// </summary>
        public static bool IsCatalogWater(int n) => n >= 19 && (n - 19) % 8 == 0;

        /// <summary>Bölüm numarasına göre su bölümü: renk, katman, su hücresi, bomba, örtü ve tempo ilerledikçe zorlaşır; oyuk biçimi döner.</summary>
        private static Spec CatalogWaterSpec(int n)
        {
            float t = Mathf.Clamp01((n - 19) / 600f);
            var open = new List<string> { "coral", "blue", "purple" }; // 2026-11-30: mercan, turkuaz, mor 1; inci 21
            if (n >= 21) open.Add("yellow");
            if (n >= 61) open.Add("navy");
            int idx = (n - 19) / 8;
            int[] kinds = { 1, 3, 4, 6 };
            int colors = Math.Min(open.Count, n < 150 || idx % 2 == 1 ? 3 : 4); // 4 renk iki bölümde bir
            int w = 8, h = idx % 3 == 1 ? 8 : 9;
            if (n <= 100) { w = 6; h = 8; } // 2026-12-02 küçük tahta (1–100): iri taşlar
            if (n == 19) h = 7; // 2026-12-02: ilk su bölümü daha az taş
            // Yan boşluklar kova oyuğuna değmez (alt satırlara inmez).
            Func<int, int, bool> hole = (x, y) => false;
            switch (n < 60 ? 0 : (idx * 5 + 2) % 4)
            {
                case 1: hole = (x, y) => y >= 2 && y <= h - 4 && (x == 0 || x == w - 1) && y % 2 == 0; break;
                case 2: hole = (x, y) => y == h / 2 - 1 && (x == 0 || x == w - 1); break;
                case 3: hole = (x, y) => y == 0 && (x == 0 || x == w - 1); break;
            }
            Func<int, int, int, System.Random, int> units = n < 100 ? (Func<int, int, int, System.Random, int>)((x, y, l, r) => 1 + r.Next(2)) : (x, y, l, r) => 1 + r.Next(3);
            return new Spec
            {
                Title = "level_" + n, Seed = n * 6151, W = w, H = h, NotchBottom = true, NotchKind = kinds[idx % kinds.Length],
                MinL = n < 60 ? 2 : 3, MaxL = n < 40 ? 3 : 4, Colors = colors, Copy = Mathf.Lerp(0.42f, 0.34f, t),
                WaterCells = (int)Mathf.Lerp(9f, 13f, t), WaterDeep = idx % 2 == 1, WaterUnits = units,
                WaterShare = 0.66f, Timed = 300, Pace = Mathf.Lerp(3.6f, 2.6f, t),
                Protect = n < 40 ? 0 : Math.Min(4, 1 + (n - 40) / 150),
                Ice = n >= 200 && idx % 3 == 0 ? 4 : 0, Clips = n >= 300 && idx % 3 == 1 ? 3 : 0, CoverOnWater = true,
                Catalog = true, Palette = open.ToArray(), Hole = hole,
                Refill = (int)Mathf.Lerp(20f, 30f, t), // 2026-11-26 (kullanıcı: "Tüm oyun bu akışta olsun")
            };
        }

        [MenuItem("KatKat/Katalog su bölümlerini üret")]
        public static void BuildCatalogWater()
        {
            const string Dir = "Assets/KatKat/Resources/Levels";
            var report = new StringBuilder("# Katalog su bölümleri\n\n| Bölüm | Ayrıntı |\n|---|---|\n");
            int made = 0;
            for (int n = 19; n <= CatalogMax; n += 8)
            {
                if (n < CatalogMin) continue;
                string id = $"level_{n:000}";
                string json = null, text = null;
                // Kazanılabilir tahta bulunamazsa yeni tohum; sonra örtüsüz, en son bir renk eksik (zorluk hafifçe düşer).
                for (int k = 0; k < 4 && json == null; k++)
                {
                    var sp = CatalogWaterSpec(n);
                    if (n <= 100 && k >= 1) sp.W = k == 1 ? 7 : 8; // 2026-12-02: 6 sütunda kova oyuğu sığmazsa 7, o da olmazsa eski 8
                    sp.Seed += 1009 * k;
                    if (k >= 2) { sp.Ice = 0; sp.Clips = 0; }
                    if (k >= 3) { sp.Colors = 3; sp.Copy = 0.42; sp.Protect = Math.Min(sp.Protect, 2); }
                    try { json = WaterLevel(sp, id, out text); }
                    catch (Exception e) when (k < 3) { Debug.LogWarning($"[Katalog su] {id} deneme {k}: {e.Message}"); }
                }
                File.WriteAllText(Path.Combine(Dir, id + ".json"), json, new UTF8Encoding(false));
                report.Append($"| {n} | {text} |\n");
                Debug.Log($"[Katalog su] {id}: {text}");
                made++;
            }
            File.WriteAllText("Logs/catalog_water.md", report.ToString());
            AssetDatabase.Refresh();
            Debug.Log($"[Katalog su] {made} su bölümü yazıldı");
        }

        /// <summary>
        /// 2026-12-01 (kullanıcı: "2 su, 5 torba olsun"): reklam videoları su bölümünü gösterdiği için yeni oyuncu su kipini 2. bölümde,
        /// torbayı 5. bölümde görür. İkisi de kolay: 2 kat, 3 renk (mercan, turkuaz, mor), iri gruplar, bol süre, örtü/bomba yok.
        /// Yalnız level_002 ve level_003 yazılır (2026-12-01: torba 5 → 3, kullanıcı: "3. bölüm torba bölümü olsun"); katalogdaki 15+8k torba ve 19+8k su bölümleri değişmez.
        /// </summary>
        [MenuItem("KatKat/İlk su (2) ve torba (3) bölümlerini üret")]
        public static void BuildEarlyTrials()
        {
            const string Dir = "Assets/KatKat/Resources/Levels";
            var palette = new[] { "coral", "blue", "purple" };
            var report = new StringBuilder("# İlk su ve torba bölümleri\n\n");
            string water = null, wtext = null;
            for (int k = 0; k < 6 && water == null; k++)
            {
                var sp = new Spec
                {
                    // İlk deneme (8×8, tek tip 2 kat, kopya 0,5) çok kolaydı: açgözlü bot 8 hamleden önce bitiriyordu, tahta reddedildi.
                    Title = "level_2", Seed = 2 * 6151 + 1009 * k, W = 8, H = 9, NotchBottom = true, NotchKind = 1,
                    MinL = 2, MaxL = 3, Colors = 3, Copy = 0.45, WaterCells = 9, WaterDeep = false, WaterUnits = (x, y, l, r) => 1,
                    WaterShare = 0.66f, Timed = 300, Pace = 5.0f, Protect = 0, Catalog = true, Palette = palette, Refill = 18,
                };
                try { water = WaterLevel(sp, "level_002", out wtext); }
                catch (Exception e) { Debug.LogWarning($"[İlk su] deneme {k}: {e.Message}"); }
            }
            if (water == null) throw new Exception("[İlk su] level_002 üretilemedi");
            File.WriteAllText(Path.Combine(Dir, "level_002.json"), water, new UTF8Encoding(false));
            report.Append($"- 2 (su): {wtext}\n");

            string bag = null, btext = null;
            for (int k = 0; k < 6 && bag == null; k++)
            {
                var sp = new Spec
                {
                    Title = "level_5", Seed = 5 * 7919 + 1009 * k, W = 8, H = 9, NotchKind = 0, MinL = 2, MaxL = 3, Colors = 3,
                    Timed = 300, Orders = 4, BucketColors = 2, TargetMin = 20, TargetMax = 25, Copy = 0.34, Pace = 4.5f,
                    Refill = 16, Catalog = true, Palette = palette,
                };
                try { bag = BucketLevel(sp, "level_003", out var d, out var v, out var orders); btext = $"{orders}, süre {d.TimeLimit} sn"; }
                catch (Exception e) { Debug.LogWarning($"[İlk torba] deneme {k}: {e.Message}"); }
            }
            if (bag == null) throw new Exception("[İlk torba] level_003 üretilemedi");
            File.WriteAllText(Path.Combine(Dir, "level_003.json"), bag, new UTF8Encoding(false));
            report.Append($"- 3 (torba): {btext}\n");
            File.WriteAllText("Logs/early_trials.md", report.ToString());
            AssetDatabase.Refresh();
            Debug.Log("[İlk su/torba] " + report.ToString().Replace("\n", " "));
        }

        [MenuItem("KatKat/Test bölümlerini üret (Lab)")]
        public static void Build()
        {
            Directory.CreateDirectory(OutDir);
            var report = new StringBuilder("# Test bölümleri (Lab)\n\n| # | Başlık | Tahta | Hamle | Hedef | Açgözlü oyuncu |\n|---|---|---|---|---|---|\n");
            var specs = Specs();
            for (int n = 0; n < specs.Count; n++)
            {
                var sp = specs[n];
                string id = $"lab_{n + 1:00}";
                if (sp.IsWater)
                {
                    string wj = WaterLevel(sp, id, out var wText);
                    File.WriteAllText(Path.Combine(OutDir, id + ".json"), PlaceSpecials(wj, sp), new UTF8Encoding(false));
                    report.Append($"| {n + 1} | {sp.Title} | {sp.W}x{sp.H} | | {wText} | Won |\n");
                    Debug.Log($"[Lab] {id} {sp.Title}: {wText}");
                    continue;
                }
                if (sp.IsBucket)
                {
                    string bj = BucketLevel(sp, id, out var bd, out var bv, out var bOrders);
                    File.WriteAllText(Path.Combine(OutDir, id + ".json"), PlaceSpecials(bj, sp), new UTF8Encoding(false));
                    report.Append($"| {n + 1} | {sp.Title} | {sp.W}x{sp.H} | {sp.Timed} sn | {bOrders} | {bv} |\n");
                    Debug.Log($"[Lab] {id} {sp.Title}: {bv} ({bOrders})");
                    continue;
                }
                LevelData d = null;
                string json = null;
                Dictionary<string, int> got = null;
                int score = 0;
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    var rng = new System.Random(sp.Seed * 131 + attempt);
                    json = Compose(sp, id, rng, null, 0, 0);
                    d = LevelParser.Parse(json, id);
                    var errs = LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d));
                    if (errs.Count > 0) { Debug.LogWarning($"[Lab] {id} deneme {attempt}: {string.Join("; ", errs)}"); continue; }
                    var probe = LevelLoader.ToState(d);
                    foreach (var g in probe.Goals) g.Amount = 99999;
                    got = Greedy(probe, sp.SimMoves, out score, out _);
                    int total = 0; foreach (var v in got.Values) total += v;
                    if (total >= sp.SimMoves * 3) { json = Compose(sp, id, new System.Random(sp.Seed * 131 + attempt), got, score, 0); break; }
                    got = null;
                }
                if (got == null) throw new Exception($"[Lab] {id}: uygun tahta bulunamadı");
                // Gerçek hedeflerle kazanılabilirlik; kazanamazsa hedefler %10 küçülür.
                string verdict = "?";
                for (int shrink = 0; shrink < 6; shrink++)
                {
                    d = LevelParser.Parse(json, id);
                    var errs = LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d));
                    if (errs.Count > 0) throw new Exception($"[Lab] {id}: {string.Join("; ", errs)}");
                    Greedy(LevelLoader.ToState(d), sp.SimMoves, out _, out var status);
                    verdict = status.ToString();
                    if (status == GameStatus.Won) break;
                    json = Compose(sp, id, null, got, score, shrink + 1, json);
                }
                if (verdict != "Won") throw new Exception($"[Lab] {id}: açgözlü oyuncu kazanamadı ({verdict})");
                File.WriteAllText(Path.Combine(OutDir, id + ".json"), PlaceSpecials(json, sp), new UTF8Encoding(false));
                var goals = new StringBuilder();
                foreach (var g in d.Goals) goals.Append(g.Color).Append(' ').Append(g.Amount).Append(", ");
                report.Append($"| {n + 1} | {sp.Title} | {sp.W}x{sp.H} | {(sp.Timed > 0 ? sp.Timed + " sn" : sp.Moves + " hamle")} | {goals.ToString().TrimEnd(',', ' ')} | {verdict} |\n");
                Debug.Log($"[Lab] {id} {sp.Title}: {verdict}");
            }
            File.WriteAllText("Logs/lab_levels.md", report.ToString());
            AssetDatabase.Refresh();
            Debug.Log("[Lab] 10 test bölümü yazıldı");
        }

        /// <summary>Bölüm JSON'u. <paramref name="got"/> null ise yer tutucu hedef (oyun bitmez); değilse en çok toplanan renklerden
        /// hedefler. <paramref name="keep"/> verilirse hücreler ondan alınır (yalnız hedef küçültme).</summary>
        /// <summary>
        /// 2026-11-26: hazır özel taşları hücre satırlarına yazar ("special"). Hücre boş, örtülü, çakıllı ya da tuzaklıysa en yakın uygun
        /// hücreye kayar. "specials" yeteneği yoksa eklenir.
        /// </summary>
        private static string PlaceSpecials(string json, Spec sp)
        {
            if (sp.Pre == null || sp.Pre.Length == 0) return json;
            var lines = new List<string>(json.Split('\n'));
            var used = new HashSet<int>();
            foreach (var (px, py, k) in sp.Pre)
            {
                bool placed = false;
                for (int r = 0; r <= 4 && !placed; r++)
                    for (int dy = -r; dy <= r && !placed; dy++)
                        for (int dx = -r; dx <= r && !placed; dx++)
                        {
                            if (Math.Abs(dx) + Math.Abs(dy) != r) continue;
                            int x = px + dx, y = py + dy;
                            if (x < 0 || y < 0 || x >= sp.W || y >= sp.H || used.Contains(y * 100 + x)) continue;
                            string key = $"{{ \"x\": {x}, \"y\": {y}, \"active\": true,";
                            int li = lines.FindIndex(l => l.TrimStart().StartsWith(key));
                            if (li < 0) continue;
                            string line = lines[li];
                            if (line.Contains("\"layers\": []") || line.Contains("\"protected\": true") || line.Contains("\"special\"")
                                || (line.Contains("\"overlay\"") && !line.Contains("\"kind\": \"none\""))) continue;
                            lines[li] = line.Replace(key, key + $" \"special\": \"{k}\",");
                            used.Add(y * 100 + x);
                            placed = true;
                        }
                if (!placed) Debug.LogWarning($"[Lab] {sp.Title}: özel taş ({px},{py}) {k} yerleşmedi");
            }
            string outJson = string.Join("\n", lines);
            if (outJson.Contains("\"capabilities\": []")) outJson = outJson.Replace("\"capabilities\": []", "\"capabilities\": [\"specials\"]");
            else if (!outJson.Contains("\"specials\"")) outJson = outJson.Replace("\"capabilities\": [", "\"capabilities\": [\"specials\", ");
            return outJson;
        }

        private static string Compose(Spec sp, string id, System.Random rng, Dictionary<string, int> got, int score, int shrink, string keep = null)
        {
            string cells;
            if (keep != null)
            {
                int a = keep.IndexOf("\"cells\"", StringComparison.Ordinal);
                cells = keep.Substring(a);
            }
            else cells = Cells(sp, rng);
            var caps = new List<string> { "specials", "gravel" };
            if (sp.Clips > 0) caps.Add("clip");
            if (sp.Ice > 0) caps.Add("ice");
            if (sp.Stars > 0) caps.Add("star");
            var sb = new StringBuilder();
            sb.Append("{\n  \"schemaVersion\": 2,\n  \"id\": \"").Append(id).Append("\",\n");
            sb.Append("  \"capabilities\": [").Append(string.Join(", ", caps.ConvertAll(c => "\"" + c + "\""))).Append("],\n");
            sb.Append("  \"title\": \"").Append(sp.Title).Append("\",\n  \"trialType\": \"lab\",\n");
            sb.Append("  \"rules\": [").Append(sp.Protect > 0 ? "\"protect\"" : "").Append("],\n");
            sb.Append($"  \"width\": {sp.W},\n  \"height\": {sp.H},\n  \"moveLimit\": {(sp.Timed > 0 ? 99 : sp.Moves)},\n");
            if (sp.Timed > 0) sb.Append($"  \"timeLimit\": {sp.Timed},\n");
            sb.Append("  \"rollEnabled\": false,\n  \"startingRoll\": false,\n");
            int s1 = Math.Max(100, (int)(score * 0.55f) / 10 * 10), s2 = Math.Max(s1 + 50, (int)(score * 0.8f) / 10 * 10);
            sb.Append($"  \"stars\": [{s1}, {s2}],\n  \"goals\": [\n");
            if (got == null)
            {
                // Yer tutucu: tahtadaki ilk renkten 1 (doğrulayıcı geçsin); keşif oyununda miktar büyütülür, bölüm bitmez.
                const string Mark = "\"layers\": [\"";
                int q = cells.IndexOf(Mark, StringComparison.Ordinal) + Mark.Length;
                string first = cells.Substring(q, cells.IndexOf('"', q) - q);
                sb.Append("    { \"type\": \"collectColor\", \"color\": \"").Append(first).Append("\", \"amount\": 1 }\n");
            }
            else
            {
                var top = new List<KeyValuePair<string, int>>(got);
                top.Sort((x, y) => y.Value.CompareTo(x.Value));
                int k = Math.Min(sp.GoalColors, top.Count);
                float share = sp.GoalShare * (float)Math.Pow(0.9, shrink);
                for (int i = 0; i < k; i++)
                {
                    int amt = Math.Max(3, (int)(top[i].Value * share));
                    sb.Append("    { \"type\": \"collectColor\", \"color\": \"").Append(top[i].Key).Append("\", \"amount\": ").Append(amt).Append(" }").Append(i < k - 1 ? ",\n" : "\n");
                }
            }
            sb.Append("  ],\n  ").Append(cells);
            return sb.ToString();
        }

        /// <summary>
        /// Kovalı bölüm: tahta üretilir, renk bolluğuna göre sipariş sırası (kova renkleri sırayla, ardışık aynı renk yok, renk
        /// başına talep tahtadakinin en çok yarısı) kurulur; kovayı bilen açgözlü oyuncu süre/3 dokunuşta kazanmalı (kazanamazsa
        /// miktarlar %12 küçülür, olmazsa yeni tahta).
        /// </summary>
        private static string BucketLevel(Spec sp, string id, out LevelData d, out string verdict, out string orderText)
        {
            int taps = 400; // süre sonradan açgözlü oyuncunun eylem sayısından
            for (int attempt = 0; attempt < 60; attempt++)
            {
                var rng = new System.Random(sp.Seed * 131 + attempt);
                string probeJson = Compose(sp, id, rng, null, 0, 0);
                int cellsAt = probeJson.IndexOf("\"cells\"", StringComparison.Ordinal);
                string cells = probeJson.Substring(cellsAt);
                var d0 = LevelParser.Parse(probeJson, id);
                if (LevelValidator.ValidateStatic(d0, LevelValidator.ScopeFor(d0)).Count > 0) continue;
                var avail = new Dictionary<string, int>();
                foreach (var c in d0.Cells) foreach (var l in c.Layers) avail[l] = (avail.TryGetValue(l, out var v) ? v : 0) + 1;
                var colors = new List<string>(avail.Keys);
                colors.Sort((x, y) => avail[y].CompareTo(avail[x]));
                if (colors.Count > sp.BucketColors) colors.RemoveRange(sp.BucketColors, colors.Count - sp.BucketColors);
                // Renk başına 50–60 (5'in katı) görev; tahtadaki o rengin en çok %85'i. Sıra renkleri döndürür, rengin görevi
                // sıradaki torbalarına bölünür (miktar yalnız görev toplamı için; torba rengin kalanı kadar alır).
                var target = new Dictionary<string, int>();
                foreach (var c in colors)
                {
                    int t = sp.TargetMin + 5 * rng.Next((sp.TargetMax - sp.TargetMin) / 5 + 1);
                    target[c] = Math.Min(t, (int)((avail[c] + sp.Refill * 2.5f / Math.Max(1, sp.Colors)) * 0.8f)); // yeni yığınlar da sayılır
                }
                bool small = false;
                foreach (var c in colors) if (target[c] < sp.TargetMin) small = true;
                if (small) continue;
                var seq = new List<string>();
                for (int k = 0; k < sp.Orders; k++) seq.Add(colors[k % colors.Count]);
                var orders = new List<KeyValuePair<string, int>>();
                foreach (var c in colors)
                {
                    int parts = seq.FindAll(x => x == c).Count;
                    int each = target[c] / Math.Max(1, parts), rest = target[c] - each * Math.Max(1, parts);
                    for (int k = 0, seen = 0; k < seq.Count; k++)
                        if (seq[k] == c) { orders.Add(new KeyValuePair<string, int>(c, each + (seen == 0 ? rest : 0))); seen++; }
                }
                // Sıra: seq düzeninde (renkler dönüşümlü).
                var sized = new List<KeyValuePair<string, int>>();
                foreach (var c in seq)
                {
                    int i = orders.FindIndex(o => o.Key == c);
                    sized.Add(orders[i]);
                    orders.RemoveAt(i);
                }
                var probe = LevelParser.Parse(ComposeBucket(sp, id, cells, sized, 0, 999), id);
                Greedy(LevelLoader.ToState(probe), taps, out int score, out var status);
                if (status != GameStatus.Won) continue;
                int timed = Math.Max(60, Math.Min(sp.Timed, (int)Math.Ceiling(_greedyActions * sp.Pace / 5f) * 5));
                foreach (var c in _greedyCmds) if (c.Type != CommandType.Tap && c.Type != CommandType.UseSpecial && c.Type != CommandType.SendBucket && c.Type != CommandType.Swap) throw new Exception($"[Lab] {id}: kaydedilemeyen komut {c.Type}");
                string json = ComposeBucket(sp, id, cells, sized, score, timed, new List<Command>(_greedyCmds));
                d = LevelParser.Parse(json, id);
                var errs = LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d));
                if (errs.Count > 0) throw new Exception($"[Lab] {id}: {string.Join("; ", errs)}");
                verdict = "Won";
                var sums = new List<string>();
                foreach (var c in colors) sums.Add(c + " " + target[c]);
                orderText = string.Join(", ", sums) + $" ({sized.Count} torba, {timed} sn, açgözlü {_greedyActions} eylem)";
                return json;
            }
            throw new Exception($"[Lab] {id}: kazanılabilir kovalı tahta bulunamadı");
        }

        /// <summary>
        /// Su bölümü: tahta (sulu hücrelerle) üretilir; görev tahtadaki suyun payı. Suyu bilen açgözlü oyuncu görevi hamle sınırı
        /// olmadan kaç hamlede bitiriyorsa sınır onun <see cref="Spec.Slack"/> katı (yuvarlanır); aynı oyuncu gerçek sınırla kazanmalı.
        /// İsteğe bağlı ek renk görevi: oyuncunun o hamlelerde topladığı en bol rengin %60'ı.
        /// </summary>
        private static string WaterLevel(Spec sp, string id, out string text)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                var rng = new System.Random(sp.Seed * 131 + attempt);
                string cells = Cells(sp, rng);
                int total = 0;
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(cells, "\"water\": ([0-9])")) total += int.Parse(m.Groups[1].Value);
                int need = Math.Max(3, (int)Math.Round(total * sp.WaterShare));
                if (need > total) need = total;
                var probe = LevelParser.Parse(WaterJson(sp, id, cells, need, null, 0, 99, 0), id);
                if (attempt == 0) CheckBucketNotch(probe, id);
                if (LevelValidator.ValidateStatic(probe, LevelValidator.ScopeFor(probe)).Count > 0) continue;
                var got = Greedy(LevelLoader.ToState(probe), 90, out int score, out var status);
                if (status != GameStatus.Won) continue;
                int used = _greedyMoves;
                if (used < 8) continue; // çok kolay tahta
                int moves = Math.Max(10, (int)Math.Ceiling(used * sp.Slack));
                int timed = sp.Timed > 0 ? Math.Max(60, Math.Min(sp.Timed, (int)Math.Ceiling(_greedyActions * sp.Pace / 5f) * 5)) : 0;
                KeyValuePair<string, int>? colorGoal = null;
                if (sp.ColorGoal)
                {
                    var top = new List<KeyValuePair<string, int>>(got);
                    top.Sort((x, y) => y.Value.CompareTo(x.Value));
                    if (top.Count > 0) colorGoal = new KeyValuePair<string, int>(top[0].Key, Math.Max(10, (int)(top[0].Value * 0.6f) / 5 * 5));
                }
                string json = WaterJson(sp, id, cells, need, colorGoal, score, timed > 0 ? 99 : moves, timed);
                var d = LevelParser.Parse(json, id);
                var errs = LevelValidator.ValidateStatic(d, LevelValidator.ScopeFor(d));
                if (errs.Count > 0) throw new Exception($"[Lab] {id}: {string.Join("; ", errs)}");
                Greedy(LevelLoader.ToState(d), timed > 0 ? 90 : moves, out _, out var real);
                if (real != GameStatus.Won) continue;
                if (sp.Catalog) json = WaterJson(sp, id, cells, need, colorGoal, score, timed > 0 ? 99 : moves, timed, new List<Command>(_greedyCmds));
                int wetCells = System.Text.RegularExpressions.Regex.Matches(cells, "\"water\"").Count;
                text = $"su {need}/{total} ({wetCells} hücre), " + (timed > 0 ? $"{timed} sn" : $"{moves} hamle") + $" (açgözlü {used} hamle, {_greedyActions} eylem), {sp.Protect} bomba" + (colorGoal.HasValue ? $", {colorGoal.Value.Key} {colorGoal.Value.Value}" : "");
                return json;
            }
            throw new Exception($"[Lab] {id}: kazanılabilir su tahtası bulunamadı");
        }

        /// <summary>
        /// 2026-11-26 (kullanıcı: "testteki 10. bölümde kova güçlendiricilerin altında kalmış. Bölümleri oluştururken bu durumlara dikkat
        /// edelim"): kova oyuğu, etkin hücresi olan en alt satırdan yukarı en az 2 satır derin ve en iç satırda en az 4 sütun geniş olmalı
        /// (kova tepsinin içinde kalır, küçülmez). Değilse tahta biçimi düzeltilmeli.
        /// </summary>
        private static void CheckBucketNotch(LevelData d, string id)
        {
            var st = LevelLoader.ToState(d);
            var b = st.Board;
            int w = b.Width, h = b.Height, c0 = (w - 1) / 2, c1 = w / 2;
            int low = h - 1;
            for (; low > 0; low--) { bool any = false; for (int x = 0; x < w; x++) any |= b[x, low].Active; if (any) break; }
            int top = h;
            for (int y = h - 1; y >= 0; y--) { if (b[c0, y].Active || b[c1, y].Active) break; top = y; }
            int depth = low - top + 1;
            int l = c0, r = c1;
            if (top < h) { while (l - 1 >= 0 && !b[l - 1, top].Active) l--; while (r + 1 < w && !b[r + 1, top].Active) r++; }
            if (top >= h || depth < 2 || r - l + 1 < 4)
                throw new Exception($"[Lab] {id}: kova oyuğu yetersiz (derinlik {depth} satır, genişlik {r - l + 1} sütun); en az 2 satır × 4 sütun");
        }

        private static string WaterJson(Spec sp, string id, string cells, int need, KeyValuePair<string, int>? colorGoal, int score, int moves, int timed, List<Command> solution = null)
        {
            var caps = new List<string> { "specials", "water" };
            if (sp.Clips > 0) caps.Add("clip");
            if (sp.Ice > 0) caps.Add("ice");
            if (sp.Refill > 0) caps.Add("refill"); // 2026-11-26: su bölümünde de yukarıdan dolma (yeni yığın susuz)
            var sb = new StringBuilder();
            sb.Append("{\n  \"schemaVersion\": 2,\n  \"id\": \"").Append(id).Append("\",\n");
            sb.Append("  \"capabilities\": [").Append(string.Join(", ", caps.ConvertAll(c => "\"" + c + "\""))).Append("],\n");
            if (sp.Catalog) sb.Append("  \"trialType\": \"water\",\n  \"rules\": [").Append(sp.Protect > 0 ? "\"crack\"" : "").Append("],\n");
            else sb.Append("  \"title\": \"").Append(sp.Title).Append("\",\n  \"trialType\": \"lab\",\n  \"rules\": [").Append(sp.Protect > 0 ? "\"crack\"" : "").Append("],\n");
            sb.Append($"  \"width\": {sp.W},\n  \"height\": {sp.H},\n  \"moveLimit\": {moves},\n");
            if (timed > 0) sb.Append($"  \"timeLimit\": {timed},\n");
            // 2026-11-26 (kullanıcı: "kovayı en az 3 kez gönderebileceğimiz şekilde olmalı"): kapasite görevin en çok üçte biri.
            sb.Append($"  \"waterCap\": {Math.Max(2, need / 3)},\n");
            if (sp.Refill > 0) sb.Append($"  \"refill\": {{ \"count\": {sp.Refill}, \"minLayers\": 2, \"maxLayers\": 3 }},\n");
            sb.Append("  \"rollEnabled\": false,\n  \"startingRoll\": false,\n");
            int s1 = Math.Max(100, (int)(score * 0.55f) / 10 * 10), s2 = Math.Max(s1 + 50, (int)(score * 0.8f) / 10 * 10);
            sb.Append($"  \"stars\": [{s1}, {s2}],\n  \"goals\": [\n");
            sb.Append("    { \"type\": \"fillWater\", \"amount\": ").Append(need).Append(" }").Append(colorGoal.HasValue ? ",\n" : "\n");
            if (colorGoal.HasValue)
                sb.Append("    { \"type\": \"collectColor\", \"color\": \"").Append(colorGoal.Value.Key).Append("\", \"amount\": ").Append(colorGoal.Value.Value).Append(" }\n");
            sb.Append("  ],\n");
            if (solution != null)
            {
                sb.Append("  \"solution\": [\n");
                for (int i = 0; i < solution.Count; i++)
                {
                    var c = solution[i];
                    string step = c.Type == CommandType.SendBucket ? "{ \"type\": \"send\" }"
                        : c.Type == CommandType.UseSpecial ? $"{{ \"type\": \"use\", \"slot\": {c.Slot}, \"x\": {c.X}, \"y\": {c.Y} }}"
                        : c.Type == CommandType.Swap ? $"{{ \"type\": \"swap\", \"x\": {c.X}, \"y\": {c.Y}, \"dir\": {c.Row} }}"
                        : $"{{ \"type\": \"tap\", \"x\": {c.X}, \"y\": {c.Y} }}";
                    sb.Append("    ").Append(step).Append(i < solution.Count - 1 ? ",\n" : "\n");
                }
                sb.Append("  ],\n");
            }
            sb.Append("  ").Append(cells);
            return sb.ToString();
        }

        private static string ComposeBucket(Spec sp, string id, string cells, List<KeyValuePair<string, int>> orders, int score, int timed, List<Command> solution = null)
        {
            var sums = new List<KeyValuePair<string, int>>();
            foreach (var o in orders)
            {
                int i = sums.FindIndex(p => p.Key == o.Key);
                if (i < 0) sums.Add(o); else sums[i] = new KeyValuePair<string, int>(o.Key, sums[i].Value + o.Value);
            }
            var sb = new StringBuilder();
            sb.Append("{\n  \"schemaVersion\": 2,\n  \"id\": \"").Append(id).Append("\",\n");
            sb.Append("  \"capabilities\": [\"specials\", \"buckets\"").Append(sp.Refill > 0 ? ", \"refill\"" : "").Append("],\n");
            if (sp.Catalog) sb.Append("  \"trialType\": \"bag\",\n  \"rules\": [],\n");
            else sb.Append("  \"title\": \"").Append(sp.Title).Append("\",\n  \"trialType\": \"lab\",\n  \"rules\": [],\n");
            sb.Append($"  \"width\": {sp.W},\n  \"height\": {sp.H},\n  \"moveLimit\": 99,\n  \"timeLimit\": {timed},\n");
            sb.Append("  \"rollEnabled\": false,\n  \"startingRoll\": false,\n");
            int s1 = Math.Max(100, (int)(score * 0.55f) / 10 * 10), s2 = Math.Max(s1 + 50, (int)(score * 0.8f) / 10 * 10);
            sb.Append($"  \"stars\": [{s1}, {s2}],\n  \"goals\": [\n");
            for (int i = 0; i < sums.Count; i++)
                sb.Append("    { \"type\": \"collectColor\", \"color\": \"").Append(sums[i].Key).Append("\", \"amount\": ").Append(sums[i].Value).Append(" }").Append(i < sums.Count - 1 ? ",\n" : "\n");
            sb.Append("  ],\n");
            if (sp.Refill > 0) sb.Append($"  \"refill\": {{ \"count\": {sp.Refill}, \"minLayers\": 2, \"maxLayers\": 3 }},\n");
            sb.Append("  \"buckets\": [\n");
            for (int i = 0; i < orders.Count; i++)
                sb.Append("    { \"color\": \"").Append(orders[i].Key).Append("\", \"amount\": ").Append(orders[i].Value).Append(" }").Append(i < orders.Count - 1 ? ",\n" : "\n");
            sb.Append("  ],\n");
            if (sp.Catalog && solution != null)
            {
                sb.Append("  \"solution\": [\n");
                for (int i = 0; i < solution.Count; i++)
                {
                    var c = solution[i];
                    string step = c.Type == CommandType.SendBucket ? "{ \"type\": \"send\" }"
                        : c.Type == CommandType.UseSpecial ? $"{{ \"type\": \"use\", \"slot\": {c.Slot}, \"x\": {c.X}, \"y\": {c.Y} }}"
                        : c.Type == CommandType.Swap ? $"{{ \"type\": \"swap\", \"x\": {c.X}, \"y\": {c.Y}, \"dir\": {c.Row} }}"
                        : $"{{ \"type\": \"tap\", \"x\": {c.X}, \"y\": {c.Y} }}";
                    sb.Append("    ").Append(step).Append(i < solution.Count - 1 ? ",\n" : "\n");
                }
                sb.Append("  ],\n");
            }
            sb.Append("  ").Append(cells);
            return sb.ToString();
        }

        /// <summary>
        /// Katman derinliği başına (0 = üst yüzey, 1 = bir alttaki) bitişik aynı renk grubu tavanı: aşan grubun en çok komşulu
        /// taşı, komşularında o derinlikte olmayan renge boyanır. Derinlik hücre başına üstten sayılır.
        /// </summary>
        private static void CapGroups(Spec sp, List<string>[,] layers, List<string> colors, System.Random rng, int[] caps)
        {
            string At(int x, int y, int d)
            {
                if (x < 0 || y < 0 || x >= sp.W || y >= sp.H || layers[x, y] == null) return null;
                var l = layers[x, y];
                return d < l.Count ? l[l.Count - 1 - d] : null;
            }
            var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            for (int d = 0; d < caps.Length; d++)
                for (int guard = 0; guard < 600; guard++)
                {
                    List<(int x, int y)> big = null;
                    var seen = new bool[sp.W, sp.H];
                    for (int y = 0; y < sp.H && big == null; y++)
                    for (int x = 0; x < sp.W && big == null; x++)
                    {
                        string c = At(x, y, d);
                        if (c == null || seen[x, y]) continue;
                        var comp = new List<(int x, int y)> { (x, y) };
                        seen[x, y] = true;
                        for (int q = 0; q < comp.Count; q++)
                            foreach (var (dx, dy) in dirs)
                            {
                                int nx = comp[q].x + dx, ny = comp[q].y + dy;
                                if (At(nx, ny, d) == c && !seen[nx, ny]) { seen[nx, ny] = true; comp.Add((nx, ny)); }
                            }
                        if (comp.Count > caps[d]) big = comp;
                    }
                    if (big == null) break;
                    var pick = big.OrderByDescending(p => dirs.Count(t => big.Contains((p.x + t.Item1, p.y + t.Item2)))).ThenBy(_ => rng.Next()).First();
                    var near = new HashSet<string>();
                    foreach (var (dx, dy) in dirs) { var n = At(pick.x + dx, pick.y + dy, d); if (n != null) near.Add(n); }
                    var l = layers[pick.x, pick.y];
                    string cur = l[l.Count - 1 - d];
                    var free = colors.Where(c => !near.Contains(c)).ToList();
                    if (free.Count == 0) free = colors.Where(c => c != cur).ToList();
                    l[l.Count - 1 - d] = free[rng.Next(free.Count)];
                }
        }

        private static string Cells(Spec sp, System.Random rng)
        {
            var palette = new List<string>(sp.Palette ?? Palette);
            // Renk seti tohuma göre döner (bölümler farklı renklerle).
            int rot = rng.Next(palette.Count);
            var colors = new List<string>();
            for (int i = 0; i < sp.Colors; i++) colors.Add(palette[(rot + i) % palette.Count]);
            var top = new string[sp.W, sp.H];
            var layers = new List<string>[sp.W, sp.H];
            for (int y = 0; y < sp.H; y++)
            for (int x = 0; x < sp.W; x++)
            {
                if (sp.Empty(x, y)) continue;
                int n = rng.Next(sp.MinL, sp.MaxL + 1);
                var l = new List<string>();
                for (int k = 0; k < n; k++) l.Add(colors[rng.Next(colors.Count)]);
                // Üst renk komşusuna benzesin (gruplar oluşsun; sürükle-değiştir bölümünde daha az).
                double copy = sp.Copy >= 0 ? sp.Copy : sp.MaxL <= 2 ? 0.25 : 0.45;
                if (rng.NextDouble() < copy)
                {
                    string near = x > 0 && top[x - 1, y] != null && (y == 0 || top[x, y - 1] == null || rng.Next(2) == 0) ? top[x - 1, y] : y > 0 ? top[x, y - 1] : null;
                    if (near != null) l[l.Count - 1] = near;
                }
                layers[x, y] = l;
                top[x, y] = l[l.Count - 1];
            }
            // 2026-12-01 (kullanıcı: "su bölümlerinde çoook büyük gruplar var … özellikle üst katmanda olmayacak. alt katmanda kısmen
            // büyük gruplar olabilir"): su bölümünde üst yüzeyde grup en çok 4, bir alttaki katta en çok 6 taş.
            if (sp.IsWater) CapGroups(sp, layers, colors, rng, new[] { 4, 6 });
            // Özel hücre seçimi: çakıl, bomba (korunan), ataş, buz, yıldız aynı hücreye düşmez.
            var used = new HashSet<int>();
            var gravel = new HashSet<int>();
            for (int y = 0; y < sp.H; y++)
            for (int x = 0; x < sp.W; x++)
                if (layers[x, y] != null && sp.Gravel(x, y)) { gravel.Add(y * sp.W + x); used.Add(y * sp.W + x); }
            HashSet<int> Pick(int count, Func<int, int, bool> ok)
            {
                var set = new HashSet<int>();
                for (int guard = 0; set.Count < count && guard < 500; guard++)
                {
                    int x = rng.Next(sp.W), y = rng.Next(sp.H), i = y * sp.W + x;
                    if (layers[x, y] == null || used.Contains(i) || !ok(x, y)) continue;
                    set.Add(i); used.Add(i);
                }
                return set;
            }
            // Su (2026-11-25): aday hücreler karıştırılır; derin yeğlenirse katmanı çok olan önce. Birim 1–3, katmandan fazla değil.
            var water = new Dictionary<int, int>();
            if (sp.WaterCells > 0)
            {
                var cand = new List<int>();
                for (int y = 0; y < sp.H; y++)
                for (int x = 0; x < sp.W; x++)
                    if (layers[x, y] != null && !used.Contains(y * sp.W + x) && sp.WaterAt(x, y)) cand.Add(y * sp.W + x);
                for (int k = cand.Count - 1; k > 0; k--) { int j = rng.Next(k + 1); (cand[k], cand[j]) = (cand[j], cand[k]); }
                if (sp.WaterDeep) cand.Sort((a, b) => layers[b % sp.W, b / sp.W].Count.CompareTo(layers[a % sp.W, a / sp.W].Count));
                for (int k = 0; k < cand.Count && water.Count < sp.WaterCells; k++)
                {
                    int i = cand[k], x = i % sp.W, y = i / sp.W;
                    water[i] = Math.Max(1, Math.Min(3, Math.Min(layers[x, y].Count, sp.WaterUnits(x, y, layers[x, y].Count, rng))));
                }
            }
            var protect = Pick(sp.Protect, (x, y) => y >= 2 && !water.ContainsKey(y * sp.W + x));
            Func<int, int, bool> cover = (x, y) => !sp.CoverOnWater || water.ContainsKey(y * sp.W + x);
            var clips = Pick(sp.Clips, cover);
            var ice = Pick(sp.Ice, cover);
            var stars = Pick(sp.Stars, (x, y) => layers[x, y].Count >= 2);
            var sb = new StringBuilder("\"cells\": [\n");
            bool first = true;
            for (int y = 0; y < sp.H; y++)
            for (int x = 0; x < sp.W; x++)
            {
                if (!first) sb.Append(",\n");
                first = false;
                int i = y * sp.W + x;
                if (layers[x, y] == null) { sb.Append($"    {{ \"x\": {x}, \"y\": {y}, \"active\": false, \"layers\": [] }}"); continue; }
                string ov = gravel.Contains(i) ? "{ \"kind\": \"gravel\" }" : clips.Contains(i) ? "{ \"kind\": \"clip\", \"hits\": 1 }" : ice.Contains(i) ? "{ \"kind\": \"ice\", \"hits\": 1 }" : "{ \"kind\": \"none\" }";
                sb.Append($"    {{ \"x\": {x}, \"y\": {y}, \"active\": true, \"layers\": [")
                  .Append(string.Join(", ", layers[x, y].ConvertAll(c => "\"" + c + "\"")))
                  .Append("], \"overlay\": ").Append(ov)
                  .Append(", \"hasBottomStar\": ").Append(stars.Contains(i) ? "true" : "false");
                if (protect.Contains(i)) sb.Append(", \"protected\": true");
                if (water.TryGetValue(i, out var wu)) sb.Append(", \"water\": ").Append(wu);
                sb.Append(" }");
            }
            sb.Append("\n  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>Açgözlü oyuncu: tepside Kürek varsa çakıla; yoksa en çok katman toplayan güvenli dokunuş; yoksa güvenli
        /// sürükle-değiştir; yoksa tepsideki başka özel taş. Toplanan renkleri sayar.</summary>
        /// <summary>Son açgözlü oyunun bütün eylemleri (dokunuş, tepsi, torba gönderme).</summary>
        private static int _greedyActions;
        /// <summary>Son açgözlü oyunun hamle harcayan dokunuşları.</summary>
        private static int _greedyMoves;
        /// <summary>Son açgözlü oyunun komutları (katalog bölümünün kayıtlı çözümü).</summary>
        private static readonly List<Command> _greedyCmds = new List<Command>();

        private static Dictionary<string, int> Greedy(LevelState s, int maxMoves, out int score, out GameStatus status)
        {
            var got = new Dictionary<string, int>();
            int guard = 0, made = 0, emptySends = 0;
            _greedyActions = 0;
            _greedyCmds.Clear();
            while (s.Status == GameStatus.Idle && s.MovesLeft > 0 && made < maxMoves && guard++ < maxMoves * 4)
            {
                MoveResult best = null;
                LevelState bestState = null;
                int bestGain = -1;
                void Try(Command c)
                {
                    var t = s.Clone();
                    var r = RulesEngine.TryApply(t, c);
                    if (!r.Accepted || t.ProtectedBroken || r.Cracks.Count > 0) return;
                    int gain = 0;
                    foreach (var w in r.Waves) gain += w.Cells.Count;
                    foreach (var w in r.Waves) gain += w.GravelCleared.Count * 2;
                    foreach (var w in r.Waves) gain += w.BucketCells.Count * 8; // kova kipi: kovaya giden taş öncelikli
                    gain += r.BucketSends.Count * 20;
                    // Su kipi: akan su çok değerli; sulu hücreyi kazımak da (dibe yaklaşır).
                    foreach (var w in r.Waves) foreach (var cp in w.Cells) { gain += cp.Water * 14; if (s.Board[cp.X, cp.Y].Water > 0) gain += 3; }
                    if (t.Status == GameStatus.Won) gain += 1000;
                    if (t.Status == GameStatus.LostNoLegalMoves) gain -= 1000;
                    if (gain > bestGain) { bestGain = gain; best = r; bestState = t; }
                }
                var b = s.Board;
                int shovel = s.Tray.IndexOf(SpecialKind.Shovel);
                if (shovel >= 0)
                    for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].Gravel) { Try(Command.UseSpecial(shovel, b.X(i), b.Y(i))); break; }
                if (best == null)
                {
                    foreach (var g in GroupFinder.AllComponents(b)) if (g.Count >= GroupFinder.MinGroup) Try(Command.Tap(b.X(g[0]), b.Y(g[0])));
                    for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].HasSpecial) Try(Command.Tap(b.X(i), b.Y(i)));
                    // 2026-11-26: Altın Rulo komşuya sürüklenir, roket komşu rokete sürüklenince çift roket.
                    for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].HasSpecial) for (int dir = 0; dir < 4; dir++) Try(Command.Swap(b.X(i), b.Y(i), dir));
                }
                if (best == null)
                    for (int slot = 0; slot < s.Tray.Count && best == null; slot++)
                        for (int i = 0; i < b.Count; i++) Try(Command.UseSpecial(slot, b.X(i), b.Y(i)));
                // Torba kipi: hiçbir dokunuş torbaya taş vermiyorsa torba gönderilir (doluysa teslim; boşsa sıradaki renk gelir).
                // Torba kendiliğinden gitmez (2026-11-23); boş gönderim arka arkaya sıradaki renk sayısını aşmaz.
                if (s.Bucket != null && s.Bucket.Active && (s.Bucket.Have > 0 || emptySends < s.Bucket.Queue.Count + 1))
                {
                    int bucketGain = 0;
                    if (best != null) foreach (var w in best.Waves) bucketGain += w.BucketCells.Count;
                    if (bucketGain == 0 || s.Bucket.Have >= s.Bucket.Need)
                    {
                        var t = s.Clone();
                        bool empty = s.Bucket.Have == 0;
                        var r = RulesEngine.TryApply(t, Command.SendBucket());
                        if (r.Accepted) { best = r; bestState = t; emptySends = empty ? emptySends + 1 : 0; }
                    }
                }
                // 2026-11-26 su kovası: dolunca, kalan görevi karşılayınca ya da su veren hamle yokken gönderilir.
                if (s.WaterCap > 0 && s.WaterHave > 0)
                {
                    int left = 0;
                    foreach (var gg in s.Goals) if (gg.Type == GoalType.FillWater) left = gg.Amount - gg.Progress;
                    int flow = 0;
                    if (best != null) foreach (var w in best.Waves) flow += w.WaterCollected;
                    // Taşacaksa önce gönder (su boşa gitmesin).
                    if (s.WaterHave >= s.WaterCap || s.WaterHave >= left || best == null || s.WaterHave + flow > s.WaterCap)
                    {
                        var t = s.Clone();
                        var r = RulesEngine.TryApply(t, Command.SendBucket());
                        if (r.Accepted) { best = r; bestState = t; }
                    }
                }
                if (best != null && best.Command.Type != CommandType.SendBucket) emptySends = 0;
                if (best == null) break;
                foreach (var w in best.Waves)
                    foreach (var c in w.Cells)
                    {
                        string key = ColorIds.ToId(c.Removed);
                        got[key] = got.TryGetValue(key, out var v) ? v + 1 : 1;
                    }
                if (best.Command.Type != CommandType.UseSpecial && best.Command.Type != CommandType.SendBucket) made++; // tepsi ve kova hamle harcamaz
                _greedyActions++;
                _greedyCmds.Add(best.Command);
                s = bestState;
            }
            score = s.Score;
            status = s.Status;
            _greedyMoves = made;
            return got;
        }
    }
}
