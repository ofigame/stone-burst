using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 alternatif güzergâh görünümü (teknik belge §21): ana yolun bir şeridinden ayrılan, yükselen tahta yol;
    /// ayaklar, iki yanda halat korkuluk, çatal öncesi yön tabelası. Arazi ve süsler bu yolun altını boşaltır.
    /// </summary>
    public sealed partial class LaneRun
    {
        private const float BranchHalf = 0.9f;

        private void BuildBranches()
        {
            foreach (var b in _course.Branches) BuildBranch(b);
        }

        private void BuildBranch(RunBranch b)
        {
            var p = _pal; var tr = _track;
            float XC(float s) => LX(b.Lane) + b.Off(s);
            float YT(float s) => Mathf.Max(0.03f, b.Rise(s) + 0.03f);
            float a = b.S0 + 0.6f, e = b.S1 - 0.6f;
            // Tahta üst yüz (bantlar tahta tonları), yan kirişler.
            Ribbon("BranchDeck", a, e, 0.5f, s => tr.Point(s, XC(s) - BranchHalf, YT(s)), s => tr.Point(s, XC(s) + BranchHalf, YT(s)), p.Wood, false, 0.72f,
                Color.Lerp(p.Wood, p.Wood2, 0.55f), Tx.Wood, 0.6f, 0.16f);
            foreach (float side in new[] { -1f, 1f })
            {
                float sd = side;
                Ribbon("BranchSide", a, e, 0.5f,
                    s => tr.Point(s, XC(s) + sd * BranchHalf, sd < 0 ? YT(s) : YT(s) - 0.32f),
                    s => tr.Point(s, XC(s) + sd * BranchHalf, sd < 0 ? YT(s) - 0.32f : YT(s)), p.Wood2, true, 0f, default, Tx.Wood, 0.6f, 0.12f);
            }
            // Ayaklar ve korkuluk.
            var rope = Color.Lerp(p.Trunk, new Color(0.85f, 0.72f, 0.5f), 0.55f);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3? prevTop = null;
                for (float s = a + 1.5f; s <= e - 1.5f; s += 3f)
                {
                    float rise = b.Rise(s);
                    if (rise < 0.45f) { prevTop = null; continue; }
                    float x = XC(s) + side * (BranchHalf - 0.12f);
                    float g = GroundY(s, x);
                    float h = YT(s) - g + 0.05f;
                    if (h > 0.1f) PrimQ(PrimitiveType.Cylinder, "Post", tr.Point(s, x, g + h * 0.5f - 0.05f), new Vector3(0.2f, h * 0.5f, 0.2f), p.Wood2, null, Quaternion.identity);
                    PrimQ(PrimitiveType.Cylinder, "Post", tr.Point(s, x, YT(s) + 0.45f), new Vector3(0.12f, 0.45f, 0.12f), p.Wood2, null, Quaternion.identity);
                    var top = tr.Point(s, x, YT(s) + 0.86f);
                    if (prevTop.HasValue) Rope(prevTop.Value, top, 0.12f, 0.04f, rope);
                    prevTop = top;
                }
            }
            // Çatal tabelası: yol kenarında, güzergâhın ayrıldığı tarafta.
            float side0 = Mathf.Sign(b.Offset == 0f ? 1f : b.Offset);
            var sign = Root("BranchSign", b.S0 - 7f, side0 * (PathHalf + 0.9f), GroundY(b.S0 - 7f, side0 * (PathHalf + 0.9f)));
            Prim(PrimitiveType.Cylinder, "Post", new Vector3(0f, 0.9f, 0f), new Vector3(0.14f, 0.9f, 0.14f), p.Wood2, sign);
            var board = Box("Plank", new Vector3(side0 * 0.25f, 1.55f, 0f), new Vector3(1.1f, 0.34f, 0.08f), p.Wood, sign);
            board.localRotation = Quaternion.Euler(0f, 0f, 0f);
            Box("Arrow", new Vector3(side0 * 0.3f, 1.55f, -0.05f), new Vector3(0.6f, 0.08f, 0.03f), new Color(1f, 0.85f, 0.25f), sign);
            var tip = Box("Arrow", new Vector3(side0 * 0.58f, 1.55f, -0.05f), new Vector3(0.22f, 0.22f, 0.03f), new Color(1f, 0.85f, 0.25f), sign);
            tip.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        /// <summary>Nokta bir alternatif güzergâhın üstüne/yakınına düşüyor mu (süs yerleşimi için).</summary>
        private bool NearBranch(Vector3 at, float min)
        {
            foreach (var b in _course.Branches)
                for (float s = b.S0; s <= b.S1; s += 2f)
                {
                    var c = _track.Point(s, LX(b.Lane) + b.Off(s), 0f);
                    float dx = at.x - c.x, dz = at.z - c.z;
                    if (dx * dx + dz * dz < min * min) return true;
                }
            return false;
        }

        /// <summary>Arazi yüksekliğini güzergâh altında tabliyenin altında tutar (yanal uzaklığa göre yumuşak).</summary>
        private float BranchCut(Vector2 p, float s, float h)
        {
            foreach (var b in _course.Branches)
            {
                if (s < b.S0 - 2f || s > b.S1 + 2f) continue;
                float rise = b.Rise(s);
                if (rise <= 0.05f) continue;
                var c = _track.Point(s, 0f, 0f);
                var r = _track.Right(s);
                float lx = (p.x - c.x) * r.x + (p.y - c.z) * r.z;
                float d = Mathf.Abs(lx - (LX(b.Lane) + b.Off(s)));
                float cap = _track.H(s) + rise - 0.7f;
                float k = 1f - Smooth(BranchHalf + 0.6f, BranchHalf + 4f, d);
                if (h > cap) h = Mathf.Lerp(h, cap, k);
            }
            return h;
        }
    }
}
