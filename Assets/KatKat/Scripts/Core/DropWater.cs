using System;

namespace KatKat.Core
{
    /// <summary>2026-12-05 (kullanıcı: "su gibi çakıl, kum ve lav yapacağız"): musluktan gelen malzeme.</summary>
    public enum DropFlowKind { Water, Sand, Gravel, Lava, Snow }

    /// <summary>
    /// 2026-12-05 blok indirme suyu (kullanıcı: "taşlar dizildikten sonra yukarıda blokların geldiği yerden tahtamıza su dolacak. İlk
    /// dolmaya başlaması ise taşların patlatılmaya başlaması … Boşalan alanlar su dolacak. Bitişik taşların arasına su girmeyecek. Ve
    /// görevimiz taşları patlatarak alt taraftan suyu tahliye etmek"; "Tahliye önerin gibi olacak / Kayıp olmayacak su tepeye ulaşınca
    /// akma o an duracak"; "hücre hücre dolum yapıyor … hücre sınırı olmayacak doğal geçişler olacak fizik kurallarına göre akacak boş
    /// bulduğu yere").
    /// <para>Su, her hücreyi <see cref="R"/>×<see cref="R"/> parçaya bölen ince ağda akar (hücre sınırı yok; yüzey hücre içinde de
    /// eğimlenir, yana yayılarak düzleşir). Parça başına 0–1 su; bir hücrenin suyu parçalarının ortalamasıdır (hücre birimi). Adım:
    /// taş gelen parçanın suyu yukarı itilir (yer yoksa tanka döner, kayıp yok), tanktan en üst parça sırasının boşlarına akış (yer
    /// yoksa durur), aşağı düşüş, yanlara eşitlenme (altı dolu/kapalı olan su yayılır), en alt sıradaki açık parçalardan tahliye.</para>
    /// </summary>
    public sealed class DropWater
    {
        /// <summary>Hücre başına parça sayısı (her eksende).</summary>
        public const int R = 4;
        public readonly int W, H, FW, FH;
        /// <summary>Hücre suyu (0–1, parçaların ortalaması), dizin y * W + x (y = 0 üst sıra).</summary>
        public readonly float[] Cell;
        /// <summary>İnce ağ suyu (0–1), dizin fy * FW + fx (fy = 0 en üst).</summary>
        public readonly float[] Fine;
        /// <summary>Son adımda sütuna üstten dökülen / alttan tahliye olan su hızı (hücre birimi/sn; görsel için).</summary>
        public readonly float[] PourCol, DrainCol;
        public float Tank, Drained, Goal;
        /// <summary>2026-12-05 (kullanıcı: "biz suyu gidere ulaştırana kadar tankta hep su olacak ve devamlı su basacak tahtaya"):
        /// açıkken tank, su gidere ilk ulaşana dek <see cref="TankCap"/>'te dolu tutulur. Ulaşınca (<see cref="Reached"/>) besleme kesilir,
        /// görev o andaki tüm su (tahliye edilen + tahta + tank) olur: kalan suyun hepsi tahliye edilir.</summary>
        public bool Endless;
        public float TankCap;
        /// <summary>Su gidere ulaştı mı (ilk tahliye).</summary>
        public bool Reached { get; private set; }
        /// <summary>Akış başladı mı (ilk patlamada).</summary>
        public bool Started;
        /// <summary>Son adımda kayda değer su hareketi oldu mu (dökülme, düşme, yayılma ya da tahliye).</summary>
        public bool Moving { get; private set; }

        /// <summary>Hızlar hücre biriminde: dökülme ve sütun başına tahliye (birim/sn), düşme ve yayılma katsayıları.</summary>
        public float InflowRate = 1.8f, DrainRate = 2.6f, FallRate = 9f, SpreadRate = 7f;

