using System;
using System.Collections.Generic;

namespace KatKat.Core
{
    /// <summary>
    /// 2026-12-04 blok indirme (yalnız test; kullanıcı: "Blok indirme oyunu yapıyoruz mevcut taşlarımız ile. bloklar kendi mantıklı
    /// alanlara inecek. oyuncuda tahtada grupları patlatarak blokların en üste kadar dolmamasını sağlayacak. Her taş aşağıya doğru
    /// konumlanacak. taşlar 2 katlı olacak. inen blokta katlı olacak. Blok kendi katında taş sınırına gelirse ... alt kattaki taş
    /// sınıra gelirse orada kalacak 2. kattaki taş devam edecek taki sınıra gelene kadar"; "inen bloklar büyükte olabilir l olabilir
    /// küp olabilir z olabilir"; tarayıcı demosu onaylandı: "tam olarak böyle").
    /// <para>Tahta satır 0 en üstte (ekranın üstü), aşağı = y artar. Hücrede en çok 2 kat: Layers[0] kat 1, Layers[1] kat 2.</para>
    /// <para>İnen blok iki katlı bir şekil (küp, L, J, Z, S, T, çubuk); her katın şekli kendi katında tek parça iner, o katta bir taşı
    /// engele (alttaki taş ya da zemin) değince o kat durur, öbür kat inmeye devam eder. İki kat da durunca taşlar tahtaya yazılır ve
    /// <see cref="Settle"/>: her taş kendi katında boşluğa düşer, altı boş kat 2 taşı kat 1'e iner.</para>
    /// </summary>
    public static class DropBlocks
    {
        /// <summary>2026-12-04 (kullanıcı: "tek kat olsun blok indirme"): bloklar ve tahta tek katlı. Kod çok katı destekler.</summary>
        public const int Layers = 1;

        /// <summary>
        /// Açıkken kural motoru patlamadan sonra <see cref="Settle"/> çağırmaz; desteksiz taşları oyun serbest taş olarak akıcı düşürür
        /// (GameController.Drop). Oyun blok indirme bölümü açarken ayarlar.
        /// </summary>
        public static bool DeferSettle;

        /// <summary>Patlatma aşamasında yıldız eşikleri: temizlenen taş oranı (1. yıldız kazanmak için gerekir).</summary>
        public static readonly float[] StarAt = { 0.35f, 0.6f, 0.85f };

        /// <summary>Tahtadaki taş sayısı.</summary>
        public static int Stones(BoardState b)
        {
            int n = 0;
            for (int i = 0; i < b.Count; i++) n += b[i].Layers.Count;
            return n;
        }

        /// <summary>Patlatma aşamasında temizlenen oran (0–1); aşama başlamadıysa 0.</summary>
        public static float Cleared(LevelState s) => Cleared(s.DropTotal, Stones(s.Board));

        public static float Cleared(int total, int remaining) => total <= 0 ? 0f : Math.Max(0f, Math.Min(1f, 1f - remaining / (float)total));

        /// <summary>Temizlenen orana göre yıldız (0–3).</summary>
        public static int StarsFor(float cleared)
        {
            int n = 0;
            foreach (var t in StarAt) if (cleared >= t - 1e-4f) n++;
            return n;
        }

        /// <summary>Şekiller (satır, sütun) hücre kaymalarıyla; döndürülmüş biçimleri ayrı girdi.</summary>
        public static readonly int[][,] Shapes =
        {
            new[,] { { 0, 0 }, { 0, 1 }, { 1, 0 }, { 1, 1 } },             // küp
            new[,] { { 0, 0 }, { 1, 0 }, { 2, 0 }, { 2, 1 } },             // L
            new[,] { { 0, 1 }, { 1, 1 }, { 2, 1 }, { 2, 0 } },             // J
            new[,] { { 0, 0 }, { 0, 1 }, { 0, 2 }, { 1, 0 } },             // L yatık
            new[,] { { 0, 0 }, { 0, 1 }, { 1, 1 }, { 1, 2 } },             // Z
            new[,] { { 0, 1 }, { 0, 2 }, { 1, 0 }, { 1, 1 } },             // S
            new[,] { { 0, 0 }, { 0, 1 }, { 0, 2 }, { 1, 1 } },             // T
            new[,] { { 0, 0 }, { 0, 1 }, { 0, 2 }, { 0, 3 } },             // yatay çubuk
            new[,] { { 0, 0 }, { 1, 0 }, { 2, 0 } },                       // dikey çubuk
        };

