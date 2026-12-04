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

        private bool _iceFrozen;
        private int _iceFlying;

        private int[] DropIceRows => Drop3DActive ? _level?.DropIce : null;

        private void DropIceBegin()
        {
            _iceFrozen = false;
            _iceFlying = 0;
        }

        /// <summary>Tahtada kalan buzlu hücre sayısı.</summary>
        public int DropIceLeft
        {
            get
            {
                if (_session == null) return 0;
                var b = _session.State.Board;
                int n = 0;
                for (int i = 0; i < b.Count; i++) if (b[i].IceHitsRemaining > 0) n++;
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

        /// <summary>Alttan <see cref="DropIceRows"/> satırındaki taşlar donar; buz alttan yukarı satır satır yayılır.</summary>
        public void DropFreeze()
        {
            var rows = DropIceRows;
            if (rows == null || _iceFrozen) return;
            _iceFrozen = true;
            var b = _session.State.Board;
            var r = Board3DBridge.IsOn ? Board3DBridge.Instance.Renderer : null;
            for (int k = 0; k < rows.Length && k < b.Height; k++)
            {
                int y = b.Height - 1 - k;
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b[x, y];
                    if (!c.Active || c.Layers.Count == 0) continue;
                    c.IceHitsRemaining = Mathf.Max(1, rows[k]);
                    r?.SetIce(y, x, c.IceHitsRemaining, 0.12f + k * 0.16f + x * 0.015f);
                }
            }
            _dropWait = Mathf.Max(_dropWait, 0.9f); // kısa duraklama: oyuncu ne olduğunu görür
            _hud.ShowToast(Loc.T("drop.ice.freeze"));
            _sound.Play(Sfx.ClipOpen, 0, 0.8f);
            Haptics.Light();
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
            if (group == null || group.Count < 4 || DropIceLeft == 0) return;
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
            KatKat.View.IceSkillFly.Launch(from, to, cell * 0.55f, 0.22f, () =>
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