        /// <summary>Akışın tahtada bıraktığı malzeme çarpanı (kar: yağış hızlı, birikim yavaş). Tanktan da bu kadar düşer.</summary>
        public float Deposit = 1f;
        /// <summary>2026-12-05 (kullanıcı: "yukarıdan gelmiyor da direkt alanlar boyanıyor gibi"): düşüş hızı (hücre/sn). Düşen malzeme
        /// parça parça bölünmeden bütün halde iner (ince ağda her geçişte bir sıra, tam miktar); dökülen malzeme de musluk akıntısının ucu
        /// yere değince, yüzeye bırakılır (üst sıraya değil).</summary>
        public float FallSpeed = 12f;
        /// <summary>Musluk akıntısının ucunun indiği derinlik (ince sıra; çizim için). Akış başlayınca FallSpeed ile iner.</summary>
        public float PourHead { get; private set; }
        /// <summary>Akıntının yere değdiği ince sıra (son adım; -1 dökülme yok).</summary>
        public int PourLand { get; private set; } = -1;
        private float _fallAcc, _slideAcc;
        /// <summary>Malzeme. Kum (2026-12-05, kullanıcı onayı: "evet başlayalım"): su gibi yayılıp düzleşmez, düştüğü yerde eğimli tepe
        /// olur; yanı boşalınca tepe kayarak iner (<see cref="Granular"/>), gidere sudan yavaş akar.</summary>
        public DropFlowKind Kind { get; private set; }
        /// <summary>Taneli malzeme (kum, çakıl): yanlara eşitlenmez, yalnız yandaki sütun en az <see cref="SlideDrop"/> parça daha alçaksa
        /// çapraz aşağı kayar (kum 1 → 45° eğim).</summary>
        public bool Granular;
        public int SlideDrop = 1;
        public float SlideRate = 6f;
        /// <summary>
        /// 2026-12-07 (kullanıcı: "akan şeyler telefona verilen eğime göre konumlansın"): yerçekiminin ekrandaki yan bileşeni; yüzeyin
        /// ekrandaki eğimi (ince ağda parça/parça, + sağ taraf aşağıda: malzeme sağda toplanır, yüzey sağda yükselir). 0: düz.
        /// Sıvı (su, lav) eşitlenirken komşu parçalar arasında bu kadar fark kalana dek yokuş aşağı akar; taneli malzeme yokuş yukarı
        /// zor, yokuş aşağı kolay kayar.
        /// </summary>
        public float Tilt;

        /// <summary>
        /// 2026-12-08 (kullanıcı: "o eğimi en tepeden değil oval şekilde kırılma olmadan biraz aşağılardan yap"): musluk akıntısının
        /// ağızdan <paramref name="d"/> ince sıra aşağıdaki yana kayması (Tilt başına, ince parça). Önce <see cref="PourStraight"/> dik
        /// iner, sonra <see cref="PourBendLen"/> boyunca parabolle yumuşakça döner (eğimi sürekli, kırılmasız), ardından Tilt eğiminde düz.
        /// </summary>
        public static float PourBend(float d)
        {
            float t = d - PourStraight;
            if (t <= 0f) return 0f;
            return t < PourBendLen ? t * t / (2f * PourBendLen) : t - 0.5f * PourBendLen;
        }
        public const float PourStraight = 1.5f * R, PourBendLen = 2.5f * R;
        private bool _flip;
        /// <summary>Lav: dolu (≥ yarım) hücre bu kadar saniye kıpırdamazsa soğur (0: soğuma yok).</summary>
        public float CoolTime;
        /// <summary>Son adımda soğuyan hücreler (dizin y * W + x); oyun kara taşa çevirir. Lavı tahtadan silinir.</summary>
        public readonly System.Collections.Generic.List<int> NewRocks = new System.Collections.Generic.List<int>();
        /// <summary>Kara taş hücreleri (çizim için; oyun yönetir).</summary>
        public bool[] Rock;
        /// <summary>Hücrenin kıpırdamadan geçen süresi (sn; çizimde soğuma koyulaşması için) ve son hücre değeri.</summary>
        public float[] Still;
        private float[] _prevCell;
        private float _clump;

