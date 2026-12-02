using System;
using System.Collections.Generic;

namespace KatKat.Core.Fluid
{
    /// <summary>Sıvı simülasyonu ayarları (profil; Unity tarafında FluidSimulationProfile varlığından doldurulur).</summary>
    public sealed class FluidSimSettings
    {
        /// <summary>Hücre başına olağan en çok kütle.</summary>
        public float MaxMass = 1f;
        /// <summary>Alttaki hücrenin üstündekinden ne kadar fazla tutabileceği (basınç sıkışması; seviyelerin dengelenmesi bundan).</summary>
        public float MaxCompress = 0.02f;
        /// <summary>Bunun altındaki kütle boş sayılır (aktif bölge).</summary>
        public float MinMass = 0.0005f;
        /// <summary>Bunun altındaki akış yumuşatılmaz (küçük akışlar sönmesin).</summary>
        public float MinFlow = 0.005f;
        /// <summary>Bir adımda bir yüzden geçebilecek en çok kütle (hız sınırı).</summary>
        public float MaxFlow = 1f;
        /// <summary>Aşağı akış oranı (1 = durağan dağılıma kadar).</summary>
        public float DownRate = 1f;
        /// <summary>Yatay akış oranı (komşu farkının payı; 0,25 klasik). Küçük = kontrollü yayılma.</summary>
        public float SideRate = 0.25f;
        /// <summary>Basınçla yukarı akış oranı.</summary>
        public float UpRate = 1f;
        /// <summary>Akış yumuşatma (sayısal salınımı azaltır; 0,5 klasik).</summary>
        public float FlowSmoothing = 0.5f;
        /// <summary>Hız alanının zaman yumuşatması (0–1; büyük = çabuk tepki).</summary>
        public float VelocityResponse = 0.35f;
        /// <summary>Yatay akışta yapışkanlık (0–1): yatay akışı azaltır.</summary>
        public float Viscosity = 0.1f;
        /// <summary>Hidrostatik dengeleme (0–1, adım başına): altı dolu/katı kesintisiz su sıralarında kütle ortalamaya çekilir; geniş alanlarda
        /// yüzey hızla düzleşir (basıncın yatay etkisi; yalnız yatay yayılma difüzyonu çok yavaş).</summary>
        public float LevelRate = 0.5f;
        /// <summary>Birleşik kaplar: bağlı su kütlesinde en yüksek yüzeyden en alçağa adım başına (yüzey hücresi başına) taşınan kütle.</summary>
        public float EqualizeRate = 0f; // 2026-12-01: varsayılan kapalı (uzaktan aktarma "boyama" gibi görünüyordu)
        /// <summary>Serbest düşüş başlangıç hızı (adım başına taşınan kütle payı) ve ivmesi (adım başına artış): su açıklıktan önce yavaş süzülür, sonra hızlanır.</summary>
        public float FallStart = 0.15f, FallAccel = 0.015f;
        /// <summary>Yerel yüzey dengeleme yinelemesi (yalnız komşular arası; uzaktan aktarma yok).</summary>
        public int LevelIterations = 2;
    }

