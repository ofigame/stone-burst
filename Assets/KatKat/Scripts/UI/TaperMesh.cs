using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Bant kıvrımı (Revizyon 04 F04): banda bağlanan dar uç 135 px sabit kalır, yalnız ruloya bağlanan geniş uç daralır.
    /// Simple Image dörtgenini eksen boyunca şeritlere böler; UV korunur, karşı eksen uca doğru ölçeklenir.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TaperMesh : BaseMeshEffect
    {
        /// <summary>Geniş uçtan dar uca yön (yerel; yukarı, aşağı, sağ, sol).</summary>
        public Vector2 Axis = Vector2.up;
        /// <summary>Geniş uçtaki karşı eksen ölçeği (1 = daraltma yok).</summary>
        public float WideScale = 1f;
        /// <summary>Daraltmanın söndüğü nokta (kıvrım boyunun oranı).</summary>
        public float Reach = 0.55f;
        public int Steps = 16;
        /// <summary>F17: dar uçta saydamdan opağa geçiş boyu (piksel; alttaki sabit gövde opak).</summary>
        public float JoinFade = 24f;

        public void Set(Vector2 axis, float wideScale)
        {
            if (axis == Axis && Mathf.Abs(wideScale - WideScale) < 0.002f) return;
            Axis = axis;
            WideScale = wideScale;
            if (graphic) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount != 4) return;
            var q = new UIVertex[4];
            for (int i = 0; i < 4; i++) vh.PopulateUIVertex(ref q[i], i);
            // Simple Image sırası: 0 sol-alt, 1 sol-üst, 2 sağ-üst, 3 sağ-alt.
            Vector3 pMin = q[0].position, pMax = q[2].position;
            Vector4 uMin = q[0].uv0, uMax = q[2].uv0;
            var col = q[0].color;
            bool horiz = Mathf.Abs(Axis.x) > 0.5f;
            bool wideAtMin = (horiz ? Axis.x : Axis.y) > 0f;
            float cx = (pMin.x + pMax.x) / 2f, cy = (pMin.y + pMax.y) / 2f;
            float len = horiz ? pMax.x - pMin.x : pMax.y - pMin.y;
            float fadeN = len > 1f ? Mathf.Clamp01(JoinFade / len) : 0f;
            vh.Clear();
            var v = UIVertex.simpleVert;
            v.color = col;
            var cuts = new System.Collections.Generic.List<float>();
            for (int s = 0; s <= Steps; s++) cuts.Add(s / (float)Steps);
            for (int s = 1; s < 4; s++) { float f = fadeN * s / 4f; cuts.Add(wideAtMin ? 1f - f : f); }
            cuts.Sort();
            for (int s = 0; s < cuts.Count; s++)
            {
                float a = cuts[s];
                float fromWide = wideAtMin ? a : 1f - a;
                float k = Mathf.Lerp(WideScale, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fromWide / Reach)));
                float fromNarrow = 1f - fromWide;
                var c = col;
                if (fadeN > 0f) c.a = (byte)(col.a * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fromNarrow / fadeN)));
                v.color = c;
                for (int side = 0; side < 2; side++)
                {
                    if (horiz)
                    {
                        float x = Mathf.Lerp(pMin.x, pMax.x, a);
                        float y = cy + ((side == 0 ? pMin.y : pMax.y) - cy) * k;
                        v.position = new Vector3(x, y, 0f);
                        v.uv0 = new Vector4(Mathf.Lerp(uMin.x, uMax.x, a), side == 0 ? uMin.y : uMax.y, 0f, 0f);
                    }
                    else
                    {
                        float y = Mathf.Lerp(pMin.y, pMax.y, a);
                        float x = cx + ((side == 0 ? pMin.x : pMax.x) - cx) * k;
                        v.position = new Vector3(x, y, 0f);
                        v.uv0 = new Vector4(side == 0 ? uMin.x : uMax.x, Mathf.Lerp(uMin.y, uMax.y, a), 0f, 0f);
                    }
                    vh.AddVert(v);
                }
            }
            for (int s = 0; s < cuts.Count - 1; s++)
            {
                int i0 = s * 2;
                vh.AddTriangle(i0, i0 + 1, i0 + 3);
                vh.AddTriangle(i0 + 3, i0 + 2, i0);
            }
        }
    }
}