        /// <summary>Malzemeye göre hızlar ve davranış.</summary>
        public void Configure(DropFlowKind kind)
        {
            Kind = kind;
            Granular = kind == DropFlowKind.Sand || kind == DropFlowKind.Gravel || kind == DropFlowKind.Snow;
            if (kind == DropFlowKind.Water) FallSpeed = 12f;
            if (kind == DropFlowKind.Sand) { InflowRate = 1.6f; DrainRate = 1.7f; FallRate = 7f; SlideDrop = 1; SlideRate = 6f; FallSpeed = 9f; }
            // Çakıl (2026-12-05, onaylı tasarım: "iri taneler halinde, kumdan daha dik yığılır; çok az kayar; gidere topaklar halinde
            // düşer"): yandaki sütun en az 2 parça alçaksa kayar (~63° eğim), yavaş kayar, tahliye darbeli.
            if (kind == DropFlowKind.Gravel) { InflowRate = 1.4f; DrainRate = 1.5f; FallRate = 7f; SlideDrop = 2; SlideRate = 2.5f; FallSpeed = 10f; }
            // Lav (2026-12-05, onaylı tasarım: "ağır ve yavaş akar"): yavaş düşer, yavaş yayılır. Soğuma kaldırıldı (kullanıcı: "lavların
            // donması olmasın"; CoolTime 0).
            // Kar (2026-12-05, kullanıcı: "Su bölümündeki mekanizma olacak. ve suyun aktığı ağız kar püskürtecek. devamlı olarak püskürtecek
            // ve taşların üzerine düşecek kar. Alttan yukarı doğru dolacak. belli süre geçince kar buz olmaya başlayacak"): hafif toz gibi
            // yavaş süzülür, kum gibi yığılır, gider yok; ağızdan geniş bir yelpazeyle püskürür. Dolu (≥ yarım) kar hücresi CoolTime
            // (donma süresi) boyunca karlı kalırsa buza döner (NewRocks; buzu oyun kurar).
            // Sonra (kullanıcı: "hayır kar boşluğa değil direkt taşların üst yüzeyine yağacak"): kar ince ağa girmez; tank ve püskürtme
            // bayrağı burada, taşların üstündeki kar örtüsünü oyun yönetir (GameController.DropSnowCaps).
            if (kind == DropFlowKind.Snow) { InflowRate = 0.7f; DrainRate = 0f; FallRate = 4f; SlideDrop = 1; SlideRate = 5f; FallSpeed = 3.2f; CoolTime = 0f; }
            if (kind == DropFlowKind.Lava) { InflowRate = 1.3f; DrainRate = 1.6f; FallRate = 3.5f; SpreadRate = 3.4f; CoolTime = 0f; FallSpeed = 5f; }
        }
        private const float Eps = 1e-4f;
        private const float Unit = 1f / (R * R);
        private readonly float[] _delta;
        private readonly bool[] _fo;
        /// <summary>Son adımda suya açık hücreler (dizin y * W + x).</summary>
        public readonly bool[] Open;

        public DropWater(int width, int height, float goal, float tank)
        {
            W = width; H = height;
            FW = width * R; FH = height * R;
            Cell = new float[width * height];
            Fine = new float[FW * FH];
            _delta = new float[FW * FH];
            _fo = new bool[FW * FH];
            Open = new bool[width * height];
            PourCol = new float[width];
            Rock = new bool[width * height];
            Still = new float[width * height];
            _prevCell = new float[width * height];
            DrainCol = new float[width];
            Goal = goal;
            Tank = tank;
            TankCap = tank;
        }

        public float this[int x, int y] => Cell[y * W + x];
        /// <summary>Son adımda alttan tahliye oldu mu.</summary>
        public bool Draining { get { foreach (var d in DrainCol) if (d > 0f) return true; return false; } }
        /// <summary>Görev bitti mi: tahliye edilen, hedefin <see cref="DoneSlack"/> yakınında (düz yüzeyde kalan ince su artığı
        /// görevi bitmez kılmasın).</summary>
        /// 2026-12-06 (kullanıcı: "bazen çok az su biryerlerde kaldığında bölüm tamamlanmıyor o nedenle su kum çakıl lavın %80 i
        /// boşaldığında başarılı olsun"): hedef toplamın <see cref="DoneShare"/> kadarı.
        public bool Done => (!Endless || Reached) && Drained >= Need - DoneSlack;
        public const float DoneSlack = 0.2f;
        /// <summary>Görevin tamamlandığı boşaltma oranı.</summary>
        public const float DoneShare = 0.8f;
        /// <summary>Görev için boşaltılması gereken miktar (hücre birimi).</summary>
        public float Need => Goal * DoneShare;
        /// <summary>Kalan görev (yukarı yuvarlanmış birim).</summary>
        public int GoalLeft => Math.Max(0, (int)Math.Ceiling(Need - Drained - DoneSlack));
        /// <summary>Tahtadaki toplam su (hücre birimi).</summary>
        public float OnBoard { get { float t = 0f; foreach (var w in Fine) t += w; return t * Unit; } }

        /// <summary>Bir adım; <paramref name="open"/> (x, y): suya açık hücre (etkin, taşsız, düşen taş yok).</summary>
        /// <summary>2026-12-07 (kullanıcı: "Çakıl kum lav bunlar tahtada yığıldığında tepeden yanlara akış gerçek parçalarla olsun"): son
        /// adımda yığından yana kayan malzeme (ince ağ: (X,Y) → (Nx, Ny), miktar M); çizim yuvarlanan tane olarak gösterir.</summary>
        public struct Slide { public int X, Y, Nx, Ny; public float M; }
        public readonly System.Collections.Generic.List<Slide> Slides = new System.Collections.Generic.List<Slide>();

