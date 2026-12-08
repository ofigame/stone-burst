using System.Collections.Generic;
using KatKat.Board3D;
using KatKat.Core;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-05 blok indirme buz makinesi (kullanıcı: "İlk bölümlerde blokları dizme işi yarıya geldiğinde alttan 3 satırı buz makinası
    /// çıkacak ve donduracak. Üstleri buz kaplanacak. Blok inme bitince buzlara tıklanmayacak yakınıdaki patlamalar buzları çözecek").
    /// <para>Kurallar (kullanıcıyla netleşti): buz seviyeye göre 1–3 kat (<see cref="KatKat.Levels.LevelData.DropIce"/>, alttan satır
    /// satır); yalnız bitişik dokunuş patlaması bir kat kırar; patlayan rengin buz içinde aynı renkle devam eden zincirinin hepsi kırılır
    /// (RulesEngine); roket ve prizma buza işlemez; 4+ taşlık grup patlayınca rastgele buza uçan bir yetenek grubun büyüklüğüne göre
    /// buz kırar (8 kolonda 4→1, 5–6→4, 7–8→5, 9+→7; kolonla orantılı); bölüm için bütün buzun çözülmesi zorunlu. Donmuş taş düşmez.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Dondurma: taş sayısı etkin hücrelerin ya da en yüksek kolon kuyu yüksekliğinin bu oranına varınca.</summary>
        public const float DropIceAt = 0.5f;
        /// <summary>Eski buz yeteneği (4+ grup buza uçan yetenek); 2026-12-08'den beri kapalı.</summary>
        public static readonly bool DropIceSkill = false;

        private bool _iceFrozen;
        private int _iceFlying;

        private int[] DropIceRows => Drop3DActive ? _level?.DropIce : null;

        private void DropIceBegin()
        {
            _iceFrozen = false;
            _iceFlying = 0;
            _snowQueue.Clear();
            _snowPending.Clear();
            if (_snowLeft != null) Destroy(_snowLeft.gameObject);
            if (_snowRight != null) Destroy(_snowRight.gameObject);
            _snowLeft = _snowRight = null;
        }

        /// <summary>Tahtada kalan buzlu hücre sayısı.</summary>
        public int DropIceLeft
        {
            get
            {
                if (_session == null) return 0;
                var b = _session.State.Board;
                int n = 0;
                for (int i = 0; i < b.Count; i++) if (b[i].IceHitsRemaining > 0 && !b[i].BlockIce) n++; // bloktan gelen buz zorunlu değil
                return n;
            }
        }

        public bool DropIceFrozen => _iceFrozen;

        /// <summary>Blok oturunca: dizme yarıyı geçtiyse buz makinesi alt satırları dondurur (bir kez).</summary>
        private void DropIceCheck()
        {
            var rows = DropIceRows;
            if (rows == null || rows.Length == 0 || _iceFrozen) return;
            var s = _session.State;
            if (s.DropFilled) return;
            var b = s.Board;
            int active = 0;
            for (int i = 0; i < b.Count; i++) if (b[i].Active) active++;
            // Yarı: taşlar etkin hücrelerin yarısını doldurdu ya da en yüksek kolon kuyunun yarısına vardı (dizme tepeye varmadan
            // her zaman gelir).
            int top = b.Height;
            for (int y = 0; y < b.Height && top == b.Height; y++)
                for (int x = 0; x < b.Width; x++) if (b[x, y].Layers.Count > 0) { top = y; break; }
            bool half = DropBlocks.Stones(b) >= active * DropIceAt || b.Height - top >= b.Height * DropIceAt;
            if (!half) return;
            DropFreeze();
        }

        /// <summary>
        /// 2026-12-05 (kullanıcı: "Buzlanma bloklar inerken en alt sağ ve sol dipteki hücrede olan kar püskürtme roketinden çıksın kar
        /// püskürtsün o kar süzülerek hücrelere düşsün ve bloklar inerken kar kademe kademe buzlansın"; "hücreye henüz taş gelmediyse
        /// orası kar olsun taş gelince animasyonla kar taşın oturmasıyla havalansın ve taşın üstünü kaplasın sonra aşama aşama
        /// buzlansın"; "Bloklar kendi temposunda inmeye devam etsin"): alt köşe hücrelerinde iki kar topu belirir; alt
        /// <see cref="DropIceRows"/> satırının her hücresine (yakın köşeden ortaya, alttan yukarı) bir kar tanesi süzülür. Konduğunda
        /// hücrede taş varsa taş donar (kar örtüsü → kademeli buz); yoksa zeminde kar yığını bekler, taş oturunca donar. Akış durmaz.
        /// Zamanlama oyun saatiyle (<see cref="DropSnowTick"/>), çizimler yalnız görüntü.
        /// </summary>
        public void DropFreeze()
        {
            var rows = DropIceRows;
            if (rows == null || _iceFrozen) return;
            _iceFrozen = true;
            var b = _session.State.Board;
            _snowQueue.Clear();
            _snowPending.Clear();
            _snowClock = 0f;
            int w = b.Width;
            for (int k = 0; k < rows.Length && k < b.Height; k++)
            {
                int y = b.Height - 1 - k;
                for (int x = 0; x < w; x++)
                {
                    if (!b[x, y].Active || !DropIceMask(_level.DropIceShape, x, k, w, rows.Length, IceSeed)) continue;
                    float d = Mathf.Min(x, w - 1 - x) + k * 0.8f;
                    float at = SnowFirst + d * SnowGap + (float)_dropRng.NextDouble() * 0.06f;
                    _snowQueue.Add(new SnowDrop { Cell = b.Index(x, y), Hits = Mathf.Max(1, rows[k]), Launch = at, Land = at + SnowFlight });
                }
            }
            _snowQueue.Sort((p, q) => p.Launch.CompareTo(q.Launch));
            _snowEnd = _snowQueue.Count > 0 ? _snowQueue[_snowQueue.Count - 1].Land + 0.35f : 0f;
            if (Board3DBridge.IsOn)
            {
                var br = Board3DBridge.Instance;
                float cell = DropCellWorld();
                Vector3 l = br.CellWorld(0, b.Height - 1), r = br.CellWorld(w - 1, b.Height - 1);
                l.z = r.z = -1f;
                _snowLeft = KatKat.View.SnowMachine.Spawn(l, cell * 1.35f, -32f);
                _snowRight = KatKat.View.SnowMachine.Spawn(r, cell * 1.35f, 32f);
            }
            _hud.ShowToast(Loc.T("drop.ice.freeze"));
            _sound.Play(Sfx.ClipOpen, 0, 0.8f);
            Haptics.Light();
        }

        private int IceSeed { get { int h = 17; if (_level?.Id != null) foreach (char ch in _level.Id) h = h * 31 + ch; return h & 0x7fffffff; } }

        /// <summary>Testler: bölümün buz biçimi ve tohumu.</summary>
        public string DropIceShapeNow => _level?.DropIceShape;
        public int DropIceSeedNow => IceSeed;

        /// <summary>
        /// 2026-12-05 (kullanıcı: "Kar 3 satırı kaplamak zorunda değil kimi bölümde merdiven yapabilir kiminde piramit kiminde
        /// dağınık"): alttan <paramref name="k"/>. satırın <paramref name="x"/> sütunu buzlanır mı (<paramref name="depth"/> donan
        /// satır sayısı). rows: hepsi; stairs/stairsR: sütun yüksekliği soldan/sağdan 1'den depth'e çıkar; pyramid: ortada depth, kenara
        /// doğru 1; scatter: her satırda yaklaşık yarısı, alt satır daha dolu, tohuma göre sabit (her satırda en az iki hücre).
        /// </summary>
        public static bool DropIceMask(string shape, int x, int k, int width, int depth, int seed)
        {
            if (k < 0 || k >= depth || x < 0 || x >= width) return false;
            switch (shape)
            {
                case "stairs":
                case "stairsR":
                {
                    int c = shape == "stairs" ? x : width - 1 - x;
                    int h = 1 + c * depth / width;
                    return k < h;
                }
                case "pyramid":
                {
                    float mid = (width - 1) * 0.5f;
                    float dist = Mathf.Abs(x - mid) / Mathf.Max(0.5f, mid + 0.5f); // 0 orta … ~1 kenar
                    int h = Mathf.Clamp(depth - Mathf.FloorToInt(dist * depth), 1, depth);
                    return k < h;
                }
                case "scatter":
                {
                    float p = k == 0 ? 0.6f : k == 1 ? 0.5f : 0.4f;
                    // Satırın iki hücresi her zaman, bir hücresi hiç; kalanı olasılıkla.
                    int a = (int)(ScatterHash(seed, k, 1) * width), b2 = (a + 1 + (int)(ScatterHash(seed, k, 2) * Mathf.Max(1, width / 2 - 1))) % width;
                    if (x == a || x == b2) return true;
                    int gap = (a + width / 2) % width; // her satırda en az bir boşluk (dağınık görünsün)
                    if (x == gap) return false;
                    return ScatterHash(seed, k, 10 + x) < p;
                }
                default:
                    return true;
            }
        }

        private static float ScatterHash(int seed, int k, int i)
        {
            uint h = (uint)(seed * 374761393 + k * 668265263 + i * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65536f;
        }

        /// <summary>Kar topunun ilk atışı (sn), komşu hücreler arası atış aralığı (sn) ve kar tanesinin uçuşu (sn).</summary>
        public const float SnowFirst = 0.45f, SnowGap = 0.2f, SnowFlight = 1.05f;

        private struct SnowDrop
        {
            public int Cell, Hits;
            public float Launch, Land;
            public bool Launched;
        }

        private readonly List<SnowDrop> _snowQueue = new List<SnowDrop>();
        private readonly Dictionary<int, int> _snowPending = new Dictionary<int, int>();
        private float _snowClock, _snowEnd;
        private KatKat.View.SnowMachine _snowLeft, _snowRight;

        /// <summary>Kar yağışı sürüyor mu (kuyrukta düşmemiş tane var).</summary>
        public bool DropSnowBusy => _snowQueue.Count > 0;

        /// <summary>Hücrede taşını bekleyen kar var mı.</summary>
        public bool DropSnowPendingAt(int x, int y) => _session != null && _snowPending.ContainsKey(_session.State.Board.Index(x, y));

        private float DropCellWorld()
        {
            var br = Board3DBridge.Instance;
            return Mathf.Abs(br.CellWorld(1, 0).x - br.CellWorld(0, 0).x);
        }

        /// <summary>Oyun saatiyle kar taneleri atılır ve konar; iş bitince kar topları gider.</summary>
        private void DropSnowTick(float dt)
        {
            if (_snowQueue.Count == 0 && _snowLeft == null && _snowRight == null) return;
            _snowClock += dt;
            var b = _session.State.Board;
            bool on = Board3DBridge.IsOn;
            for (int i = 0; i < _snowQueue.Count; i++)
            {
                var q = _snowQueue[i];
                if (!q.Launched && _snowClock >= q.Launch)
                {
                    q.Launched = true;
                    _snowQueue[i] = q;
                    if (on) LaunchFlake(q.Cell, i);
                }
                if (_snowClock < q.Land) continue;
                SnowLand(q.Cell, q.Hits);
                _snowQueue.RemoveAt(i);
                i--;
            }
            if (_snowQueue.Count == 0 && _snowClock >= _snowEnd) SnowMachinesLeave();
        }

        private void LaunchFlake(int cell, int seed)
        {
            var b = _session.State.Board;
            var br = Board3DBridge.Instance;
            int x = b.X(cell), y = b.Y(cell);
            var m = x < b.Width / 2f - 0.01f ? _snowLeft : _snowRight;
            if (m == null) m = _snowLeft != null ? _snowLeft : _snowRight;
            float c = DropCellWorld();
            var to = br.CellWorld(x, y);
            to.z = -1f;
            var from = m != null ? m.Muzzle : to + Vector3.up * c;
            m?.Shoot();
            KatKat.View.SnowFlake.Launch(from, to, c * 0.42f, SnowFlight, null, seed * 31 + cell);
            // Süs taneleri: alt bölgeye savrulan, yoğunluk veren küçük taneler.
            for (int j = 0; j < 2; j++)
            {
                var near = to + new Vector3(((float)_dropRng.NextDouble() - 0.5f) * c * 2.2f, ((float)_dropRng.NextDouble() - 0.3f) * c * 1.5f, 0f);
                KatKat.View.SnowFlake.Launch(from, near, c * (0.16f + 0.12f * (float)_dropRng.NextDouble()), SnowFlight * (0.85f + 0.3f * (float)_dropRng.NextDouble()), null, seed * 97 + j);
            }
            if (seed % 3 == 0) _sound.PlayStonePop(0.25f);
        }

        /// <summary>Kar tanesi hücreye kondu: taş varsa donar, yoksa kar yığını taşını bekler.</summary>
        private void SnowLand(int cell, int hits)
        {
            var b = _session.State.Board;
            var c = b[cell];
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            int x = b.X(cell), y = b.Y(cell);
            if (c.Layers.Count > 0)
            {
                if (c.IceHitsRemaining <= 0)
                {
                    c.IceHitsRemaining = hits; c.BlockIce = false;
                    r?.SnowCover(y, x, hits);
                }
                return;
            }
            if (_session.State.DropTotal > 0) return; // patlatma aşaması: boş hücre kar tutmaz
            _snowPending[cell] = hits;
            r?.SetSnowPile(y, x, true);
        }

        /// <summary>Taş oturdu (<see cref="Land"/>): hücrede kar bekliyorsa kar havalanır, taşı örter ve kademe kademe donar.</summary>
        private void DropSnowLanded(int x, int y)
        {
            if (_snowPending.Count == 0) return;
            var b = _session.State.Board;
            int cell = b.Index(x, y);
            if (!_snowPending.TryGetValue(cell, out int hits)) return;
            _snowPending.Remove(cell);
            b[cell].IceHitsRemaining = hits; b[cell].BlockIce = false;
            if (!Board3DBridge.IsOn) return;
            var br = Board3DBridge.Instance;
            br.Renderer.PuffSnowPile(y, x);
            br.Renderer.SnowCover(y, x, hits, 0.08f);
            var at = br.CellWorld(x, y);
            at.z = -1f;
            KatKat.View.SnowFx.Puff(at, DropCellWorld());
            Haptics.Light();
        }

        /// <summary>Patlatma aşaması başladı: düşmemiş taneler hemen konar, taşsız kalan kar erir, kar topları gider.</summary>
        private void DropSnowEnd()
        {
            foreach (var q in _snowQueue) SnowLand(q.Cell, q.Hits);
            _snowQueue.Clear();
            var b = _session.State.Board;
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            foreach (int cell in _snowPending.Keys) r?.SetSnowPile(b.Y(cell), b.X(cell), false);
            _snowPending.Clear();
            SnowMachinesLeave();
        }

        private void SnowMachinesLeave()
        {
            if (_snowLeft != null) _snowLeft.Leave();
            if (_snowRight != null) _snowRight.Leave();
            _snowLeft = _snowRight = null;
        }

        /// <summary>3D buz kapaklarını durumla eşler (kırılan katlar sarsılır, biten kapak kaybolur).</summary>
        private void DropIceShow()
        {
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            if (r == null || _session == null) return;
            var b = _session.State.Board;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    int want = b[x, y].IceHitsRemaining;
                    if (r.IceAt(y, x) != want) r.SetIce(y, x, want);
                }
        }

        /// <summary>
        /// Dokunuş patlamasından sonra: 4+ taşlık grup buzlu tahtada buza uçan yetenek çıkarır (kullanıcı: "Rasgele uçacak konduğu
        /// alanda patlayan grubun büyüklüğüne göre etki edecek").
        /// </summary>
        private void DropIceAfterPop(List<int> group)
        {
            _board.Later(260f, DropIceShow);
            // 2026-12-08 (kullanıcı: "Buzlar tıpkı kasalar gibi olacak"): buza ayrı uçan yetenek yok; büyük grubun yarım roketi kasa gibi
            // buza da gider (DropCrateLaunch). Aşağısı yalnız DropIceSkill açıkken (kapalı).
            if (!DropIceSkill || group == null || group.Count < 4 || DropIceLeft == 0) return;
            var b = _session.State.Board;
            int hits = DropIceSkillHits(group.Count, b.Width);
            // Hedef: rastgele buzlu hücre (havadaki yeteneklerin henüz kırmadığı).
            var cand = new List<int>();
            for (int i = 0; i < b.Count; i++) if (b[i].IceHitsRemaining > 0) cand.Add(i);
            int target = cand[_dropRng.Next(cand.Count)];
            if (!Board3DBridge.IsOn) { DropIceSkillLand(target, hits); return; }
            var br = Board3DBridge.Instance;
            var from = Vector3.zero;
            foreach (int i in group) from += br.CellWorld(b.X(i), b.Y(i));
            from /= group.Count;
            var to = br.CellWorld(b.X(target), b.Y(target));
            float cell = Mathf.Abs(br.CellWorld(1, 0).x - br.CellWorld(0, 0).x);
            from.z = to.z = -1f;
            _iceFlying++;
            KatKat.View.IceSkillFly.Launch(from, to, cell * 0.8f, 0.22f, () =>
            {
                _iceFlying = Mathf.Max(0, _iceFlying - 1);
                if (_session == null || !Drop3DActive) return;
                DropIceSkillLand(target, hits);
            });
        }

        /// <summary>Yeteneğin kırdığı buz katı: 8 kolonda 4→1, 5–6→4, 7–8→5, 9+→7; kolon sayısıyla orantılı.</summary>
        public static int DropIceSkillHits(int groupSize, int columns)
        {
            int baseHits = groupSize >= 9 ? 7 : groupSize >= 7 ? 5 : groupSize >= 5 ? 4 : groupSize >= 4 ? 1 : 0;
            if (baseHits == 0) return 0;
            return Mathf.Max(1, Mathf.FloorToInt(baseHits * columns / 8f + 0.5f));
        }

        /// <summary>
        /// Konduğu hücreden en yakın buzlu hücrelere doğru <paramref name="hits"/> kat kırar (kalın buz hakkın katı kadarını alır).
        /// Hedef bu arada çözüldüyse en yakın buzdan başlar.
        /// </summary>
        public void DropIceSkillLand(int target, int hits)
        {
            var s = _session.State;
            var b = s.Board;
            int tx = b.X(target), ty = b.Y(target);
            var ice = new List<int>();
            for (int i = 0; i < b.Count; i++) if (b[i].IceHitsRemaining > 0) ice.Add(i);
            ice.Sort((p, q) =>
            {
                int dp = Mathf.Abs(b.X(p) - tx) + Mathf.Abs(b.Y(p) - ty), dq = Mathf.Abs(b.X(q) - tx) + Mathf.Abs(b.Y(q) - ty);
                return dp != dq ? dp.CompareTo(dq) : p.CompareTo(q);
            });
            foreach (int i in ice)
            {
                if (hits <= 0) break;
                int take = Mathf.Min(hits, b[i].IceHitsRemaining);
                b[i].IceHitsRemaining -= take;
                hits -= take;
            }
            DropIceShow();
            _board.Sync(s);
            _sound.Play(Sfx.ClipOpen, 0, 0.7f);
            Haptics.Light();
            DropLoosen(); // çözülen taşın altı boşsa düşer
        }
    }
}
