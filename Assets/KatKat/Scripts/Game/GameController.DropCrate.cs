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
    /// seçilir. Kasa düşmez; yanında patlama ya da roket satırı bir vuruş verir (motor). Roket/prizma doğunca yarım roket/prizma rastgele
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
            if (!DropSwapPlay) return;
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
            for (int i = 0; i < b.Count; i++) { b[i].Layers.Clear(); b[i].Mystery = false; b[i].Crate = 0; }
            int w = b.Width;
            for (int x = 0; x < w; x++)
            {
                int h = CrateHeight(layout, x, w);
                for (int k = 0; k < h; k++)
                {
                    int y = b.Height - 1 - k;
                    if (y < 0 || !b[x, y].Active) continue;
                    // Zırh seviyeye göre: 1–3 ahşap, 4–7 alttaki iki sıra çelik, 8+ hepsi çelik.
                    bool steel = lv >= 8 || lv >= 4 && k < 2;
                    b[x, y].Crate = steel ? 2 : 1;
                    b[x, y].Layers.Add(CrateStone(b, x, y));
                }
            }
            _board.Sync(_session.State);
        }

        /// <summary>Kasanın altındaki taş: sol ve alt komşusundan farklı renk (açılınca hemen sıra kurmasın).</summary>
        private LayerColor CrateStone(BoardState b, int x, int y)
        {
            var pool = new List<LayerColor>();
            foreach (var c in _dropPalette)
            {
                if (x > 0 && b[x - 1, y].Layers.Count > 0 && b[x - 1, y].Top == c) continue;
                if (y + 1 < b.Height && b[x, y + 1].Layers.Count > 0 && b[x, y + 1].Top == c) continue;
                pool.Add(c);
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
                if (b[i].Active && b[i].Crate > inc) cand.Add(i);
            }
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
                Color trail = prism ? new Color(1f, 0.85f, 0.45f, 1f) : SpecialArt.RowTint;
                float ms = 520f + Vector2.Distance(p0, p1) / Mathf.Max(1e-4f, cell) * 35f + n * 90f;
                _board.Booster.FlyIcon(sprite, ang, p0, p1, ms, cell * 0.55f, cell * 0.75f, prism ? 1.2f : 0.6f, prism ? 1.35f : 1.15f, 60f, trail, true,
                    () => DropCrateHit(target));
                _sound.Play(Sfx.Peel, 0, 0.5f);
            }
        }

        /// <summary>Uçan yarım roket/prizma kasaya vardı: bir vuruş; kırıldıysa üstündeki taşlar düşer.</summary>
        private void DropCrateHit(int target)
        {
            _crateStrikes = Mathf.Max(0, _crateStrikes - 1);
            if (_crateIncoming.TryGetValue(target, out int inc)) { if (inc <= 1) _crateIncoming.Remove(target); else _crateIncoming[target] = inc - 1; }
            if (_session == null) return;
            var b = _session.State.Board;
            if (target < 0 || target >= b.Count || b[target].Crate <= 0) return;
            b[target].Crate--;
            _session.State.Score += Scoring.CoverHit;
            _sound.Play(Sfx.Peel, 0, 0.8f);
            Haptics.Light();
            if (b[target].Crate <= 0) DropLoosen();
        }
    }
}