        public void Step(float dt, Func<int, int, bool> open)
        {
            Slides.Clear();
            Array.Clear(PourCol, 0, W);
            Array.Clear(DrainCol, 0, W);
            if (dt <= 0f) { Moving = false; return; }
            float moved = 0f;
            var f = Fine;
            var o = _fo;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    bool op = Open[y * W + x] = open(x, y);
                    for (int sy = 0; sy < R; sy++)
                        for (int sx = 0; sx < R; sx++) o[(y * R + sy) * FW + x * R + sx] = op;
                }

            // 1) Taş gelen parçanın suyu yerinden itilir. 2026-12-06 (kullanıcı: "taşlar patlatıldığında yeniden konumlama olduğunda
            // … piksel piksel yukarı çıkıyorlar taşların arasına giriyorlar"): su taşların içinden uzağa atlamaz; önce aynı ince sırada
            // bitişik açık parçalara (yandaki havuz), sonra en çok taşın boyu kadar (iki hücre) yukarıya; sığmayan tanka döner.
            for (int y = 0; y < FH; y++)
                for (int x = 0; x < FW; x++)
                {
                    int i = y * FW + x;
                    if (o[i] || f[i] <= 0f) continue;
                    float w = f[i];
                    f[i] = 0f;
                    for (int d = 1; d <= 3 * R && w > 0f; d++)
                    {
                        bool any = false;
                        for (int sgn = -1; sgn <= 1 && w > 0f; sgn += 2)
                        {
                            int nx = x + sgn * d;
                            if (nx < 0 || nx >= FW) continue;
                            // yalnız bitişik açık parça zinciri (arada başka hücrenin kapalı parçası varsa o yön kapanır)
                            bool path = true;
                            for (int e = 1; e <= d && path; e++) path = o[y * FW + x + sgn * e] || (x + sgn * e) / R == x / R; // kendi hücresinin parçaları geçilir
                            if (!path) continue;
                            any = true;
                            int j = y * FW + nx;
                            if (!o[j]) continue;
                            float m = Math.Min(1f - f[j], w);
                            f[j] += m; w -= m;
                        }
                        if (!any) break;
                    }
                    for (int u = y - 1; u >= 0 && u >= y - 2 * R && w > 0f; u--)
                    {
                        int j = u * FW + x;
                        if (!o[j]) continue;
                        float m = Math.Min(1f - f[j], w);
                        f[j] += m; w -= m;
                    }
                    Tank += w * Unit;
                    moved += Unit;
                }