    /// <summary>
    /// 2026-12-01 tank prototipi (kullanıcı belgesi "Premium Realistic Water Physics": "Sub-Grid Fluid Simulation … kütle korunumlu
    /// Cellular Automata"). Taş ızgarasından bağımsız, daha ince bir ızgarada kütle korunumlu hücresel akışkan (W. Jgallant / T.
    /// Forsyth tipi sıkıştırılabilir su): önce aşağı (durağan dağılıma kadar), sonra yatay komşu farkı, en son basınçla yukarı.
    /// Hesaplar eski tampondan okunur, yeni tampona yazılır (çift tampon); tarama yönü ve sağ/sol önceliği her adımda değişir
    /// (yönsel eğilim yok); her akış kaynağın kalan kütlesiyle sınırlıdır (negatif kütle yok). Yalnız kütlenin bulunduğu kutu
    /// (aktif bölge) taranır. Unity'siz; tools/CoreTests kütle korunumunu sınar.
    /// Satır 0 en üst (y aşağı artar).
    /// </summary>
    public sealed class FluidSimulation
    {
        public readonly int Width, Height;
        public readonly float[] Mass;
        private readonly float[] _next;
        /// <summary>1 = katı engel.</summary>
        public readonly byte[] Solid;
        /// <summary>1 = tahliye hücresi (kütle her adımda çıkarılır, <see cref="Drained"/>'e yazılır).</summary>
        public readonly byte[] Drain;
        /// <summary>Hız alanı (hücre/adım; Vx sağa +, Vy aşağı +), akışlardan üretilir ve zamanla yumuşatılır.</summary>
        public readonly float[] Vx, Vy;
        /// <summary>Serbest düşüş hızı (0–1, adım başına aşağı taşınan pay); kütleyle birlikte taşınır, oturunca sıfırlanır.</summary>
        public readonly float[] Fall;
        private readonly float[] _mom;
        private readonly float[] _fx, _fy;
        public FluidSimSettings Settings;

        /// <summary>Tahliyeden çıkan toplam kütle.</summary>
        public double Drained;
        /// <summary>Son adımda taranan hücre sayısı (aktif bölge).</summary>
        public int ActiveCells { get; private set; }
        /// <summary>Aktif bölge (kütlenin bulunduğu kutu; boşsa x1 &lt; x0).</summary>
        public void ActiveBox(out int x0, out int y0, out int x1, out int y1) { x0 = _x0; y0 = _y0; x1 = _x1; y1 = _y1; }
        private int _x0, _y0, _x1 = -1, _y1 = -1;
        private int _step;

        public FluidSimulation(int width, int height, FluidSimSettings settings = null)
        {
            Width = width; Height = height;
            int n = width * height;
            Mass = new float[n]; _next = new float[n]; Solid = new byte[n]; Drain = new byte[n];
            Vx = new float[n]; Vy = new float[n]; _fx = new float[n]; _fy = new float[n];
            Fall = new float[n]; _mom = new float[n];
            Settings = settings ?? new FluidSimSettings();
        }

