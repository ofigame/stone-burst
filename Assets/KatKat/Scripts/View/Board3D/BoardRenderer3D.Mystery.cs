using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-05 sürpriz taş (kullanıcı: "inen bloklarda taşlardan biri sürpriz bağımsız bir taş olacak. Taşların tamamı inip gruplar
    /// patladıktan sonra o taşlar bitişindeki taşlardan grup oluşturmayacak şekilde bir taşa bürünecek"): sürpriz taşın gövdesi
    /// gümüş-lila, üst yüzünde soru işaretli sedef kapak (taşla birlikte düşer, kayar). Bürünürken taş şişip yeni rengiyle oturur.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private Material _mysteryMat;

        public void SetMysteryStone(StoneView3D st, bool on)
        {
            if (st == null || st.Mystery == on && (!on || NaturalGems || st.MysteryCap != null && st.MysteryCap.enabled)) return;
            st.Mystery = on;
            var s = S;
            // 2026-12-07 (kullanıcı: "soru işaretini kaldır onun yerine boş hücre olsun. ama işlevi soru işaretiyle aynı olacak"): doğal
            // taşlarda kapak yok; sürpriz taş taşsız boş platform olarak görünür (NaturalMystery), bürünme aynı.
            if (on && !NaturalGems && st.MysteryCap == null)
            {
                st.MysteryCap = Quad(st.transform, "Mystery", s.StoneHeight + 0.035f, new Vector3(s.StoneWidth * 1.02f, 1f, s.StoneDepth * 1.02f));
                if (_mysteryMat == null) _mysteryMat = Mat(777, KatKat.View.MysteryArt.Tex(true), 3030);
                st.MysteryCap.sharedMaterial = _mysteryMat;
                Fade(st.MysteryCap, 1f);
            }
            if (st.MysteryCap != null) st.MysteryCap.enabled = on && !NaturalGems;
            NaturalMystery(st);
            st.SetShade(st.LastShade, s);
        }

        /// <summary>Tahtadaki sürpriz taşları modelle eşler (her gösterimde; değişiklik yoksa iş yapmaz).</summary>
        public void SyncMystery(BoardState b)
        {
            if (_rows <= 0 || b == null || b.Width != _cols || b.Height != _rows) return;
            for (int r = 0; r < _rows; r++)
                for (int c = 0; c < _cols; c++)
                {
                    var st = _cells[r * _cols + c];
                    if (st.Count == 0) continue;
                    var cell = b[c, r];
                    bool want = cell.Mystery && cell.Layers.Count > 0;
                    var top = st[st.Count - 1];
                    if (top.Mystery != want) SetMysteryStone(top, want);
                }
        }

        private struct Reveal { public int Cell; public float T; }
        private readonly List<Reveal> _reveals = new List<Reveal>();

        /// <summary>Sürpriz taş büründü: hücrenin taşı (yeni rengiyle yeniden doğduktan sonra) şişip oturur.</summary>
        public void MysteryReveal(int row, int col, float delay)
        {
            if (row < 0 || col < 0 || row >= _rows || col >= _cols) return;
            _reveals.Add(new Reveal { Cell = row * _cols + col, T = -delay });
        }

        private void RevealTick(float dt)
        {
            if (_reveals.Count == 0) return;
            var s = S;
            var baseScale = new Vector3(s.StoneWidth, s.StoneHeight, s.StoneDepth);
            for (int k = _reveals.Count - 1; k >= 0; k--)
            {
                var a = _reveals[k];
                a.T += dt;
                var st = _cells[a.Cell];
                if (a.T < 0f) { _reveals[k] = a; continue; }
                const float D = 0.42f;
                float u = Mathf.Clamp01(a.T / D);
                // Önce hafif büzülür, sonra şişip esneyerek oturur.
                float k1 = u < 0.25f ? Mathf.Lerp(1f, 0.82f, u / 0.25f) : 1f + Mathf.Sin((u - 0.25f) / 0.75f * Mathf.PI) * 0.22f * (1f - u * 0.5f);
                if (st.Count > 0) st[st.Count - 1].Visual.localScale = baseScale * k1;
                if (u >= 1f)
                {
                    if (st.Count > 0) st[st.Count - 1].Visual.localScale = baseScale;
                    _reveals.RemoveAt(k);
                    continue;
                }
                _reveals[k] = a;
            }
        }
    }
}
