using System.Collections.Generic;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-05 blok indirme kaydırma (kullanıcı: "taşları dokunarak patlatma değilde kaydırarak grup yapma patlatma oyununa
    /// dönüştüreceğiz"): iki komşu üst taşın yer değiştirme animasyonu. Geçerli değişimde taşlar hücrelerini gerçekten değiştirir (tahta
    /// verisiyle aynı anda; aynalama yeniden doğurmaz) ve hafif yayla yerlerine kayar; geçersizde yarı yola gidip geri döner.
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        /// <summary>Yer değiştirme süresi (sn); geçersiz değişimde gidip gelme bunun 1,4 katı.</summary>
        public const float SwapTime = 0.2f;

        private struct SwapAnim { public StoneView3D Stone; public Vector3 Offset, Rest; public float T, Dur, Sign; public bool Back; }
        private readonly List<SwapAnim> _swaps = new List<SwapAnim>();

        /// <summary>Hücre (ra,ca) ile (rb,cb) üst taşlarını kaydırır. commit: taşlar yer değiştirir; değilse gidip geri döner.</summary>
        public void SwapStones(int ra, int ca, int rb, int cb, bool commit)
        {
            if (_rows <= 0) return;
            int ia = ra * _cols + ca, ib = rb * _cols + cb;
            if (ia < 0 || ib < 0 || ia >= _cells.Length || ib >= _cells.Length) return;
            var la = _cells[ia];
            var lb = _cells[ib];
            if (la.Count == 0 || lb.Count == 0) return;
            SwapFinish();
            int ka = la.Count - 1, kb = lb.Count - 1;
            var sa = la[ka];
            var sb = lb[kb];
            Vector3 d = _cellRoots[ib].localPosition - _cellRoots[ia].localPosition; // a → b
            var s = S;
            if (commit)
            {
                la[ka] = sb;
                lb[kb] = sa;
                sa.transform.SetParent(_cellRoots[ib], false);
                sb.transform.SetParent(_cellRoots[ia], false);
                var restA = new Vector3(0f, kb * s.LayerStep, 0f); // sa artık b'de
                var restB = new Vector3(0f, ka * s.LayerStep, 0f);
                sa.transform.localPosition = restA - d;
                sb.transform.localPosition = restB + d;
                sa.Place(rb, cb, kb, sa.Color);
                sb.Place(ra, ca, ka, sb.Color);
                _swaps.Add(new SwapAnim { Stone = sa, Offset = -d, Rest = restA, Dur = SwapTime, Sign = 1f });
                _swaps.Add(new SwapAnim { Stone = sb, Offset = d, Rest = restB, Dur = SwapTime, Sign = -1f });
                UpdateContact(ia);
                UpdateContact(ib);
            }
            else
            {
                _swaps.Add(new SwapAnim { Stone = sa, Offset = d, Rest = sa.transform.localPosition, Dur = SwapTime * 1.4f, Sign = 1f, Back = true });
                _swaps.Add(new SwapAnim { Stone = sb, Offset = -d, Rest = sb.transform.localPosition, Dur = SwapTime * 1.4f, Sign = -1f, Back = true });
            }
        }

        /// <summary>Bir hücrenin taş görünümlerini boş komşu hücreye kaydırır (özel taş sürüklenince taş onun yerine geçer).</summary>
        public void MoveStoneViews(int ra, int ca, int rb, int cb)
        {
            if (_rows <= 0) return;
            int ia = ra * _cols + ca, ib = rb * _cols + cb;
            if (ia < 0 || ib < 0 || ia >= _cells.Length || ib >= _cells.Length) return;
            var la = _cells[ia];
            var lb = _cells[ib];
            if (la.Count == 0 || lb.Count > 0) return;
            SwapFinish();
            Vector3 d = _cellRoots[ib].localPosition - _cellRoots[ia].localPosition;
            var s = S;
            for (int k = 0; k < la.Count; k++)
            {
                var st = la[k];
                lb.Add(st);
                st.transform.SetParent(_cellRoots[ib], false);
                var rest = new Vector3(0f, k * s.LayerStep, 0f);
                st.transform.localPosition = rest - d;
                st.Place(rb, cb, k, st.Color);
                _swaps.Add(new SwapAnim { Stone = st, Offset = -d, Rest = rest, Dur = SwapTime, Sign = 1f });
            }
            la.Clear();
            UpdateContact(ia);
            UpdateContact(ib);
        }

        public bool SwapAnimating => _swaps.Count > 0;

        private void SwapTick(float dt)
        {
            if (_swaps.Count == 0) return;
            float lift = S.LayerStep * 0.9f;
            for (int k = _swaps.Count - 1; k >= 0; k--)
            {
                var a = _swaps[k];
                a.T += dt;
                if (a.Stone == null) { _swaps.RemoveAt(k); continue; }
                float u = Mathf.Clamp01(a.T / a.Dur);
                Vector3 p;
                if (a.Back)
                {
                    // Yarı yola gidip geri gelir (biraz yaylanarak), hafif sallanır.
                    float g = Mathf.Sin(u * Mathf.PI) * 0.42f;
                    p = a.Rest + a.Offset * g + Vector3.up * lift * 0.5f * Mathf.Sin(u * Mathf.PI) * (a.Sign > 0 ? 1f : 0.4f);
                }
                else
                {
                    float e = u < 0.5f ? 2f * u * u : 1f - Mathf.Pow(-2f * u + 2f, 2f) * 0.5f;
                    // Biri komşusunun üstünden geçer (öne kalkar), öteki hafifçe altından.
                    p = a.Rest + a.Offset * (1f - e) + Vector3.up * lift * Mathf.Sin(u * Mathf.PI) * (a.Sign > 0 ? 1f : 0.25f);
                }
                a.Stone.transform.localPosition = p;
                if (u >= 1f) { a.Stone.transform.localPosition = a.Rest; _swaps.RemoveAt(k); continue; }
                _swaps[k] = a;
            }
        }

        private void SwapFinish()
        {
            foreach (var a in _swaps) if (a.Stone != null) a.Stone.transform.localPosition = a.Rest;
            _swaps.Clear();
        }
    }
}