        /// <summary>
        /// 2026-12-08 (kullanıcı: "Bloklar 7 sütunlu tahtalarda 3 taş ile blok oluştursun kare 4 taş olabilir"): dar tahtanın şekilleri —
        /// 3 taşlık çubuklar ve köşeler, bir de 4 taşlık kare.
        /// </summary>
        public static readonly int[][,] Shapes3 =
        {
            new[,] { { 0, 0 }, { 0, 1 }, { 1, 0 }, { 1, 1 } },             // kare
            new[,] { { 0, 0 }, { 0, 1 }, { 0, 2 } },                       // yatay çubuk
            new[,] { { 0, 0 }, { 1, 0 }, { 2, 0 } },                       // dikey çubuk
            new[,] { { 0, 0 }, { 1, 0 }, { 1, 1 } },                       // köşe
            new[,] { { 0, 1 }, { 1, 0 }, { 1, 1 } },                       // köşe
            new[,] { { 0, 0 }, { 0, 1 }, { 1, 0 } },                       // köşe
            new[,] { { 0, 0 }, { 0, 1 }, { 1, 1 } },                       // köşe
        };

        /// <summary>İnen iki katlı blok. Row[k]: k. katın şekil kökü satırı; Colors[k][i]: k. kattaki i. taşın rengi.</summary>
        public sealed class Piece
        {
            public int[,] Cells;
            public int Column;
            /// <summary>Sürpriz taşlar: bit i = i. taş (0 yok).</summary>
            public int MysteryMask;
            public bool IsMystery(int i) => (MysteryMask >> i & 1) != 0;
            /// <summary>2026-12-08 (kullanıcı: "İnen bloklarda taşlardan biri buzlu olsun ... İleri bölümlerde kasa olacak"): buzlu / kasalı taş.</summary>
            public int IceMask, CrateMask;
            public bool IsIce(int i) => (IceMask >> i & 1) != 0;
            public bool IsCrate(int i) => (CrateMask >> i & 1) != 0;
            public readonly int[] Row = new int[Layers];
            public readonly bool[] Done = new bool[Layers];
            public readonly LayerColor[][] Colors = new LayerColor[Layers][];
            public int Count => Cells.GetLength(0);
            public int Dy(int i) => Cells[i, 0];
            public int Dx(int i) => Cells[i, 1];
            public bool Landed { get { foreach (bool d in Done) if (!d) return false; return true; } }
        }

        /// <summary>Hücrede k. kat dolu mu (kat 2 yalnız kat 1 doluyken var olur).</summary>
        public static bool Occupied(BoardState b, int x, int y, int k) => b[x, y].Active && (b[x, y].Layers.Count > k || k == 0 && Solid(b[x, y]));

        /// <summary>Dolu sayılan ve düşmeyen hücre: kasa (altında taş) ya da taşsız hücrede duran özel taş.</summary>
        public static bool Solid(CellState c) => c.Crate > 0 || c.Dmm != 0 || c.HasSpecial && c.Layers.Count == 0;

        public static bool Fits(BoardState b, Piece p, int k, int row)
        {
            for (int i = 0; i < p.Count; i++)
            {
                int x = p.Column + p.Dx(i), y = row + p.Dy(i);
                if (!b.InBounds(x, y) || !b[x, y].Active || Occupied(b, x, y, k)) return false;
            }
            return true;
        }