            // 2) Tanktan dökülme (2026-12-05, kullanıcının referans görseli: borunun ortasındaki vanadan tek şelale; "Su akışı en boş alana
            // kadar gitmeli"): bir hücre genişliğinde şerit; yer yoksa akış durur.
            if (Endless && !Reached && Started && Tank < TankCap) Tank = TankCap;
            if (Kind == DropFlowKind.Snow)
            {
                if (Started && Tank > Eps) PourCol[W / 2] += 1e-3f;
            }
            else if (Started && Tank > Eps)
            {
                // Sonra (kullanıcı: "vanadan su direkt aşağıya inmiyor … direkt doğru olarak aşağı inmeli"): şerit vananın tam altında
                // (ortaya en yakın, yeri olan üst parçalar); şelale dik iner, şeridin en derine düştüğü yere kadar uzar.
                // Sonra (kullanıcı: "su akışı sadece musluktan olacak"): şerit sabit, yalnız musluk ağzının altındaki bir hücre genişliği;
                // ağzın altı taşla kapalı ya da doluysa su başka yerden girmez, akış durur.
                float mid = FW * 0.5f;
                float band = Kind == DropFlowKind.Snow ? R * 1.5f : R * 0.5f;
                // 2026-12-07 (kullanıcı: "musluktan akanda eğime göre davransın"): ağız açıksa akıntı yerçekimi yönünde çapraz iner
                // (her ince sırada Tilt kadar yana); taşa, dolu parçaya ya da kenara değdiği yere dökülür.
                bool mouth = false;
                for (int x = 0; x < FW && !mouth; x++) mouth = o[x] && f[x] < 1f - Eps && Math.Abs(x + 0.5f - mid) <= band;
                if (mouth && Tilt != 0f && Kind != DropFlowKind.Snow)
                {
                    float px = mid;
                    for (int y = 0; y + 1 < FH; y++)
                    {
                        float nx = mid + Tilt * PourBend(y + 1);
                        int xi = (int)Math.Floor(nx);
                        if (xi < 0 || xi >= FW) break;
                        int j = (y + 1) * FW + xi;
                        if (!o[j] || f[j] >= 1f - Eps) break;
                        px = nx;
                    }
                    mid = Math.Max(band, Math.Min(FW - band, px));
                }
                int n = 0, land = -1;
                for (int x = 0; x < FW && mouth; x++)
                {
                    if (!o[x] || f[x] >= 1f - Eps || Math.Abs(x + 0.5f - mid) > band) continue;
                    n++;
                    land = Math.Max(land, Landing(x, o));
                }
                if (n > 0)
                {
                    // Akıntının ucu yukarıdan iner; yere değmeden tahtaya malzeme girmez.
                    PourHead = Math.Min(PourHead + FallSpeed * R * dt, FH);
                    PourLand = land;
                    if (PourHead >= land)
                    {
                        float each = Math.Min(Tank, InflowRate * Deposit * dt) / Unit / n;
                        for (int x = 0; x < FW; x++)
                        {
                            if (!o[x] || f[x] >= 1f - Eps || Math.Abs(x + 0.5f - mid) > band) continue;
                            // Yüzeye bırak: sütunun dolmamış en derin desteklenen parçasından başlayıp yukarı doğru.
                            float m = Math.Min(each * (Kind == DropFlowKind.Snow ? SprayWeight(x, mid, band) : 1f), 1f - f[x]);
                            float left = m;
                            for (int y = Landing(x, o); y >= 0 && left > 0f; y--)
                            {
                                int j = y * FW + x;
                                if (!o[j]) break;
                                float a = Math.Min(left, 1f - f[j]);
                                f[j] += a; left -= a;
                            }
                            m -= left;
                            Tank -= m * Unit; moved += m * Unit;
                            PourCol[x / R] += Math.Max(m, 1e-4f) * Unit / dt;
                        }
                    }
                    else
                        for (int x = 0; x < FW; x++)
                            if (o[x] && f[x] < 1f - Eps && Math.Abs(x + 0.5f - mid) <= band) PourCol[x / R] += 1e-3f;
                    if (Tank < Eps) Tank = 0f;
                }
                else { PourHead = 0f; PourLand = -1; }
            }
            else { PourHead = 0f; PourLand = -1; }

            // 3) Düşme: alttan üste, açık parçadan altındaki açık parçaya.
            _fallAcc = Math.Min(_fallAcc + FallSpeed * R * dt, 6f);
            for (; _fallAcc >= 1f; _fallAcc -= 1f)
                for (int y = FH - 2; y >= 0; y--)
                    for (int x = 0; x < FW; x++)
                    {
                        int i = y * FW + x, b = i + FW;
                        if (!o[i] || !o[b] || f[i] <= 0f) continue;
                        float m = Math.Min(f[i], 1f - f[b]);
                        if (m <= 0f) continue;
                        f[i] -= m; f[b] += m; moved += m * Unit;
                    }

            // 4b) Taneli kayma: oturmuş tane, yandaki sütun yeterince alçaksa çapraz aşağı kayar (yönler her adım değişir, tepe simetrik).
            if (Granular)
            {
                _slideAcc = Math.Min(_slideAcc + SlideRate * R * dt, 3f);
                for (; _slideAcc >= 1f; _slideAcc -= 1f)
                {
                _flip = !_flip;
                for (int y = FH - 1 - SlideDrop; y >= 0; y--)
                    for (int xi = 0; xi < FW; xi++)
                    {
                        int x = _flip ? xi : FW - 1 - xi;
                        int i = y * FW + x;
                        if (!o[i] || f[i] <= Eps || !Supported(i, o)) continue;
                        for (int sd = 0; sd < 2 && f[i] > Eps; sd++)
                        {
                            int dir = ((sd == 0) ^ _flip) ? -1 : 1;
                            int nx = x + dir;
                            if (nx < 0 || nx >= FW) continue;
                            int side = y * FW + nx;
                            if (!o[side] || f[side] >= 1f - Eps) continue;
                            // Eğim: yokuş aşağı daha az düşüşle, yokuş yukarı daha çok düşüşle kayar (yığın aşağı yana yaslanır).
                            int tiltSteps = (int)Math.Round(Math.Abs(Tilt) * 3f);
                            bool downhill = Tilt * dir > 0f;
                            int drop = Tilt == 0f ? SlideDrop : downhill ? Math.Max(1, SlideDrop - tiltSteps) : SlideDrop + tiltSteps;
                            if (y + drop > FH - 1) continue;
                            // Güçlü eğimde yüzeydeki tane yokuş aşağı yana da yürür (yanı destekliyse; dibe ya da duvara yığılır).
                            if (downhill && Math.Abs(Tilt) > 0.35f && (y == 0 || f[i - FW] <= Eps) && Supported(side, o))
                            {
                                float mh = Math.Min(f[i], 1f - f[side]) * Math.Min(1f, Math.Abs(Tilt));
                                if (mh > Eps)
                                {
                                    f[i] -= mh; f[side] += mh; moved += mh * Unit;
                                    Slides.Add(new Slide { X = x, Y = y, Nx = nx, Ny = y, M = mh });
                                    continue;
                                }
                            }
                            bool ok = true;
                            for (int d = 1; d <= drop && ok; d++) ok = o[(y + d) * FW + nx];
                            if (!ok || f[(y + drop) * FW + nx] >= 1f - Eps) continue;
                            int dst = (y + 1) * FW + nx;
                            float m = Math.Min(f[i], 1f - f[dst]);
                            if (m <= 0f) continue;
                            f[i] -= m; f[dst] += m; moved += m * Unit;
                            Slides.Add(new Slide { X = x, Y = y, Nx = nx, Ny = y + 1, M = m });
                        }
                    }
                }
            }

