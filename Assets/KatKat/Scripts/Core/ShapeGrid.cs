using System;
using System.Collections.Generic;

namespace KatKat.Core
{
    /// <summary>
    /// 2026-12-02 iki katlı bölüm testi, üst kat (kullanıcı: "ilk katta mevcut taşlarımız değil şekiller olacak; sürükle bırak yer
    /// değiştir yöntemi ile patlatma yapacak; hamle sınırı olmayacak fakat patlayanlar yerine yeni gelenlerin bir sınırı olacak;
    /// kilitlenene kadar veya tamamen temizlenene kadar alt katmana dokunulamayacak"; "üst kat düz patlama", "alt katı etkilemeyecek").
    /// Saf kurallar: komşu iki şekil yalnız eşleşme doğuruyorsa yer değiştirir; satır/sütunda 3+ aynı şekil patlar; şekiller
    /// sütunda aşağı düşer; boşalan üst hücrelere yeni şekil gelir, sayaç bitince gelmez (hücre boş kalır, alt kat görünür).
    /// Yapılacak yer değiştirme kalmayınca kat kilitlenir. Satır 0 üstte.
    /// </summary>
    public sealed class ShapeGrid
    {
        public const int Empty = -1;
        public readonly int Width, Height, Kinds;
        public readonly bool[] Active;
        public readonly int[] Kind;
        public int RefillLeft;
        private readonly Random _rng;

        /// <summary>Bir dalga: patlayanlar, düşenler (from → to) ve yeni gelenler (hücre, tür, kaçıncı sıradan düştüğü).</summary>
        public sealed class Step
        {
            public readonly List<int> Cleared = new List<int>();
            public readonly List<(int from, int to)> Falls = new List<(int, int)>();
            public readonly List<(int cell, int kind, int drop)> Spawns = new List<(int, int, int)>();
        }

        public ShapeGrid(int width, int height, bool[] active, int kinds, int refill, int seed)
        {
            Width = width; Height = height; Kinds = Math.Max(3, kinds);
            Active = (bool[])active.Clone();
            Kind = new int[width * height];
            RefillLeft = Math.Max(0, refill);
            _rng = new Random(seed);
            Fill();
        }

        public int Index(int x, int y) => y * Width + x;
        public bool In(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
        public bool Has(int i) => Active[i] && Kind[i] != Empty;

        public int Count { get { int n = 0; for (int i = 0; i < Kind.Length; i++) if (Has(i)) n++; return n; } }
        public bool Cleared => Count == 0;
        public bool Locked => !HasMove();

        /// <summary>Başlangıç: eşleşmesiz dolgu, en az bir hamle (yoksa yeniden).</summary>
        private void Fill()
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                    {
                        int i = Index(x, y);
                        if (!Active[i]) { Kind[i] = Empty; continue; }
                        int k, guard = 0;
                        do k = _rng.Next(Kinds);
                        while (guard++ < 20 && MakesRun(x, y, k));
                        Kind[i] = k;
                    }
                if (FindMatches().Count == 0 && HasMove()) return;
            }
        }

        private bool MakesRun(int x, int y, int k) =>
            (x >= 2 && At(x - 1, y) == k && At(x - 2, y) == k) || (y >= 2 && At(x, y - 1) == k && At(x, y - 2) == k);

        private int At(int x, int y) => In(x, y) && Active[Index(x, y)] ? Kind[Index(x, y)] : Empty;

        /// <summary>Satır ve sütunlardaki 3+ aynı şekil (birleşik küme).</summary>
        public HashSet<int> FindMatches()
        {
            var hit = new HashSet<int>();
            for (int y = 0; y < Height; y++)
            {
                int run = 1;
                for (int x = 1; x <= Width; x++)
                {
                    int k = x < Width ? At(x, y) : Empty, p = At(x - 1, y);
                    if (k != Empty && k == p) run++;
                    else
                    {
                        if (p != Empty && run >= 3) for (int r = 1; r <= run; r++) hit.Add(Index(x - r, y));
                        run = 1;
                    }
                }
            }
            for (int x = 0; x < Width; x++)
            {
                int run = 1;
                for (int y = 1; y <= Height; y++)
                {
                    int k = y < Height ? At(x, y) : Empty, p = At(x, y - 1);
                    if (k != Empty && k == p) run++;
                    else
                    {
                        if (p != Empty && run >= 3) for (int r = 1; r <= run; r++) hit.Add(Index(x, y - r));
                        run = 1;
                    }
                }
            }
            return hit;
        }

        public bool Adjacent(int a, int b)
        {
            int ax = a % Width, ay = a / Width, bx = b % Width, by = b / Width;
            return Math.Abs(ax - bx) + Math.Abs(ay - by) == 1;
        }

        /// <summary>Yer değiştirme eşleşme doğurur mu (durum değişmez).</summary>
        public bool CanSwap(int a, int b)
        {
            if (a < 0 || b < 0 || a >= Kind.Length || b >= Kind.Length || !Has(a) || !Has(b) || !Adjacent(a, b)) return false;
            if (Kind[a] == Kind[b]) return false;
            Swap(a, b);
            bool ok = FindMatches().Count > 0;
            Swap(a, b);
            return ok;
        }

        private void Swap(int a, int b) { int t = Kind[a]; Kind[a] = Kind[b]; Kind[b] = t; }

        public bool HasMove()
        {
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int i = Index(x, y);
                    if (x + 1 < Width && CanSwap(i, Index(x + 1, y))) return true;
                    if (y + 1 < Height && CanSwap(i, Index(x, y + 1))) return true;
                }
            return false;
        }

        /// <summary>Geçerli yer değiştirme: uygular ve zincirleme dalgaları döndürür. Geçersizse null (durum değişmez).</summary>
        public List<Step> TrySwap(int a, int b)
        {
            if (!CanSwap(a, b)) return null;
            Swap(a, b);
            var steps = new List<Step>();
            for (int guard = 0; guard < 50; guard++)
            {
                var m = FindMatches();
                if (m.Count == 0) break;
                var s = new Step();
                foreach (var i in m) { s.Cleared.Add(i); Kind[i] = Empty; }
                Gravity(s);
                steps.Add(s);
            }
            return steps;
        }

        /// <summary>Sütunda aşağı düşme ve üstten (sayaç izin verdiğince) yeni şekil.</summary>
        private void Gravity(Step s)
        {
            for (int x = 0; x < Width; x++)
            {
                int write = Height - 1;
                for (int y = Height - 1; y >= 0; y--)
                {
                    int i = Index(x, y);
                    if (!Active[i]) continue;
                    if (Kind[i] == Empty) continue;
                    while (write >= 0 && !Active[Index(x, write)]) write--;
                    int t = Index(x, write);
                    if (t != i) { Kind[t] = Kind[i]; Kind[i] = Empty; s.Falls.Add((i, t)); }
                    write--;
                }
                int drop = 0;
                for (int y = write; y >= 0; y--)
                {
                    int i = Index(x, y);
                    if (!Active[i]) continue;
                    if (RefillLeft <= 0) { Kind[i] = Empty; continue; }
                    RefillLeft--;
                    Kind[i] = _rng.Next(Kinds);
                    s.Spawns.Add((i, Kind[i], ++drop));
                }
            }
        }
    }
}