        /// <summary>
        /// Yeni blok: rastgele şekil, şeklin iki katta da en üst sırada sığdığı rastgele sütun. Hiçbir yere sığmıyorsa null (tahta doldu).
        /// </summary>
        public static Piece Spawn(BoardState b, Random rng, IReadOnlyList<LayerColor> palette)
        {
            var shape = Shapes[rng.Next(Shapes.Length)];
            int w = 0;
            for (int i = 0; i < shape.GetLength(0); i++) w = Math.Max(w, shape[i, 1] + 1);
            var p = new Piece { Cells = shape };
            var cols = new List<int>();
            for (int c = 0; c + w <= b.Width; c++)
            {
                p.Column = c;
                if (Fits(b, p, 0, 0) && Fits(b, p, 1, 0)) cols.Add(c);
            }
            if (cols.Count == 0) return null;
            p.Column = cols[rng.Next(cols.Count)];
            for (int k = 0; k < Layers; k++)
            {
                p.Row[k] = 0;
                p.Colors[k] = new LayerColor[p.Count];
                for (int i = 0; i < p.Count; i++) p.Colors[k][i] = palette[rng.Next(palette.Count)];
            }
            return p;
        }

        /// <summary>Sıradaki blok (yerleşmemiş): rastgele şekil ve iki katın renkleri.</summary>
        public static Piece Make(Random rng, IReadOnlyList<LayerColor> palette) => Make(rng, palette, -1f);

        /// <summary>
        /// 2026-12-05 (kullanıcı: "çok fazla grup oluşuyor. Biraz zor olması için renklerin denk gelişini seviyeye göre zorlaştıralım"):
        /// <paramref name="same"/> ≥ 0 ise bloğun her taşı, blok içindeki komşusunun rengini yalnız bu olasılıkla alır; yoksa
        /// komşularından farklı renk seçilir. &lt; 0: tamamen rastgele.
        /// </summary>
        public static Piece Make(Random rng, IReadOnlyList<LayerColor> palette, float same) => Make(rng, palette, same, false);

        /// <param name="small">Dar tahta (7 sütun): <see cref="Shapes3"/> şekilleri.</param>
        public static Piece Make(Random rng, IReadOnlyList<LayerColor> palette, float same, bool small)
        {
            var set = small ? Shapes3 : Shapes;
            var p = new Piece { Cells = set[rng.Next(set.Length)], Column = -1 };
            var nb = new List<LayerColor>();
            var pool = new List<LayerColor>();
            for (int k = 0; k < Layers; k++)
            {
                p.Row[k] = 0;
                p.Colors[k] = new LayerColor[p.Count];
                for (int i = 0; i < p.Count; i++)
                {
                    LayerColor c = palette[rng.Next(palette.Count)];
                    if (same >= 0f)
                    {
                        nb.Clear();
                        for (int j = 0; j < i; j++)
                            if (Math.Abs(p.Dy(i) - p.Dy(j)) + Math.Abs(p.Dx(i) - p.Dx(j)) == 1) nb.Add(p.Colors[k][j]);
                        if (nb.Count > 0)
                        {
                            if (rng.NextDouble() < same) c = nb[rng.Next(nb.Count)];
                            else
                            {
                                pool.Clear();
                                foreach (var q in palette) if (!nb.Contains(q)) pool.Add(q);
                                if (pool.Count > 0) c = pool[rng.Next(pool.Count)];
                            }
                        }
                    }
                    p.Colors[k][i] = c;
                }
            }
            return p;
        }