            // 4) Yayılma: altı kapalı ya da dolu olan su komşu açık parçayla seviye eşitler (eş zamanlı, ince ağda birkaç geçiş).
            float k = Math.Min(0.45f, SpreadRate * R * dt);
            for (int pass = 0; pass < (Granular ? 0 : 8); pass++)
            {
                Array.Clear(_delta, 0, _delta.Length);
                for (int y = 0; y < FH; y++)
                    for (int x = 0; x + 1 < FW; x++)
                    {
                        int a = y * FW + x, c = a + 1;
                        if (!o[a] || !o[c]) continue;
                        // Eğim: sağ aşağıdayken (Tilt > 0) su, sağdaki parça Tilt kadar dolu olana dek sağa akar.
                        float d = f[a] - f[c] + Tilt;
                        if (Math.Abs(d) < Eps) continue;
                        int src = d > 0f ? a : c, dst = src == a ? c : a;
                        if (f[src] <= Eps || !Supported(src, o)) continue;
                        // Olmayan su taşınmaz, dolu parçaya su girmez (iki yana akış toplamı ≤ 0,9: kütle korunur).
                        float m = Math.Min(Math.Abs(d) * k, Math.Min(f[src], 1f - f[dst]) * 0.45f);
                        if (m <= 0f) continue;
                        // Lav yığından yana akar: yüzeydeki (üstü boş) parçadan belirgin akış kaydedilir (çizim için).
                        if (pass == 0 && Kind == DropFlowKind.Lava && m > 0.015f && (y == 0 || f[src - FW] <= Eps))
                            Slides.Add(new Slide { X = src == a ? x : x + 1, Y = y, Nx = src == a ? x + 1 : x, Ny = y, M = m * 4f });
                        _delta[src] -= m;
                        _delta[dst] += m;
                        moved += m * Unit;
                    }
                for (int i = 0; i < f.Length; i++) f[i] = Clamp01(f[i] + _delta[i]);
            }

            // 4c) Eğimde birleşik kaplar (2026-12-07, kullanıcı: "akan şeyler telefona verilen eğime göre konumlansın"): sıvı (su, lav)
            // aynı havuzdaki komşu sütunlar arasında yüzey eğime dik olana dek üstten üste taşınır (basınç: yokuş aşağı yan yükselir).
            if (!Granular && Tilt != 0f) moved += TiltLevel(o);

            // 5) Tahliye: en alt sıradaki açık parçalar (sütun dibe kadar açık).
            float drain = DrainRate * R * dt; // kar: 0 (gider yok)
            // Çakıl gidere topak topak düşer: 0,5 sn'lik döngünün üçte birinde üç kat hızla (ortalama aynı).
            if (Kind == DropFlowKind.Gravel) { _clump = (_clump + dt) % 0.5f; drain *= _clump < 0.5f / 3f ? 3f : 0f; }
            // 2026-12-06 (kullanıcı: "kırmızı çizdiğim alana değen tüm su, kum, lav, çakıl ortadaki giderden akar gider"): alt sıraya değen
            // her parça boşalır; görüntüde akıntı yalnız ortadaki giderden iner (BoardRenderer3D.Water).
            for (int x = 0; x < FW; x++)
            {
                int i = (FH - 1) * FW + x;
                if (!o[i] || f[i] <= 0f || drain <= 0f) continue;
                float m = Math.Min(f[i], drain);
                f[i] -= m; Drained += m * Unit; moved += m * Unit;
                DrainCol[x / R] += m * Unit / dt;
            }

