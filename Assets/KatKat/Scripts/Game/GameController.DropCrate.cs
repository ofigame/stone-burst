using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using KatKat.View;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-06 blok indirme kasaları (kullanıcı: "taşların yerine konan ve yakınındaki patlama ile kırılan bir kasa"; "kasalar
    /// yakınındaki patlama ile ve büyük grupların patlaması ile kırılacaklar. roket çıkan gruptan, roketin yarısı rasgele bir kasaya uçarak
    /// gidecek ve 1 kasa kıracak, çift roket çıkınca 2 kasa kıracak. prizma çıkınca rasgele 3 kasaya prizma efektiyle gidecek"; "tek vuruş
    /// verecek"; "Normal kasayla başlar, seviye ilerler alt zırh üst normal olur, seviye daha da ilerler komple zırh kasa olur").
    /// <para>Bölüm, tahtanın dibinde kasa dizilimiyle başlar (V vadisi, sola/sağa yaslı merdiven, piramit); test bölümlerinde açılışta
    /// seçilir. Altı boşalan kasa aşağı iner (2026-12-06); yanında patlama ya da roket satırı bir vuruş verir (motor). Roket/prizma doğunca yarım roket/prizma rastgele
    /// kasalara uçar ve varınca bir vuruş verir.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Testler: açılış seçimi yerine bu dizilim (0 kasa yok … 4 piramit). null: test bölümünde seçim kartı açılır.</summary>
        public static int? DropCrateLayoutOverride;

        private bool _cratePicking;
        private int _crateStrikes;
        private MoveResult _crateSeen;

        public static readonly string[] CrateLayoutNames = { "Kasa yok", "V vadisi", "Sola yaslı merdiven", "Sağa yaslı merdiven", "Piramit" };

        /// <summary>Uçan yarım roket/prizma sayısı (varana dek kendiliğinden patlama bekler).</summary>
        public int DropCrateStrikes => _crateStrikes;

        /// <summary>Açılış: dizilim seçimi (test bölümünde kart) ya da hazır taş sıraları.</summary>
        private void DropCrateBegin(int lv)
        {
            _cratePicking = false;
            _crateStrikes = 0;
            _crateSeen = null;
            _crateNoSnow = false;
            _crateIncoming.Clear();
            if (!DropSwapPlay) return;
            if (_level != null && (_level.DropSnake > 0 || _level.DropWorker > 0)) { DropStartRows(); return; } // yılan bölümünde kasa dizilimi seçimi yok
            if (_level != null && _level.DropMap != null && _level.DropMap.Length > 0) { DropMapApply(_level.DropMap); return; }
            if (_level != null && _level.DropLevel > 0) { DropStartRows(); return; } // ana bölüm: dizilim dosyada, seçim kartı yok
            if (DropCrateLayoutOverride.HasValue) { DropCrateApply(DropCrateLayoutOverride.Value, lv); return; }
            _cratePicking = true;
            // Seçim beklerken bölüm dosyasının açılış taşları görünmesin.
            var b0 = _session.State.Board;
            for (int i = 0; i < b0.Count; i++) { b0[i].Layers.Clear(); b0[i].Mystery = false; }
            _board.Sync(_session.State);
            _hud.ShowCratePicker("Kasa dizilimi", CrateLayoutNames, k => { _cratePicking = false; DropCrateApply(k, lv); });
        }

        /// <summary>Dizilimi tahtaya yazar (0: kasa yok, grup kurmayan iki hazır sıra).</summary>
        public void DropCrateApply(int layout, int lv)
        {
            var b = _session.State.Board;
            if (layout <= 0) { DropStartRows(); return; }
            // Kasalı bölümde kar yağmaz; CrateSnowLevel ve sonrasında (ileri seviye) kar kasayla birlikte olabilir.
            if (lv < CrateSnowLevel && _level != null && FlowKind(_level.DropFlow) == DropFlowKind.Snow && !_crateNoSnow)
            {
                _crateNoSnow = true;
                DropWaterBegin();
            }
            for (int i = 0; i < b.Count; i++) { b[i].Layers.Clear(); b[i].Mystery = false; b[i].Crate = 0; b[i].CrateKind = 0; }
            int w = b.Width;
            for (int x = 0; x < w; x++)
            {
                int h = CrateHeight(layout, x, w);
                for (int k = 0; k < h; k++)
                {
                    int y = b.Height - 1 - k;
                    if (y < 0 || !b[x, y].Active) continue;
                    // Zırh kolon sayısına göre (15 bölüm): 7–8 kolon ahşap, 9–10 kolon alttaki iki sıra çelik, 11 kolon hepsi çelik.
                    bool steel = lv >= 13 || lv >= 7 && k < 2;
                    b[x, y].Crate = steel ? 2 : 1;
                    b[x, y].Layers.Add(CrateStone(b, x, y));
                }
            }
            // 2026-12-06 (kullanıcı: "8 kolonlu tahtada boşta kalan en alt 2 sırayı taş yap. 10 kolonlu tahtada ... 3 sıra ... 12 kolonda
            // 4 satır ... kasada olsa boşta olsa en alttaki belirttiğim sayıdaki satırlarda boş olanları taş doldur"): dipteki
            // CrateFloorRows satırın kasasız boş hücrelerine sıra kurmayan taş.
            int rows = CrateFloorRows(w);
            for (int k = 0; k < rows; k++)
            {
                int y = b.Height - 1 - k;
                if (y < 0) break;
                for (int x = 0; x < w; x++)
                {
                    if (!b[x, y].Active || b[x, y].Crate > 0 || b[x, y].Layers.Count > 0) continue;
                    b[x, y].Layers.Add(CrateStone(b, x, y));
                }
            }
            _board.Sync(_session.State);
        }

        /// <summary>2026-12-07 bölüm dosyasındaki dizilim (<see cref="KatKat.Levels.LevelData.DropMap"/>): satırlar tahtanın dibine hizalanır.
        /// Kasa ve buzlu hücrelere de dört komşusundan farklı renkte taş konur.</summary>
        private void DropMapApply(string[] map)
        {
            var b = _session.State.Board;
            for (int i = 0; i < b.Count; i++) { b[i].Layers.Clear(); b[i].Mystery = false; b[i].Crate = 0; b[i].CrateKind = 0; b[i].CrateFixed = false; b[i].IceHitsRemaining = 0; b[i].BlockIce = false; }
            CageMapReset();
            int off = b.Height - map.Length;
            for (int r = map.Length - 1; r >= 0; r--)
            {
                int y = off + r;
                if (y < 0) break;
                string row = map[r] ?? "";
                for (int x = 0; x < b.Width && x < row.Length; x++)
                {
                    char ch = row[x];
                    if (ch == 'G' && b[x, y].Active) { CageMapMark(b, x, y); continue; } // 2026-12-11 buzlu kafes hücresi
                    if (ch == '.' || !b[x, y].Active) continue;
                    if (ch >= '0' && ch <= '5') { b[x, y].Layers.Add((LayerColor)(ch - '0')); continue; } // 2026-12-13 elle bölüm: o renkte hazır taş
                    if (ch == 'w') b[x, y].Crate = 1;
                    else if (ch == 's') b[x, y].Crate = 2;
                    else if (ch == 'W' || ch == 'S') { b[x, y].Crate = ch == 'S' ? 2 : 1; b[x, y].CrateFixed = true; } // ortadaki sabit kasa
                    else if (ch == 'c' || ch == 'k') { b[x, y].Crate = ch == 'k' ? 2 : 1; b[x, y].IceHitsRemaining = 1; } // 2026-12-08 buzlu ahşap/çelik kasa
                    else if (ch == 'i') b[x, y].IceHitsRemaining = 1;
                    else if (ch == 'I') b[x, y].IceHitsRemaining = 2;
                    else if (ch == 'x' || ch == 'y') // 2026-12-13 Kristal Kaya (4 vuruş) / Katmanlı Kaya (3 vuruş)
                    {
                        b[x, y].CrateKind = ch == 'x' ? CellState.CrateKindCrystal : CellState.CrateKindLayer;
                        b[x, y].Crate = CellState.CrateKindHits(b[x, y].CrateKind);
                    }
                    b[x, y].Layers.Add(CrateStone(b, x, y));
                }
            }
            _board.Sync(_session.State);
            DropIceShow();
            _board.Later(120f, DropIceShow); // 3D tahta kurulumu bitince buz kapakları
        }

        /// <summary>Dipte taşla doldurulan satır sayısı: 8 kolon 2, 10 kolon 3, 12 kolon 4 (en az 1).</summary>
        public static int CrateFloorRows(int w) => Mathf.Max(1, w / 2 - 2);

        /// <summary>Bu bölümden itibaren kasalı bölümde de kar yağabilir (ileri seviye).</summary>
        public const int CrateSnowLevel = 13;

        private bool _crateNoSnow;
        public bool DropCrateNoSnow => _crateNoSnow;

        /// <summary>Kasanın altındaki ya da dipteki taş: dört komşusundan farklı renk (açılınca hemen sıra kurmasın).</summary>
        private LayerColor CrateStone(BoardState b, int x, int y)
        {
            var pool = new List<LayerColor>();
            foreach (var c in _dropPalette)
            {
                bool clash = false;
                for (int d = 0; d < 4 && !clash; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    clash = b.InBounds(nx, ny) && b[nx, ny].Layers.Count > 0 && b[nx, ny].Top == c;
                }
                if (!clash) pool.Add(c);
            }
            if (pool.Count == 0) pool.AddRange(_dropPalette);
            return pool[_dropRng.Next(pool.Count)];
        }

        /// <summary>
        /// En yüksek kasa sütunu: 2026-12-06 (kullanıcı: "10 kolonlu bölümde kasa yüksekliği 7 satır olsun, 12 kolonda 9 hücre"): 10+ kolonda
        /// genişlik − 3 (10 → 7, 12 → 9); daha dar tahtada 5.
        /// </summary>
        public static int CrateMaxHeight(int w) => w >= 10 ? w - 3 : 5;

        /// <summary>Sütundaki kasa yüksekliği (tahta genişliğine göre).</summary>
        public static int CrateHeight(int layout, int x, int w)
        {
            // 2026-12-06 (kullanıcı: "7 kolonlu bölümde kasa satır sayısı -1 olsun"): 7 ve daha dar tahtada her sütun bir sıra alçak.
            int h = CrateHeightRaw(layout, x, w);
            return w <= 7 ? Mathf.Max(0, h - 1) : h;
        }

        private static int CrateHeightRaw(int layout, int x, int w)
        {
            int H = CrateMaxHeight(w);
            float mid = (w - 1) * 0.5f;
            // Ortadan uzaklık (çift genişlikte ortadaki iki sütun 0).
            int d = Mathf.FloorToInt(Mathf.Abs(x - mid) + 0.01f);
            int dMax = Mathf.FloorToInt(mid + 0.01f);
            switch (layout)
            {
                case 1: // V vadisi: kenarlar H, orta 1
                    if (dMax <= 0) return 1;
                    return Mathf.Clamp(1 + Mathf.FloorToInt(d * (H - 1f) / dMax + 0.5f), 1, H);
                case 2: return Mathf.Max(0, H - x); // sola yaslı merdiven H, H-1, … 1
                case 3: return Mathf.Max(0, H - (w - 1 - x)); // sağa yaslı 1 … H
                case 4:
                {
                    // 10+ kolon: tepesi H olan, her sütunda 2 alçalan piramit; dar tahtada 7/3/1.
                    if (w >= 10) return Mathf.Max(0, H - 2 * d);
                    int s0 = (w - 7) / 2;
                    int k = x - s0;
                    if (k < 0 || k >= 7) return 0;
                    return k == 3 ? 3 : k >= 2 && k <= 4 ? 2 : 1;
                }
            }
            return 0;
        }

        /// <summary>Patlama sonrası: yeni doğan roket/prizma kasalara yarım roket/prizma gönderir (roket 1, prizma 3).</summary>
        private void DropCrateAfterPop()
        {
            var r = _lastResult;
            if (r == null || r == _crateSeen || r.SpecialCreated == SpecialKind.None) return;
            _crateSeen = r;
            var b = _session.State.Board;
            int from = b.Index(r.SpecialCreatedAt.X, r.SpecialCreatedAt.Y);
            DropCrateLaunch(from, r.SpecialCreated, r.SpecialCreated == SpecialKind.Rainbow ? 3 : 1);
        }

        private readonly Dictionary<int, int> _crateIncoming = new Dictionary<int, int>();

        /// <summary>Rastgele <paramref name="count"/> farklı kasaya uçuş (kalan vuruşu gelen uçuşlarla dolmuş kasalar atlanır).</summary>
        private void DropCrateLaunch(int from, SpecialKind kind, int count)
        {
            var b = _session.State.Board;
            var cand = new List<int>();
            for (int i = 0; i < b.Count; i++)
            {
                _crateIncoming.TryGetValue(i, out int inc);
                // 2026-12-08 (kullanıcı: "Büyük grup patlamalarından kasaya giden yarım roket buzada gider"): hedef kasa ya da buzlu taş.
                if (b[i].Active && b[i].Crate + b[i].IceHitsRemaining > inc) cand.Add(i); // buzlu kasa: önce buz, sonra kasa
            }
            if (cand.Count == 0 && CageLaunch(from, kind, count)) return; // kasa yoksa buzlu kafese
            var br = Board3DBridge.IsOn ? Board3DBridge.Instance : null;
            bool prism = kind == SpecialKind.Rainbow;
            for (int n = 0; n < count && cand.Count > 0; n++)
            {
                int pick = cand[_dropRng.Next(cand.Count)];
                cand.Remove(pick);
                _crateIncoming.TryGetValue(pick, out int inc0);
                _crateIncoming[pick] = inc0 + 1;
                _crateStrikes++;
                int target = pick;
                if (br == null || KatKat.UI.Motion.Reduced) { DropCrateHit(target); continue; }
                var p0 = br.CellWorld(b.X(from), b.Y(from));
                var p1 = br.CellWorld(b.X(target), b.Y(target));
                float cell = _board.WorldCell;
                var sprite = prism ? SpecialArt.For(SpecialKind.Rainbow) : SpecialArt.HasV11 ? SpecialArt.Half(SpecialKind.RocketRow, 1) : SpecialArt.For(SpecialKind.RocketRow);
                float ang = prism ? 0f : Mathf.Atan2(p1.y - p0.y, p1.x - p0.x) * Mathf.Rad2Deg;
                Color trail = prism ? new Color(1f, 0.85f, 0.45f, 1f) : SpecialArt.RocketTint(Vector3.right);
                // 2026-12-06 (kullanıcı: "Prizmadan kasalara gidiş aşırı yavaş ve sanki oyun kasılıyormuş gibi oluyor"): kısa ve hızlı uçuş.
                float ms = 260f + Vector2.Distance(p0, p1) / Mathf.Max(1e-4f, cell) * 14f + n * 50f;
                if (prism)
                {
                    // 2026-12-06: prizma kendisi uçmaz; hücresinden kasaya altın şimşek çakar, kısa gecikmeyle vurur.
                    _board.BoltBetween(p0, p1, trail, 420f + n * 90f, 4001 + target * 131 + n, () => DropCrateHit(target));
                    _sound.Play(Sfx.Peel, 0, 0.5f);
                    continue;
                }
                _board.Booster.FlyIcon(sprite, ang, p0, p1, ms, cell * 0.55f, cell * 0.75f, 0.6f, 1.15f, DropFlyTrailRate, trail, true,
                    () => DropCrateHit(target));
                _sound.Play(Sfx.Peel, 0, 0.5f);
            }
        }

        /// <summary>2026-12-06: 3D kasa vuruş aldığında ses — kırılınca ahşap kırılma, çelik zırh düşüp ahşaba dönünce metal çınlama.</summary>
        private void DropHookCrateSound() => KatKat.Board3D.BoardRenderer3D.CrateBroke = (from, to, kind) =>
        {
            if (_sound == null) return;
            // 2026-12-13 (kullanıcı: "seste ekle kristal sesi"): Kristal Kaya açılınca taş çatlar ve kristal çınlar; her kristal
            // kırılışında çınlama bir ton yükselir. Katmanlı Kaya: taş çatlaması, altın çekirdek açılınca hafif çınlama.
            if (kind == CellState.CrateKindCrystal)
            {
                if (from >= 4) _sound.PlayV18("rock-crack", 0f, 0.9f);
                _sound.PlayV18("crystal-chime", (4 - from) * 2f, from >= 4 ? 0.8f : 0.65f);
                return;
            }
            if (kind == CellState.CrateKindLayer)
            {
                if (!_sound.PlayV18("rock-crack", (3 - from) * 1.5f, 0.9f)) _sound.Play(Sfx.Peel, 0, 0.8f);
                if (to == 1) _sound.PlayV18("crystal-chime", -5f, 0.4f);
                return;
            }
            string clip = to <= 0 ? "crate-break" : "crate-armor";
            if (!_sound.PlayV18(clip)) _sound.Play(Sfx.Peel, 0, 0.8f);
        };

        /// <summary>Uçan yarım roket/prizma kasaya vardı: bir vuruş; kırıldıysa üstündeki taşlar düşer.</summary>
        private void DropCrateHit(int target)
        {
            _crateStrikes = Mathf.Max(0, _crateStrikes - 1);
            if (_crateIncoming.TryGetValue(target, out int inc)) { if (inc <= 1) _crateIncoming.Remove(target); else _crateIncoming[target] = inc - 1; }
            if (_session == null) return;
            var b = _session.State.Board;
            if (target < 0 || target >= b.Count) return;
            // 2026-12-08: hedef bu arada temizlendiyse vuruş boşa gitmez, en yakın buza ya da kasaya geçer.
            if (b[target].IceHitsRemaining <= 0 && b[target].Crate <= 0)
            {
                int best = -1, bd = int.MaxValue;
                for (int i = 0; i < b.Count; i++)
                {
                    if (!b[i].Active || (b[i].IceHitsRemaining <= 0 && b[i].Crate <= 0)) continue;
                    int dd = Mathf.Abs(b.X(i) - b.X(target)) + Mathf.Abs(b.Y(i) - b.Y(target));
                    if (dd < bd) { bd = dd; best = i; }
                }
                if (best < 0) return;
                target = best;
            }
            if (b[target].IceHitsRemaining > 0)
            {
                // Buzlu taş ya da buzlu kasa: önce bir kat buz çözülür; tamamen çözülünce altı boşsa düşer.
                b[target].IceHitsRemaining--;
                _session.State.Score += Scoring.CoverHit;
                DropIceShow();
                _sound.Play(Sfx.ClipOpen, 0, 0.7f);
                Haptics.Light();
                if (b[target].IceHitsRemaining <= 0) DropLoosen();
                return;
            }
            if (b[target].Crate <= 0) return;
            if (Board3DBridge.IsOn) Board3DBridge.Instance.Renderer?.CrateHitNow(target);
            b[target].Crate--;
            if (b[target].Crate <= 0) b[target].CrateKind = 0;
            _session.State.Score += Scoring.CoverHit;
            if (!Board3DBridge.IsOn) _sound.Play(Sfx.Peel, 0, 0.8f); // 3D'de ses kasa görünümü kırılınca (DropHookCrateSound)
            Haptics.Light();
            if (b[target].Crate <= 0) DropLoosen();
        }
    }
}
