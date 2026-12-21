using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-05 blok indirme suyu (kullanıcı: "taşlar dizildikten sonra yukarıda blokların geldiği yerden tahtamıza su dolacak. İlk
    /// dolmaya başlaması ise taşların patlatılmaya başlaması. … blok üretme merkezi su tankı olacak ve oyun tahtamızın üst border kısmı
    /// tıpkı bir şelale gibi su boşaltacak … Boşalan alanlar su dolacak. Bitişik taşların arasına su girmeyecek. Ve görevimiz taşları
    /// patlatarak alt taraftan suyu tahliye etmek"; "Kayıp olmayacak su tepeye ulaşınca akma o an duracak / Görev su tahliyesi olsun").
    /// <para>Kural <see cref="DropWater"/>'da. Burada: bölüm kurulumu (görev, tank), ilk patlamada akışın başlaması, tahta ve HUD'a
    /// aktarım, kazanç (görev kadar tahliye) ve kayıp (hamle bitti, su durdu, görev eksik).</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Tank = görev (2026-12-05, kullanıcı: "görev olarak suyun tamamı boşaltılmalı"): tanktaki suyun hepsi tahliye edilir.</summary>
        public const float TankScale = 1f;
        private DropWater _water;
        /// <summary>2026-12-08 kayan tahta: akış ağı yalnız görünen pencerede; ağın 0. satırı tahtanın bu satırı (düz tahtada 0).</summary>
        private int _wOff;
        /// <summary>Ağ hücresinin tahta dizini / tahta hücresinin kara taş (lav) olup olmadığı.</summary>
        private int WBoard(int wi) => wi + _wOff * _water.W;
        private bool RockAt(int bi) { int wi = bi - _wOff * _water.W; return wi >= 0 && wi < _water.Rock.Length && _water.Rock[wi]; }
        private float _waterSettle;
        /// <summary>%80 sonrası boşaltma süresi (sn; &lt; 0 yok).</summary>
        private float _waterFlushT = -1f;
        /// <summary>Boşaltmada tahliye ve düşüş hızı çarpanı; en uzun süre (sn) — sonra kalan artık süpürülür.</summary>
        public const float WaterFlushSpeed = 4f;

        /// <summary>Su bölümü mü (test: 2, 6, 9).</summary>
        public bool DropWaterOn => _water != null;
        public DropWater DropWaterState => _water;

        private void DropWaterBegin()
        {
            _water = null;
            _wOff = 0;
            _waterSettle = 0f;
            _waterFlushT = -1f;
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            r?.ClearWater();
            int goal = Drop3DActive && _level != null ? _level.DropWater : 0;
            var kind = goal > 0 && _level != null ? FlowKind(_level.DropFlow) : DropFlowKind.Water;
            _snowLimit = 0;
            if (kind == DropFlowKind.Snow && _crateNoSnow && _session != null)
            {
                // 2026-12-06 (kullanıcı: "kasa olan bölümlerde kar yağışı olmayacak ancak ileri seviye bölümlerde olabilir"): kar yok,
                // hamle yine sınırsız (renk görevleri tahtaya göre).
                _hud.DropWaterShow(0, DropFlowKind.Water);
                _hud.DropHideMoves();
                var s0 = _session.State;
                s0.MovesLeft = KatKat.Levels.LevelLoader.UnlimitedMoves;
                s0.RowRocketsOnly = true;
                s0.DropSpecialMeltsIce = false;
                s0.DropSpecialArea.Clear();
                return;
            }
            if (kind == DropFlowKind.Snow && _session != null)
            {
                // Kar: görev kutusu donma sınırını gösterir (etkin hücrelerin SnowLoseShare'i buz olunca kayıp).
                var sb = _session.State.Board;
                int act = 0;
                for (int i = 0; i < sb.Count; i++) if (sb[i].Active) act++;
                _snowLimit = Mathf.Max(4, Mathf.RoundToInt(act * SnowLoseShare));
            }
            // Görev kutusu %80 hedefi gösterir (DropWater.DoneShare).
            _hud.DropWaterShow(kind == DropFlowKind.Snow ? _snowLimit : goal <= 0 ? goal : Mathf.Max(1, Mathf.CeilToInt(goal * DropWater.DoneShare - DropWater.DoneSlack)), kind);
            if (goal <= 0 || _session == null) return;
            var b = _session.State.Board;
            int tank = _level.DropWaterTank > 0 ? _level.DropWaterTank : Mathf.CeilToInt(goal * TankScale);
            // 2026-12-08 (kullanıcı: "Tüm bölümlerde satır sayısı görünenin iki katı olacak"): kayan tahtada akış yalnız görünen satırlarda
            // (kar hariç; kar tahtanın tamamında).
            _wOff = kind != DropFlowKind.Snow && DropViewRows > 0 ? b.Height - DropViewRows : 0;
            _water = new DropWater(b.Width, b.Height - _wOff, tank, tank) { Endless = !PlatformEscape }; // kaçış: yığın bir kez akar, tank boşalınca kapı açılır
            _water.Configure(kind);
            if (kind == DropFlowKind.Snow)
            {
                _snowFreeze = _level.DropSnowFreeze > 0 ? _level.DropSnowFreeze : 8f;
                if (_level.DropSnowRate > 0) _water.InflowRate = _level.DropSnowRate / 100f;
                // 2026-12-06 (kullanıcı: "Kar yağışı yavaş olmasın birikmesi yavaş olacak"): yağış (tane sayısı, akış) tam hızda;
                // her tanenin ve akışın dipte bıraktığı kar SnowRateScale kadar.
                _water.Deposit = SnowRateScale;
                _snowH = new float[b.Width];
                _snowAgeL = new float[b.Width * b.Height * SnowSub];
                _snowIced = new bool[b.Count];
                _flights.Clear();
                _flakeAcc = _decoAcc = 0f;
            }
            // 2026-12-05 (kullanıcı: "hamle sınırı olmayacak … Oyuncu tamamen dikkati ile suyu tahliye etmeye uğraşacak"): su bölümünde
            // hamle sınırsız (sayaç gizli). Sonra (kullanıcı: "roketlerden dikey roket olmasın yatay roket ve prizma olsun"): özel taşlar
            // açık, roket hep yatay.
            var st = _session.State;
            st.MovesLeft = KatKat.Levels.LevelLoader.UnlimitedMoves;
            st.RowRocketsOnly = true;
            st.DropSpecialMeltsIce = kind == DropFlowKind.Snow;
            st.DropSpecialArea.Clear();
            _hud.SetDropWater(DropWaterLeft, 1f, false, true);
        }

        /// <summary>
        /// 2026-12-05 kar bölümü (kullanıcı: "belli süre geçince kar buz olmaya başlayacak. Oyuncu biran önce patlatmaları yapıp tam
        /// buzlanmayı engelleyecek"; onaylı tasarım): etkin hücrelerin bu payı buz olunca (buz hücresi + donmuş taş) bölüm kaybedilir.
        /// </summary>
        public const float SnowLoseShare = 0.4f;
        private int _snowLimit;

        /// <summary>Kar birikim çarpanı: yağış tam hızda, dipte biriken kar bu kadar (yavaş birikir).</summary>
        public const float SnowRateScale = 0.6f;

        /// <summary>Kar bölümünde buz (buz hücresi + donmuş taş) sayısı.</summary>
        public int DropSnowFrozen
        {
            get
            {
                if (_water == null || _session == null) return 0;
                var b = _session.State.Board;
                int n = 0;
                for (int i = 0; i < b.Count; i++) if (RockAt(i) || (b[i].Layers.Count > 0 && b[i].IceHitsRemaining > 0)) n++;
                return n;
            }
        }

        public int DropSnowLimit => _snowLimit;

        // ---- Alttan yükselen kar katmanı (2026-12-05, kullanıcı: "altta beyaz boyadığım gibi yağacak kar"; "eğer kar bir taşın tamamını
        // kapatmadıysa kapattığı kadarıyla buz olur ve o taş patlamalarda patlar buzlu sayılmaz") ---------------------------------------
        // Vana ağzı durmadan kar püskürtür; taneler tahtanın dibinden yukarı yükselen kar örtüsünün yüzeyine konar (taşların ve boşlukların
        // önünde, sütun sütun; alçak sütuna daha çok yağar, yığın yanlara yayılır). Örtü sütun başına SnowSub ince katman: her katman
        // yaşlanır, _snowFreeze saniyede buza döner. Bir taşın kapladığı hücrenin bütün katmanları buz olunca taş donar (buz katı 1, buzlu
        // sayılır); yarısı buzlu taş normal patlar. Patlayan taşın hücresindeki kar ve buz, bitişiğindeki donmamış kar silinir; üstteki kar
        // aşağı çöker. Donmuş taşın buzu (mevcut buz kuralıyla) kırılınca o hücrenin karı da gider.
        public const int SnowSub = 4;
        private float[] _snowH;     // sütun yüksekliği (ince katman birimi, kesirli)
        private float[] _snowAgeL;  // [x * Height * SnowSub + k]: alttan k. katmanın yaşı (sn)
        private bool[] _snowIced;   // kar bu hücredeki taşı dondurdu
        private float _snowFreeze = 8f, _flakeAcc, _decoAcc;
        /// <summary>Tane başına kar (ince katman birimi).</summary>
        public const float SnowFlake = 0.4f;
        /// <summary>Aşağı çöken (yer değiştiren) buzun kalan yaşı (donma süresinin payı).</summary>
        public const float SnowFallAge = 0.4f;

        private struct SnowFly { public int Col; public float T, Dur, Amt, Id; }
        private readonly List<SnowFly> _flights = new List<SnowFly>();

        private int SnowLayers => _session.State.Board.Height * SnowSub;

        /// <summary>Testler: hücrenin kar örtüsü (0–1, alttan kaplanan pay).</summary>
        public float DropSnowAt(int x, int y)
        {
            if (_snowH == null || _session == null) return 0f;
            var b = _session.State.Board;
            return Mathf.Clamp01(_snowH[x] / SnowSub - (b.Height - 1 - y));
        }

        /// <summary>Testler: hücrenin buzlu payı (0–1).</summary>
        public float DropSnowIceAt(int x, int y)
        {
            if (_snowH == null || _session == null) return 0f;
            var b = _session.State.Board;
            int k0 = (b.Height - 1 - y) * SnowSub, n = 0;
            for (int k = k0; k < k0 + SnowSub; k++) if (SnowFrozen(x, k)) n++;
            return n / (float)SnowSub;
        }

        private bool SnowFrozen(int x, int k) => k < _snowH[x] - 1e-3f && _snowAgeL[x * SnowLayers + k] >= _snowFreeze;

        private void SnowAdd(int x, float amt)
        {
            int L = SnowLayers;
            float h = _snowH[x], nh = Mathf.Min(L, h + amt);
            int k0 = Mathf.FloorToInt(h);
            // Yarım katmana eklenen kar katmanı tazeler (yaş, eski kar payıyla).
            if (k0 < L && h - k0 > 1e-4f) _snowAgeL[x * L + k0] *= (h - k0) / Mathf.Min(1f, nh - k0);
            for (int k = Mathf.CeilToInt(h - 1e-4f); k < Mathf.CeilToInt(nh - 1e-4f); k++) _snowAgeL[x * L + k] = 0f;
            _snowH[x] = nh;
        }

        /// <summary>Sütunun [k0,k1) katmanlarından seçileni siler; üstteki kar aşağı çöker. Silinen miktarı döndürür.</summary>
        private float SnowRemove(int x, int k0, int k1, bool frozenToo)
        {
            int L = SnowLayers;
            float h = _snowH[x];
            int top = Mathf.CeilToInt(h - 1e-4f);
            if (k0 >= top) return 0f;
            var keepA = new List<float>(top);
            var keepM = new List<float>(top);
            var keepK = new List<int>(top);
            float removed = 0f;
            for (int k = 0; k < top; k++)
            {
                float m = Mathf.Min(1f, h - k), age = _snowAgeL[x * L + k];
                if (k >= k0 && k < k1 && (frozenToo || age < _snowFreeze)) { removed += m; continue; }
                keepA.Add(age); keepM.Add(m); keepK.Add(k);
            }
            if (removed <= 0f) return 0f;
            float nh = 0f;
            for (int j = 0; j < keepA.Count; j++) nh += keepM[j];
            for (int k = 0; k < top; k++) _snowAgeL[x * L + k] = 0f;
            // Ardışık yerleştir: her katman, onu en çok dolduran eski katmanın yaşını alır. Aşağı çöken buz kırılıp kara döner (yeniden
            // donması zaman alır; kullanıcı: "roket ve prizmada buzu çözsün" — çözülen sıraya üstteki buz inip taşları hemen dondurmasın).
            float pos = 0f;
            for (int j = 0; j < keepA.Count; j++)
            {
                int k = Mathf.Min(L - 1, Mathf.FloorToInt(pos + 1e-4f));
                float age = k < keepK[j] ? Mathf.Min(keepA[j], _snowFreeze * SnowFallAge) : keepA[j];
                if (keepM[j] >= 0.5f || _snowAgeL[x * L + k] == 0f) _snowAgeL[x * L + k] = age;
                pos += keepM[j];
            }
            _snowH[x] = nh;
            return removed;
        }

        /// <summary>Hücrenin karı (taş patladı ya da buzu kırıldı): frozenToo değilse yalnız donmamış kar.</summary>
        private float SnowClearCell(BoardState b, int i, bool frozenToo)
        {
            int k0 = (b.Height - 1 - b.Y(i)) * SnowSub;
            return SnowRemove(b.X(i), k0, k0 + SnowSub, frozenToo);
        }

        /// <summary>Konacak sütun: çoğunlukla en alçak sütunlardan biri (kar çukurları doldurur), bazen rastgele.</summary>
        private int SnowTarget(BoardState b)
        {
            int w = b.Width;
            if (_dropRng.NextDouble() < 0.4) return _dropRng.Next(w);
            float low = float.MaxValue;
            for (int x = 0; x < w; x++) low = Mathf.Min(low, _snowH[x]);
            var cand = new List<int>();
            for (int x = 0; x < w; x++) if (_snowH[x] <= low + 1.2f) cand.Add(x);
            return cand[_dropRng.Next(cand.Count)];
        }

        private void SnowLaunch(BoardState b, int col, float amt)
        {
            float dist = Mathf.Abs(col - (b.Width - 1) * 0.5f) * 0.6f + (b.Height - _snowH[col] / SnowSub);
            float dur = 0.6f + dist * 0.085f + (float)_dropRng.NextDouble() * 0.25f;
            _flights.Add(new SnowFly { Col = col, T = 0f, Dur = dur, Amt = amt, Id = (float)_dropRng.NextDouble() });
        }

        private void SnowCapsTick(float dt, BoardState b, BoardRenderer3D r)
        {
            if (_snowH == null || _snowH.Length != b.Width) return;
            int w = b.Width, L = SnowLayers;
            if (_water.Started)
            {
                _flakeAcc += _water.InflowRate * SnowSub / SnowFlake * dt;
                while (_flakeAcc >= 1f) { _flakeAcc -= 1f; SnowLaunch(b, SnowTarget(b), SnowFlake * _water.Deposit); }
                // Süs taneleri (yoğun yağış görünümü; kar eklemez).
                _decoAcc += 20f * dt;
                while (_decoAcc >= 1f) { _decoAcc -= 1f; SnowLaunch(b, _dropRng.Next(w), 0f); }
            }
            for (int k = _flights.Count - 1; k >= 0; k--)
            {
                var f = _flights[k];
                f.T += dt;
                if (f.T < f.Dur) { _flights[k] = f; continue; }
                if (f.Amt > 0f) SnowAdd(f.Col, f.Amt);
                _flights.RemoveAt(k);
            }
            // Yığın yanlara yayılır (yamaç bir hücreden dik olmaz): fazla kar alçak komşuya kayar.
            for (int x = 0; x + 1 < w; x++)
            {
                float d = _snowH[x] - _snowH[x + 1];
                if (Mathf.Abs(d) <= SnowSub * 0.5f) continue;
                int hi = d > 0 ? x : x + 1, lo = d > 0 ? x + 1 : x;
                float m = Mathf.Min((Mathf.Abs(d) - SnowSub * 0.5f) * 0.5f, SnowSub * 2.5f * dt);
                int kt = Mathf.Max(0, Mathf.CeilToInt(_snowH[hi] - 1e-4f) - 1);
                float age = _snowAgeL[hi * L + kt];
                if (age >= _snowFreeze) continue; // buz kaymaz
                _snowH[hi] -= m;
                SnowAdd(lo, m);
            }
            // 2026-12-05 (kullanıcı: "roket ve prizmada buzu çözsün"): özel taşın etki alanındaki kar ve buz çözülür (üstten alta).
            var sa = _session.State.DropSpecialArea;
            if (sa.Count > 0)
            {
                var cells = new List<int>(new HashSet<int>(sa));
                sa.Clear();
                cells.Sort((p, q) => b.Y(p).CompareTo(b.Y(q)));
                bool melted = false;
                foreach (int c in cells)
                {
                    if (b[c].IceHitsRemaining > 0) continue; // buzlu taş kuralla kırılır; karı sonraki adımda kalkar
                    _snowIced[c] = false;
                    if (SnowClearCell(b, c, true) <= 0.3f) continue;
                    melted = true;
                    if (Board3DBridge.IsOn)
                    {
                        var p = Board3DBridge.Instance.CellWorld(b.X(c), b.Y(c));
                        p.z = -1f;
                        KatKat.View.SnowFx.Puff(p, DropCellWorld());
                    }
                }
                if (melted) _sound.PlayStonePop(0.6f);
            }
            // Yaşlanma ve donma.
            for (int x = 0; x < w; x++)
            {
                int top = Mathf.CeilToInt(_snowH[x] - 1e-4f);
                for (int k = 0; k < top; k++) _snowAgeL[x * L + k] += dt;
            }
            bool froze = false;
            for (int i = 0; i < b.Count; i++)
            {
                bool stone = b[i].Active && b[i].Layers.Count > 0;
                if (_snowIced[i] && (!stone || b[i].IceHitsRemaining <= 0))
                {
                    // Donmuş taşın buzu kırıldı (ya da taş gitti): hücrenin karı ve buzu da kalkar.
                    _snowIced[i] = false;
                    SnowClearCell(b, i, true);
                    continue;
                }
                if (!stone || b[i].IceHitsRemaining > 0) continue;
                int x = b.X(i), k0 = (b.Height - 1 - b.Y(i)) * SnowSub;
                bool all = true;
                for (int k = k0; k < k0 + SnowSub && all; k++) all = SnowFrozen(x, k);
                if (!all) continue;
                b[i].IceHitsRemaining = 1;
                _snowIced[i] = true;
                froze = true;
            }
            if (froze) { DropIceShow(); _sound.Play(Sfx.Peel, 0, 0.5f); Haptics.Light(); }
            if (r == null) return;
            if (r.SnowH == null || r.SnowH.Length != w) { r.SnowH = new float[w]; r.SnowIce = new float[w]; r.SnowWarm = new float[w]; }
            for (int x = 0; x < w; x++)
            {
                // Buz çizgisi: alttan kesintisiz donmuş katmanlar; ısınma: sıradaki katmanın donmaya yakınlığı.
                int top = Mathf.CeilToInt(_snowH[x] - 1e-4f), k = 0;
                while (k < top && _snowAgeL[x * L + k] >= _snowFreeze) k++;
                r.SnowH[x] = _snowH[x] / SnowSub;
                r.SnowIce[x] = Mathf.Min(_snowH[x], k) / SnowSub;
                r.SnowWarm[x] = k < top ? Mathf.Clamp01(_snowAgeL[x * L + k] / _snowFreeze) : 0f;
            }
            r.SnowFlightList.Clear();
            foreach (var f in _flights) r.SnowFlightList.Add(new Vector4(f.Col, f.Id, f.T / f.Dur, f.Amt > 0f ? 1f : 0f));
        }

        /// <summary>Görev kutusundaki sayı: su bölümünde kalan tahliye, kar bölümünde donmaya kalan hücre.</summary>
        private int DropWaterLeft => _water.Kind == DropFlowKind.Snow ? Mathf.Max(0, _snowLimit - DropSnowFrozen) : _water.GoalLeft;

        private static DropFlowKind FlowKind(string id) =>
            id == "sand" ? DropFlowKind.Sand : id == "gravel" ? DropFlowKind.Gravel : id == "lava" ? DropFlowKind.Lava : id == "snow" ? DropFlowKind.Snow : DropFlowKind.Water;

        /// <summary>Su bölümünde taş renkleri görevden değil "dropColors"tan.</summary>
        /// <summary>Editör ve testte telefon eğimi yerine kullanılır (Input.acceleration gibi: yerçekimi yönü, x sağ, y yukarı).</summary>
        public static Vector3? DropTiltOverride;
        /// <summary>2026-12-08: telefon eğimiyle yayılma kapalı (kullanıcı isteği).</summary>
        public const bool DropTiltOn = false;
        private float _dropTilt;

        /// <summary>
        /// 2026-12-07 (kullanıcı: "akan şeyler telefona verilen eğime göre konumlansın"): ivmeölçerden yerçekiminin ekrandaki yönü;
        /// yüzey ona dik (telefon sağa yatınca malzeme sağda toplanır). Yumuşak izler; azaltılmış harekette ve ivmeölçersiz cihazda düz.
        /// </summary>
        private float DropTilt(float dt)
        {
            Vector3 a = DropTiltOverride ?? (SystemInfo.supportsAccelerometer ? Input.acceleration : Vector3.zero);
            float want = 0f;
            if (!KatKat.UI.Motion.Reduced && a.sqrMagnitude > 0.01f)
                want = Mathf.Clamp(a.x / Mathf.Max(0.35f, -a.y), -0.9f, 0.9f);
            if (Mathf.Abs(want) < 0.04f) want = 0f; // elde tutarken titreme suyu oynatmasın
            _dropTilt = Mathf.Lerp(_dropTilt, want, 1f - Mathf.Exp(-4f * dt));
            if (Mathf.Abs(_dropTilt) < 0.01f) _dropTilt = 0f;
            return _dropTilt;
        }

        private void DropWaterPalette()
        {
            if (_level == null || _level.DropColors.Count == 0) return;
            _dropPalette.Clear();
            foreach (var id in _level.DropColors)
                if (KatKat.Levels.ColorIds.TryParse(id, out var c) && !_dropPalette.Contains(c)) _dropPalette.Add(c);
        }

        /// <summary>Görünen satırlarda (kayan tahtada pencere) kalıcı boşluk: etkin, taşsız, kapalı olmayan, üstünden taş inmeyecek hücre.</summary>
        private bool DropVisibleGap(BoardState b, bool[] blocked, bool[] reserved)
        {
            int top = DropViewRows > 0 ? b.Height - DropViewRows : 0;
            for (int y = top; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b[x, y];
                    int i = y * b.Width + x;
                    if (c.Active && c.Layers.Count == 0 && !DropBlocks.Solid(c) && !c.HasSpecial && !blocked[i] && !reserved[i]) return true;
                }
            return false;
        }

        private bool[] _wReserved;

        /// <summary>Sütunda yukarıda düşecek taşın (buzsuz tahta taşı, taşsız özel taş ya da serbest taş) altındaki boş hücreler.</summary>
        private bool[] DropWaterReserved(BoardState b, bool[] blocked)
        {
            int w = b.Width, h = b.Height;
            if (_wReserved == null || _wReserved.Length != w * h) _wReserved = new bool[w * h];
            var res = _wReserved;
            System.Array.Clear(res, 0, res.Length);
            for (int x = 0; x < w; x++)
            {
                bool faller = false;
                for (int y = 0; y < h; y++)
                {
                    var c = b[x, y];
                    int i = y * w + x;
                    if (!c.Active || c.Crate > 0) { faller = false; continue; }
                    if (blocked[i]) { faller = true; continue; }
                    if (c.Layers.Count > 0 || c.HasSpecial) { faller = c.IceHitsRemaining <= 0; continue; }
                    if (faller) res[i] = true;
                }
            }
            return res;
        }

        /// <summary>%80'e ulaşıldı: vana kapanır, bölüm hemen kazanılır (kutlama taşları kırar). 2026-12-07 (kullanıcı: "%80 boşaldığında
        /// var olan taşlar gidecek ve kalan %20 tüm su kum çakıl lav, taşlardan boşalan alanda dibe çökecekler"): akış kutlama boyunca
        /// sürer (DropWaterSettleTick), kalan malzeme taşlardan boşalan hücrelere çöker ve alt sıradan hızla boşalır.</summary>
        private void DropWaterFlushStart()
        {
            _waterFlushT = 0f;
            _water.Tank = 0f; // vana kapanır
            _water.DrainRate *= WaterFlushSpeed;
            _water.FallSpeed *= 1.5f;
            _water.SlideRate *= 2f;
            _water.CoolTime = 0f; // boşalırken lav soğuyup taşa dönmez
            _dropHeld = false;
            CancelBoosterMode();
            if (_session != null && _session.State.Status == GameStatus.Idle) DropWin();
        }

        /// <summary>Görev, patlamalar sürerken de tamamlanabilir: hamle sonunu beklemeden tahliye başlar.</summary>
        private void DropWaterFlushTick(float dt)
        {
            if (_water == null || _session == null || _waterFlushT >= 0f) return;
            var st = _session.State;
            if (_water.Kind == DropFlowKind.Snow || !WaterGoalMet || _dropLost || !st.DropFilled || st.Status != GameStatus.Idle || CurrentPhase == Phase.Ended) return;
            DropWaterFlushStart();
        }

        /// <summary>Kazançtan sonra (kutlama sürerken) akış adımı: malzeme taşlardan boşalan hücrelere çöker, alttan boşalır.</summary>
        private void DropWaterSettleTick(float dt)
        {
            if (_water == null || _waterFlushT < 0f || _water.OnBoard < 1e-3f) return;
            _waterFlushT += dt;
            DropWaterTick(dt);
        }

        /// <summary>Su adımı (patlatma aşamasında; ilk taş patlayınca akış başlar).</summary>
        private void DropWaterTick(float dt)
        {
            if (_water == null || _session == null) return;
            var s = _session.State;
            if (!s.DropFilled || s.DropTotal <= 0) return;
            // 2026-12-05 (kullanıcı: "yukarıdan birşeyin yağdığı bölümlerde ise vananın açılması otomatik grupların patlaması sonrasında
            // açılacak"): kaydırma oyununda vana kendiliğinden patlamalar bitip sürpriz taşlar bürününce açılır.
            var b = s.Board;
            int w = b.Width, h = b.Height;
            var blocked = new bool[w * h];
            foreach (var o in _loose)
            {
                if (o.Y >= 0 && o.Y < h) blocked[o.Y * w + o.X] = true;
                if (o.P > 0f && o.Y + 1 >= 0 && o.Y + 1 < h) blocked[(o.Y + 1) * w + o.X] = true;
            }
            // 2026-12-06 (kullanıcı: "taşlar patlatıldığında yeniden konumlama olduğunda çok büyük görsel hatalar oluşuyor … taşların
            // arasına giriyorlar"): üstünde düşecek taş (tahtada desteksiz ya da serbest) bulunan boş hücreye malzeme girmez; taş oraya
            // inecek. İçinde zaten malzeme olan hücre açık kalır (havuzun içine inen taş malzemeyi yana/üste iter).
            var reserved = DropWaterReserved(b, blocked);
            // 2026-12-08 (kullanıcı: "Akan bölümlerde görünen tahtada kalıcı boşluk oluşunca musluk akıtmaya başlar"): kendiliğinden patlamalar
            // bittikten sonra görünen satırlarda, üstünden taş inmeyecek boş hücre (kalıcı boşluk) belirince vana açılır.
            if (!_water.Started && (DropSwapPlay ? _dropSettled && (_water.Kind == DropFlowKind.Snow || _loose.Count == 0 && DropVisibleGap(b, blocked, reserved)) : DropBlocks.Stones(s.Board) + _loose.Count < s.DropTotal))
            {
                _water.Started = true;
                _hud.ShowToast(Loc.T(_water.Kind == DropFlowKind.Sand ? "drop.sand.start" : _water.Kind == DropFlowKind.Gravel ? "drop.gravel.start" : _water.Kind == DropFlowKind.Lava ? "drop.lava.start" : _water.Kind == DropFlowKind.Snow ? "drop.snow.start" : "drop.water.start"));
            }

            DropRefillSplash(b);
            int drainedBefore = DropWaterLeft;
            var cellW = _water.Cell;
            // 2026-12-08 (kullanıcı: "Akan bölümlerde telefon eğimine göre yayılmayı kaldıralım"): eğim kapalı (DropTiltOn).
            _water.Tilt = DropTiltOn ? DropTilt(dt) : 0f;
                        bool flush = _waterFlushT >= 0f; // kazanç sonrası: düşen taş beklenmez, yalnız taş/kasa dolu hücre kapalı
            int wo = _wOff;
            _water.Step(dt, (x, wy) => { int y = wy + wo; return b[x, y].Active && b[x, y].Layers.Count == 0 && !DropBlocks.Solid(b[x, y])
                && (flush || !blocked[y * w + x] && (!reserved[y * w + x] || cellW[wy * w + x] > 0.02f)); });
            // Lav soğudu: hücre kara taş olur (etkin değil: lav, taş ve blok giremez; zemin yerinde kalır, kara taşı lav çizer).
            bool froze = false;
            foreach (int wi in _water.NewRocks)
            {
                int i = WBoard(wi);
                b[i].Active = false;
                _water.Rock[wi] = true;
                froze = true;
                // Kar buza döndü: bitişik taşlar da donar (mevcut buz kuralı: yanında grup patlatınca çözülür).
                if (_water.Kind == DropFlowKind.Snow)
                {
                    int gx = b.X(i), gy = b.Y(i);
                    for (int d = 0; d < 4; d++)
                    {
                        int x = gx + (d == 0 ? 1 : d == 1 ? -1 : 0), y = gy + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (!b.InBounds(x, y) || b[x, y].Layers.Count == 0 || b[x, y].IceHitsRemaining > 0) continue;
                        b[x, y].IceHitsRemaining = 1;
                    }
                }
            }
            if (froze)
            {
                if (_water.Kind == DropFlowKind.Snow) { DropIceShow(); _sound.Play(Sfx.Peel, 0, 0.5f); }
                else _sound.Play(Sfx.ClipOpen, 0, 0.45f);
                Haptics.Light();
            }
            DropWaterRest(dt);
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            if (_water.Kind == DropFlowKind.Snow) SnowCapsTick(dt, b, r);
            r?.SetWater(_water);
            bool pouring = false;
            foreach (var p in _water.PourCol) pouring |= p > 0f;
            float tank0 = Mathf.Max(1f, _water.TankCap);
            _hud.SetDropWater(DropWaterLeft, _water.Tank / tank0, pouring, false, _water.Draining);
            if (_water.Kind != DropFlowKind.Snow && DropWaterLeft < drainedBefore) Haptics.Light();
        }

        private float _waterRest;

        /// <summary>Görev tamam: tahliye payı (DoneShare) ya da Kaçış Odası'nda yığının tamamı tahtaya aktı (tank boş).</summary>
        private bool WaterGoalMet => _water.Done || PlatformEscape && _water.Started && _water.Tank <= 1e-3f;

        /// <summary>Kalıntı sınırı: tahtada en çok bu kadar (hücre birimi; görevin %10'u ya da 1 hücre) kaldıysa ve akış durduysa silinir.</summary>
        public const float WaterRestShare = 0.1f, WaterRestMin = 1f, WaterRestWait = 1.2f;

        /// <summary>
        /// 2026-12-06 (kullanıcı: "Kumlu lavlı çakıllı bölümlerde tüm kum lav veya çakıl boşalıyor ama bir taşın üzerinde çok az kalıyor
        /// ve bölüm geçilmesi imkansız hale geliyor"): tank boşaldı, malzeme kıpırdamıyor ve tahtada az kalmışsa (taş çıkıntısında
        /// sıkışan artık) <see cref="WaterRestWait"/> sn sonra kalan malzeme tahliye edilmiş sayılır ve silinir.
        /// </summary>
        private void DropWaterRest(float dt)
        {
            var w = _water;
            bool idle = w.Kind != DropFlowKind.Snow && w.Started && (!w.Endless || w.Reached) && w.Tank <= 1e-3f && !w.Moving && !w.Done;
            float on = idle ? w.OnBoard : 0f;
            if (!idle || on <= 0f || on > Mathf.Max(WaterRestMin, w.Goal * WaterRestShare)) { _waterRest = 0f; return; }
            _waterRest += dt;
            if (_waterRest < WaterRestWait) return;
            _waterRest = 0f;
            w.SweepRest();
            _sound.Play(Sfx.Peel, 0, 0.6f);
            Haptics.Light();
        }

        /// <summary>
        /// 2026-12-05 lav (onaylı tasarım: "Bu taş, bitişiğinde bir grup patlatılarak kırılır"): dokunuş patlamasından sonra, patlayan grubun
        /// bir hücresine yan yana ya da alt alta bitişik kara taşlar kırılır; hücre yeniden açılır, üstündeki taşlar düşer.
        /// </summary>
        private void DropLavaAfterPop(List<int> group)
        {
            if (_water == null || group == null || (_water.Kind != DropFlowKind.Lava && _water.Kind != DropFlowKind.Snow)) return;
            var b = _session.State.Board;
            bool any = false, snow = _water.Kind == DropFlowKind.Snow, swept = false;
            // 2026-12-05 kar katmanı: patlayan taşların hücresindeki kar ve buz kalkar, bitişik hücrelerin donmamış karı dağılır; üstteki
            // kar aşağı çöker.
            if (snow && _snowH != null)
            {
                // Üstten alta işlenir: üstteki hücrenin karı silinip çökünce alttakilerin katmanları kaymaz.
                var cells = new List<int>(group);
                foreach (int g in group)
                    for (int d = 0; d < 4; d++)
                    {
                        int x = b.X(g) + (d == 0 ? 1 : d == 1 ? -1 : 0), y = b.Y(g) + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (!b.InBounds(x, y)) continue;
                        int i = b.Index(x, y);
                        if (b[i].IceHitsRemaining <= 0 && !cells.Contains(i)) cells.Add(i);
                    }
                var popped = new HashSet<int>(group);
                cells.Sort((p, q) => b.Y(p).CompareTo(b.Y(q)));
                foreach (int c in cells)
                {
                    bool own = popped.Contains(c);
                    float m = SnowClearCell(b, c, own);
                    if (own) _snowIced[c] = false;
                    if (m <= 0.3f || !Board3DBridge.IsOn) { swept |= m > 0.05f; continue; }
                    swept = true;
                    var p = Board3DBridge.Instance.CellWorld(b.X(c), b.Y(c));
                    p.z = -1f;
                    KatKat.View.SnowFx.Puff(p, DropCellWorld());
                }
            }
            foreach (int g in group)
            {
                int gx = b.X(g), gy = b.Y(g);
                for (int d = 0; d < 4; d++)
                {
                    int x = gx + (d == 0 ? 1 : d == 1 ? -1 : 0), y = gy + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!b.InBounds(x, y)) continue;
                    int i = b.Index(x, y);
                    if (!RockAt(i)) continue;
                    _water.Rock[i - _wOff * _water.W] = false;
                    b[i].Active = true;
                    any = true;
                    if (Board3DBridge.IsOn)
                    {
                        var at = Board3DBridge.Instance.CellWorld(x, y);
                        at.z = -1f;
                        KatKat.View.SnowFx.Puff(at, DropCellWorld());
                    }
                }
            }
            if (swept && !any) { _sound.Play(Sfx.Peel, 0, 0.55f); Haptics.Light(); }
            if (!any) return;
            _sound.Play(Sfx.ClipOpen, 0, 0.8f);
            Haptics.Light();
            DropLoosen();
        }

        /// <summary>
        /// Yargı: görev kadar su tahliye olunca kazanç; hamle bitince su durana kadar beklenir (en çok birkaç saniye), görev eksikse kayıp.
        /// null: su bölümü değil (normal yargı).
        /// </summary>
        private bool? DropWaterJudge(bool over, float dt)
        {
            if (_water == null) return null;
            if (_water.Kind == DropFlowKind.Snow)
            {
                // Kar: görevler bitince kazanç; buz sınıra varınca ya da grup kalmayınca (görevler eksik) kayıp.
                if (DropSnowFrozen >= _snowLimit) { DropLose(); return false; }
                if (DropGoalsDone) { DropWin(); return false; }
                if (!over) return true;
                DropLose();
                return false;
            }
            // 2026-12-06 (kullanıcı: "boşalma yüzdesine ulaşıldığında önce kalan tümü tahtadan boşalsın sonra bölüm kazanılsın"):
            // görev tamam → vana kapanır, bölüm kazanılır; kalan malzeme kutlamada dibe çöker (DropWaterSettleTick).
            if (_waterFlushT >= 0f) return true;
            if (WaterGoalMet) { DropWaterFlushStart(); return true; }
            if (!over) { _waterSettle = 0f; return true; }
            _waterSettle += dt;
            if (_water.Draining || (_water.Moving && _waterSettle < 8f)) return true;
            DropLose();
            return false;
        }
    }
}