        /// <summary>
        /// 2026-12-04 (bekleme penceresinin altındaki ok tahtanın ortasını gösterir): blok en üst sırada ortaya en yakın, iki katta da
        /// sığdığı sütuna konur. Hiçbir yere sığmıyorsa false (tahta doldu).
        /// </summary>
        public static bool PlaceCentered(BoardState b, Piece p, int row = 0)
        {
            int w = 0;
            for (int i = 0; i < p.Count; i++) w = Math.Max(w, p.Dx(i) + 1);
            float mid = (b.Width - w) * 0.5f;
            int best = -1;
            float bestD = float.MaxValue;
            for (int c = 0; c + w <= b.Width; c++)
            {
                p.Column = c;
                if (!Fits(b, p, 0, row) || !Fits(b, p, 1, row)) continue;
                float d = Math.Abs(c - mid);
                if (d < bestD) { bestD = d; best = c; }
            }
            p.Column = best;
            return best >= 0;
        }

        /// <summary>Bir adım: duramamış her kat bir satır iner ya da durur. İki kat da durduysa tahtaya yazar, oturtur ve true döner.</summary>
        public static bool Step(BoardState b, Piece p)
        {
            for (int k = 0; k < Layers; k++)
            {
                if (p.Done[k]) continue;
                if (Fits(b, p, k, p.Row[k] + 1)) p.Row[k]++;
                else p.Done[k] = true;
            }
            if (!p.Landed) return false;
            Land(b, p);
            return true;
        }

        /// <summary>k. katın bir satır daha inebilir mi (görünümde yumuşak iniş için).</summary>
        public static bool CanFall(BoardState b, Piece p, int k) => !p.Done[k] && Fits(b, p, k, p.Row[k] + 1);

        private static void Land(BoardState b, Piece p)
        {
            var grid = Read(b);
            for (int k = 0; k < Layers; k++)
                for (int i = 0; i < p.Count; i++)
                    grid[k][p.Row[k] + p.Dy(i), p.Column + p.Dx(i)] = p.Colors[k][i];
            SettleGrid(b, grid);
            Write(b, grid);
        }

        /// <summary>Her taş kendi katında altındaki boşluğa düşer; altı boş kat 2 taşı kat 1'e iner (kararlı olana dek). Değişiklik varsa true.</summary>
        public static bool Settle(BoardState b)
        {
            var grid = Read(b);
            bool moved = SettleGrid(b, grid);
            if (moved) Write(b, grid);
            return moved;
        }

        private static bool SettleGrid(BoardState b, LayerColor?[][,] g)
        {
            bool any = false, moved = true;
            while (moved)
            {
                moved = false;
                for (int k = 0; k < Layers; k++)
                    for (int x = 0; x < b.Width; x++)
                        for (int y = b.Height - 2; y >= 0; y--)
                            // 2026-12-05 blok indirme buzu: donmuş taş yerinde kalır (buz çözülünce düşer).
                            if (g[k][y, x] != null && g[k][y + 1, x] == null && b[x, y + 1].Active && !Solid(b[x, y + 1]) && b[x, y].IceHitsRemaining <= 0 && b[x, y].Crate <= 0)
                            {
                                g[k][y + 1, x] = g[k][y, x];
                                g[k][y, x] = null;
                                moved = true;
                            }
                if (Layers > 1)
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                        if (g[1][y, x] != null && g[0][y, x] == null)
                        {
                            g[0][y, x] = g[1][y, x];
                            g[1][y, x] = null;
                            moved = true;
                        }
                any |= moved;
            }
            return any;
        }

        private static LayerColor?[][,] Read(BoardState b)
        {
            var g = new LayerColor?[Layers][,];
            for (int k = 0; k < Layers; k++) g[k] = new LayerColor?[b.Height, b.Width];
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var ls = b[x, y].Layers;
                    for (int k = 0; k < Layers && k < ls.Count; k++) g[k][y, x] = ls[k];
                }
            return g;
        }

        private static void Write(BoardState b, LayerColor?[][,] g)
        {
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var ls = b[x, y].Layers;
                    ls.Clear();
                    for (int k = 0; k < Layers && g[k][y, x] != null; k++) ls.Add(g[k][y, x].Value);
                }
        }
    }
}