        public int Index(int x, int y) => y * Width + x;
        public bool Open(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && Solid[y * Width + x] == 0;

        /// <summary>Izgaradaki toplam kütle.</summary>
        public double TotalMass()
        {
            double s = 0;
            for (int i = 0; i < Mass.Length; i++) s += Mass[i];
            return s;
        }

        /// <summary>Hücreye kütle ekler (kapasiteye kadar); kabul edilen miktarı döndürür.</summary>
        public float Inject(int x, int y, float amount)
        {
            if (!Open(x, y) || amount <= 0f) return 0f;
            int i = Index(x, y);
            float room = Settings.MaxMass + Settings.MaxCompress - Mass[i];
            float a = Math.Max(0f, Math.Min(room, amount));
            Mass[i] += a;
            Touch(x, y);
            return a;
        }

        private void Touch(int x, int y)
        {
            if (_x1 < _x0) { _x0 = _x1 = x; _y0 = _y1 = y; return; }
            if (x < _x0) _x0 = x; if (x > _x1) _x1 = x;
            if (y < _y0) _y0 = y; if (y > _y1) _y1 = y;
        }

        /// <summary>
        /// Engel haritası değişti: yeni katı olan hücrelerdeki su en yakın açık hücrelere (genişlik öncelikli, önce yukarı ve yanlar)
        /// itilir; kütle korunur. Yerleştirilemeyen kütle döner (çağıran kaynağa geri koyar).
        /// </summary>
        public float ApplySolid(byte[] newSolid)
        {
            float lost = 0f;
            var displaced = new List<int>();
            for (int i = 0; i < Solid.Length; i++)
            {
                bool was = Solid[i] != 0, now = newSolid[i] != 0;
                Solid[i] = newSolid[i];
                if (!was && now && Mass[i] > 0f) displaced.Add(i);
                if (was && !now) Touch(i % Width, i / Width);
            }
            foreach (int i in displaced)
            {
                float m = Mass[i];
                Mass[i] = 0f; Vx[i] = Vy[i] = 0f;
                m = Spread(i, m);
                lost += m;
            }
            return lost;
        }

        private readonly Queue<int> _q = new Queue<int>();
        private readonly HashSet<int> _seen = new HashSet<int>();

        private float Spread(int from, float m)
        {
            _q.Clear(); _seen.Clear();
            _q.Enqueue(from); _seen.Add(from);
            float cap = Settings.MaxMass + Settings.MaxCompress;
            int guard = 0;
            while (_q.Count > 0 && m > 1e-6f && guard++ < 4096)
            {
                int c = _q.Dequeue();
                int cx = c % Width, cy = c / Width;
                if (Solid[c] == 0)
                {
                    float room = cap - Mass[c];
                    if (room > 0f) { float a = Math.Min(room, m); Mass[c] += a; m -= a; Touch(cx, cy); }
                }
                // Önce yukarı (su yükselir), sonra yanlar, en son aşağı.
                Enq(cx, cy - 1); Enq(cx - 1, cy); Enq(cx + 1, cy); Enq(cx, cy + 1);
            }
            return m;

            void Enq(int x, int y)
            {
                if (x < 0 || y < 0 || x >= Width || y >= Height) return;
                int k = y * Width + x;
                if (Solid[k] != 0 || !_seen.Add(k)) return;
                _q.Enqueue(k);
            }
        }

        /// <summary>Bir sabit adım.</summary>
        public void Step()
        {
            var S = Settings;
            if (_x1 < _x0) { ActiveCells = 0; return; }
            int x0 = Math.Max(0, _x0 - 1), x1 = Math.Min(Width - 1, _x1 + 1), y0 = Math.Max(0, _y0 - 1), y1 = Math.Min(Height - 1, _y1 + 1);
            for (int y = y0; y <= y1; y++)
            {
                int r = y * Width;
                Array.Copy(Mass, r + x0, _next, r + x0, x1 - x0 + 1);
                Array.Clear(_fx, r + x0, x1 - x0 + 1);
                Array.Clear(_fy, r + x0, x1 - x0 + 1);
                Array.Clear(_mom, r + x0, x1 - x0 + 1);
            }
            bool leftFirst = (_step & 1) == 0;
            _step++;
            float maxM = S.MaxMass, comp = S.MaxCompress;
            ActiveCells = (x1 - x0 + 1) * (y1 - y0 + 1);
            for (int y = y1; y >= y0; y--) // alttan yukarı: düşen su aynı adımda iki kez taşınmaz (okuma eski tampondan)
            {
                for (int k = 0; k <= x1 - x0; k++)
                {
                    int x = leftFirst ? x0 + k : x1 - k;
                    int i = y * Width + x;
                    if (Solid[i] != 0) continue;
                    float m = Mass[i];
                    if (m <= 0f) continue;
                    float remaining = m;
                    // Aşağı. Serbest düşüşte (altı boşa yakın) yumuşatma ve yatay yayılma yok: su bütün düşer, yanlara açılmaz.
                    bool freeFall = false;
                    if (y + 1 < Height && Solid[i + Width] == 0)
                    {
                        int b = i + Width;
                        // Alttaki de düşüyorsa (altı açık ve dolu değil) sütun bütün akar; merdiven gibi dolu-boş sıralanmaz.
                        int bb = b + Width;
                        bool belowFalls = y + 2 < Height && Solid[bb] == 0 && Mass[bb] < maxM * 0.9f;
                        freeFall = Mass[b] < maxM * 0.5f || belowFalls;
                        // Serbest düşüşte yerçekimi ivmesi: hücrenin düşüş hızı (taşınan pay) adım adım artar; açıklıktan önce süzülür, sonra hızlanır.
                        float v = freeFall ? Math.Min(1f, Math.Max(S.FallStart, Fall[i] + S.FallAccel)) : 0f;
                        float f = freeFall ? remaining * v * S.DownRate : (Stable(remaining + Mass[b], maxM, comp) - Mass[b]) * S.DownRate;
                        if (f > S.MinFlow && !freeFall) f *= S.FlowSmoothing;
                        f = Clamp(f, 0f, Math.Min(S.MaxFlow, remaining));
                        if (f > 0f) { _next[i] -= f; _next[b] += f; remaining -= f; _fy[i] += f; }
                        if (freeFall) { _mom[b] += f * v; _mom[i] += remaining * v; }
                    }
                    if (remaining <= 0f) continue;
                    if (freeFall) continue;
                    // Yatay (sıra her adımda değişir).
                    float side = S.SideRate * (1f - S.Viscosity);
                    for (int s = 0; s < 2 && remaining > 0f; s++)
                    {
                        bool left = (s == 0) == leftFirst;
                        int nx = left ? x - 1 : x + 1;
                        if (nx < 0 || nx >= Width) continue;
                        int j = y * Width + nx;
                        if (Solid[j] != 0) continue;
                        float f = (m - Mass[j]) * side;
                        if (f > S.MinFlow) f *= S.FlowSmoothing;
                        f = Clamp(f, 0f, Math.Min(S.MaxFlow, remaining));
                        if (f > 0f) { _next[i] -= f; _next[j] += f; remaining -= f; _fx[i] += left ? -f : f; }
                    }
                    if (remaining <= 0f) continue;
                    // Basınçla yukarı.
                    if (y - 1 >= 0 && Solid[i - Width] == 0)
                    {
                        int u = i - Width;
                        float f = (remaining - Stable(remaining + Mass[u], maxM, comp)) * S.UpRate;
                        if (f > S.MinFlow) f *= S.FlowSmoothing;
                        f = Clamp(f, 0f, Math.Min(S.MaxFlow, remaining));
                        if (f > 0f) { _next[i] -= f; _next[u] += f; remaining -= f; _fy[i] -= f; }
                    }
                }
            }
            // Uygula, tahliye et, hız alanını güncelle, aktif kutuyu yeniden bul.
            int nx0 = int.MaxValue, ny0 = int.MaxValue, nx1 = -1, ny1 = -1;
            float vr = S.VelocityResponse;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = y * Width + x;
                float m = _next[i];
                if (m < 0f) m = 0f;
                if (Drain[i] != 0 && m > 0f) { Drained += m; m = 0f; }
                Mass[i] = m;
                Fall[i] = m > 1e-5f ? Math.Min(1f, _mom[i] / m) : 0f;
                Vx[i] += (_fx[i] - Vx[i]) * vr;
                Vy[i] += (_fy[i] - Vy[i]) * vr;
            }
            Level(x0, x1, y0, y1);
            if ((_step & 1) == 0) Equalize(x0, x1, y0, y1);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if (Mass[y * Width + x] > S.MinMass) { if (x < nx0) nx0 = x; if (x > nx1) nx1 = x; if (y < ny0) ny0 = y; if (y > ny1) ny1 = y; }
            if (nx1 < 0) { _x0 = 0; _x1 = -1; _y0 = 0; _y1 = -1; }
            else { _x0 = nx0; _x1 = nx1; _y0 = ny0; _y1 = ny1; }
        }