            for (int i = 0; i < f.Length; i++)
                if (f[i] > 0f && f[i] < Eps) { Tank += f[i] * Unit; f[i] = 0f; }
            if (Endless && !Reached && Drained > 0f)
            {
                Reached = true;
                Goal = Drained + Tank + OnBoard;
            }

            // Hücre özeti.
            Array.Clear(Cell, 0, Cell.Length);
            for (int y = 0; y < FH; y++)
                for (int x = 0; x < FW; x++) Cell[(y / R) * W + x / R] += f[y * FW + x] * Unit;
            Moving = moved > 2e-3f;

            // Soğuma: dolu ve durgun hücre CoolTime sonunda kara taşa döner; lavı silinir (görev, tahliyeye ulaştıysa o kadar azalır).
            NewRocks.Clear();
            if (CoolTime > 0f)
                for (int i = 0; i < Cell.Length; i++)
                {
                    // Kar: hareketten bağımsız, karlı kaldığı sürece yaşlanır (sıkışıp buzlaşır).
                    bool still = Open[i] && Cell[i] >= 0.5f && (Kind == DropFlowKind.Snow || Math.Abs(Cell[i] - _prevCell[i]) < 0.04f * dt);
                    Still[i] = still ? Still[i] + dt : 0f;
                    _prevCell[i] = Cell[i];
                    if (Still[i] < CoolTime) continue;
                    Still[i] = 0f;
                    int cx = i % W, cy = i / W;
                    float gone = 0f;
                    for (int sy = 0; sy < R; sy++)
                        for (int sx = 0; sx < R; sx++)
                        {
                            int j = (cy * R + sy) * FW + cx * R + sx;
                            gone += f[j]; f[j] = 0f;
                        }
                    gone *= Unit;
                    Cell[i] = 0f;
                    if (Reached) Goal = Math.Max(Drained, Goal - gone);
                    NewRocks.Add(i);
                }
        }

        /// <summary>Sütunun desteklenen su yüzeyi: en üstteki suyun ince sırası (altı kapalı, dolu ya da dip); yoksa -1. Seviye = alttan
        /// yükseklik + yüzey parçasının doluluğu.</summary>
        private int SurfaceRow(int x, bool[] o, out float level)
        {
            level = 0f;
            var f = Fine;
            int y = 0;
            while (y < FH && f[y * FW + x] <= Eps) y++;
            if (y >= FH || !o[y * FW + x] || !Supported(y * FW + x, o)) return -1;
            level = (FH - 1 - y) + f[y * FW + x];
            return y;
        }

        /// <summary>Eğimde komşu sütun çiftleri: aynı havuzdaysa (alçak yüzeyin sırasında ikisi de su ve açık) fazlalık yüksek yandan alçak
        /// yana üstten taşınır; hedef sağ sütunun seviyesi = sol + Tilt. Taşınan miktar (hücre birimi).</summary>
        private float TiltLevel(bool[] o)
        {
            var f = Fine;
            float moved = 0f;
            _flip = !_flip;
            for (int xi = 0; xi + 1 < FW; xi++)
            {
                int a = _flip ? xi : FW - 2 - xi, b = a + 1;
                int ya = SurfaceRow(a, o, out float la), yb = SurfaceRow(b, o, out float lb);
                if (ya < 0 && yb < 0) continue;
                // Biri boşsa: dolu yanın yüzey sırasında boş yan açık ve altı destekliyse yine akar (havuzun kenarı).
                int r = Math.Max(ya, yb);
                if (ya < 0 || yb < 0)
                {
                    int src0 = ya < 0 ? b : a, dst0 = ya < 0 ? a : b, ys = Math.Max(ya, yb);
                    int jd = ys * FW + dst0;
                    if (!o[jd] || !Supported(jd, o)) continue;
                    if (ya < 0) la = (FH - 1 - ys); else lb = (FH - 1 - ys);
                    r = ys;
                }
                else
                {
                    int ja = r * FW + a, jb = r * FW + b;
                    if (!o[ja] || !o[jb] || f[ja] <= Eps || f[jb] <= Eps) continue;
                }
                float ex = (la + Tilt - lb) * 0.5f; // > 0: sol fazla
                if (Math.Abs(ex) < 0.02f) continue;
                int src = ex > 0f ? a : b, dst = ex > 0f ? b : a;
                float m = Math.Min(Math.Abs(ex) * 0.35f, 0.5f);
                m = Take(src, m, o);
                float left = Put(dst, m, o);
                if (left > 0f) Tank += Put(src, left, o) * Unit; // sığmayan geri (o da sığmazsa tanka: kayıp yok)
                moved += (m - left) * Unit;
            }
            return moved;
        }