        private int[] _stamp;
        private int _stampId;
        private readonly List<int> _comp = new List<int>(), _hi = new List<int>(), _lo = new List<int>();
        private readonly Stack<int> _st = new Stack<int>();

        /// <summary>
        /// Birleşik kaplar (hidrostatik denge): dolu hücrelerin bağlı her kütlesinde serbest yüzeyler (üstü dolu olmayan dolu hücreler)
        /// bulunur; en yüksek ve en alçak yüzey arasında iki sıradan fazla fark varsa en yüksekteki hücrelerden kütle alınıp en alçaktakilerin
        /// üstüne konur (sınırlı hızla; korunumlu). Basıncın hücre hücre çok yavaş yayılmasının yerine.
        /// </summary>
        private void Equalize(int x0, int x1, int y0, int y1)
        {
            float rate = Settings.EqualizeRate;
            if (rate <= 0f) return;
            int n = Width * Height;
            if (_stamp == null || _stamp.Length != n) _stamp = new int[n];
            _stampId++;
            float full = Settings.MaxMass * 0.9f;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int s = y * Width + x;
                if (_stamp[s] == _stampId || Solid[s] != 0 || Mass[s] < full) continue;
                _comp.Clear(); _st.Clear();
                _st.Push(s); _stamp[s] = _stampId;
                int top = int.MaxValue, bottom = -1;
                while (_st.Count > 0)
                {
                    int c = _st.Pop();
                    _comp.Add(c);
                    int cx = c % Width, cy = c / Width;
                    // Yüzey: üstü açık ve dolu değil.
                    if (cy > 0 && Solid[c - Width] == 0 && Mass[c - Width] < full) { if (cy < top) top = cy; if (cy > bottom) bottom = cy; }
                    Visit(cx - 1, cy); Visit(cx + 1, cy); Visit(cx, cy - 1); Visit(cx, cy + 1);
                }
                if (bottom < 0 || bottom - top < 2) continue;
                _hi.Clear(); _lo.Clear();
                foreach (int c in _comp)
                {
                    int cy = c / Width;
                    if (cy <= 0 || Solid[c - Width] != 0 || Mass[c - Width] >= full) continue;
                    if (cy == top) _hi.Add(c); else if (cy == bottom) _lo.Add(c);
                }
                int pairs = Math.Min(_hi.Count, _lo.Count);
                for (int k = 0; k < pairs; k++)
                {
                    int src = _hi[k], dst = _lo[k] - Width; // en yüksek yüzey hücresinden → en alçak yüzeyin üstüne
                    float a = Math.Min(rate, Mass[src]);
                    float room = Settings.MaxMass - Mass[dst];
                    a = Math.Min(a, Math.Max(0f, room));
                    if (a <= 0f) continue;
                    Mass[src] -= a; Mass[dst] += a;
                }
            }

            void Visit(int vx, int vy)
            {
                if (vx < x0 || vx > x1 || vy < y0 || vy > y1) return;
                int v = vy * Width + vx;
                if (_stamp[v] == _stampId || Solid[v] != 0 || Mass[v] < full) return;
                _stamp[v] = _stampId;
                _st.Push(v);
            }
        }

        /// <summary>Desteklenen (altı katı ya da dolu) kesintisiz açık sıralarda kütle ortalamaya çekilir (korunumlu).</summary>
        private void Level(int x0, int x1, int y0, int y1)
        {
            float k = Settings.LevelRate * 0.5f;
            if (k <= 0f) return;
            float full = Settings.MaxMass * 0.9f;
            // Yalnız komşu iki desteklenen hücre arasında (yerel; uzaktan aktarma yok), yön her yinelemede değişir.
            for (int it = 0; it < Math.Max(1, Settings.LevelIterations); it++)
            {
                bool ltr = ((it + _step) & 1) == 0;
                for (int y = y0; y <= y1; y++)
                for (int s = 0; s < x1 - x0; s++)
                {
                    int x = ltr ? x0 + s : x1 - 1 - s;
                    int i = y * Width + x, j = i + 1;
                    if (Solid[i] != 0 || Solid[j] != 0) continue;
                    if (!Supported(x, y) || !Supported(x + 1, y)) continue;
                    float d = (Mass[i] - Mass[j]) * k;
                    if (d > 0f) d = Math.Min(d, Mass[i]); else d = Math.Max(d, -Mass[j]);
                    Mass[i] -= d; Mass[j] += d;
                }
            }

            bool Supported(int cx, int cy) => cy + 1 >= Height || Solid[(cy + 1) * Width + cx] != 0 || Mass[(cy + 1) * Width + cx] >= full;
        }

        private static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;

        /// <summary>İki üst üste hücrenin toplamı için alttaki hücrenin durağan kütlesi (sıkıştırılabilir su).</summary>
        private static float Stable(float total, float maxM, float comp)
        {
            if (total <= maxM) return maxM;
            if (total < 2f * maxM + comp) return (maxM * maxM + total * comp) / (maxM + comp);
            return (total + comp) / 2f;
        }
    }
}