        /// <summary>Sütunun en üstündeki sudan en çok <paramref name="m"/> alır; alınan miktar.</summary>
        private float Take(int x, float m, bool[] o)
        {
            var f = Fine;
            float got = 0f;
            for (int y = 0; y < FH && got < m; y++)
            {
                int j = y * FW + x;
                if (f[j] <= Eps) continue;
                if (!o[j]) break;
                float t = Math.Min(f[j], m - got);
                f[j] -= t; got += t;
            }
            return got;
        }

        /// <summary>Sütunun yüzeyine (en derin desteklenen boş yerden yukarı) <paramref name="m"/> koyar; sığmayan miktar.</summary>
        private float Put(int x, float m, bool[] o)
        {
            var f = Fine;
            for (int y = Landing(x, o); y >= 0 && m > 0f; y--)
            {
                int j = y * FW + x;
                if (!o[j]) break;
                float a = Math.Min(m, 1f - f[j]);
                f[j] += a; m -= a;
            }
            return m;
        }

        /// <summary>Kar yelpazesi: ince sütunun payı (ortada çok, kenara doğru azalır; zamanla dalgalanır, kar savrulur gibi).</summary>
        private float SprayWeight(int x, float mid, float band)
        {
            float d = Math.Abs(x + 0.5f - mid) / band;
            _sprayT += 0.013f;
            float wob = 0.75f + 0.5f * (float)Math.Sin(_sprayT * 3.1f + x * 1.7f);
            return Math.Max(0.15f, (1f - d * d) * wob) * 2f;
        }
        private float _sprayT;

        /// <summary>
        /// 2026-12-06 (kullanıcı: "tüm kum lav veya çakıl boşalıyor ama bir taşın üzerinde çok az kalıyor ve bölüm geçilmesi imkansız
        /// hale geliyor"): tahtada kalan bütün malzemeyi tahliye edilmiş sayıp siler; silinen miktarı döndürür.
        /// </summary>
        public float SweepRest()
        {
            float t = 0f;
            for (int i = 0; i < Fine.Length; i++) { t += Fine[i]; Fine[i] = 0f; }
            Array.Clear(Cell, 0, Cell.Length);
            t *= Unit;
            Drained += t;
            return t;
        }

        /// <summary>Yeni blok taşı hücreye girdi: malzeme sıçrayıp tahtadan atılır (tahliye edilmiş sayılır). Hücre birimiyle miktar.</summary>
        public float SplashCell(int cx, int cy)
        {
            float gone = 0f;
            for (int sy = 0; sy < R; sy++)
                for (int sx = 0; sx < R; sx++)
                {
                    int j = (cy * R + sy) * FW + cx * R + sx;
                    gone += Fine[j]; Fine[j] = 0f;
                }
            gone *= Unit;
            Drained += gone;
            Cell[cy * W + cx] = 0f;
            Still[cy * W + cx] = 0f;
            return gone;
        }

        /// <summary>Hücrenin karını siler (patlama dağıttı); silinen miktar tanka döner.</summary>
        public float ClearCell(int cx, int cy)
        {
            float gone = 0f;
            for (int sy = 0; sy < R; sy++)
                for (int sx = 0; sx < R; sx++)
                {
                    int j = (cy * R + sy) * FW + cx * R + sx;
                    gone += Fine[j]; Fine[j] = 0f;
                }
            gone *= Unit;
            Tank += gone;
            Cell[cy * W + cx] = 0f;
            Still[cy * W + cx] = 0f;
            return gone;
        }

        /// <summary>İnce sütunda yukarıdan inen malzemenin duracağı parça: üstten kesintisiz açık parçalar boyunca, altı kapalı, dolu ya
        /// da dip olan ilk parça.</summary>
        private int Landing(int x, bool[] o)
        {
            int y = 0;
            while (y + 1 < FH && o[(y + 1) * FW + x] && Fine[(y + 1) * FW + x] < 1f - Eps) y++;
            return y;
        }

        /// <summary>Su yanlara yayılabilir mi: en alt sıra (tahliye ağzı) ya da altı kapalı / dolu.</summary>
        private bool Supported(int i, bool[] o)
        {
            int b = i + FW;
            return b >= Fine.Length || !o[b] || Fine[b] >= 1f - 1e-3f;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
