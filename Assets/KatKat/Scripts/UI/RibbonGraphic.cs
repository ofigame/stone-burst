using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>Saten yol şeridi: her kesit A=P-N·w/2, B=P+N·w/2; UV v = birikimli yay / 324 (V tekrar).</summary>
    internal sealed class RibbonGraphic : MaskableGraphic
    {
        public Texture Tex;
        private Vector2[] _p, _n; private float[] _w, _v, _l; private bool[] _lk; private int _want; private bool _shadow;

        public override Texture mainTexture => Tex ? Tex : s_WhiteTexture;

        public void Set(Vector2[] p, Vector2[] n, float[] w, float[] v, float[] l, bool[] lk, int want, bool shadow)
        {
            _p = p; _n = n; _w = w; _v = v; _l = l; _lk = lk; _want = want; _shadow = shadow;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_p == null || _p.Length < 2) return;
            int idx = 0;
            for (int i = 0; i < _p.Length - 1; i++)
            {
                if (_want >= 0 && (_lk[i] ? 1 : 0) != _want) continue;
                for (int j = 0; j < 2; j++)
                {
                    int q = i + j;
                    float w = _w[q] * (_shadow ? 1.25f : 1f);
                    var p = _p[q] + (_shadow ? new Vector2(0f, 18f) : Vector2.zero);
                    var a = p - _n[q] * w / 2f; var b = p + _n[q] * w / 2f;
                    float li = _shadow ? 1f : _l[q];
                    var col = new Color32((byte)Mathf.Clamp(li * 255f, 0, 255), (byte)Mathf.Clamp(li * 255f, 0, 255), (byte)Mathf.Clamp(li * 255f, 0, 255), 255);
                    vh.AddVert(new Vector3(a.x, -a.y), col, new Vector2(0f, 1f - _v[q]));
                    vh.AddVert(new Vector3(b.x, -b.y), col, new Vector2(1f, 1f - _v[q]));
                }
                vh.AddTriangle(idx, idx + 1, idx + 3);
                vh.AddTriangle(idx, idx + 3, idx + 2);
                idx += 4;
            }
        }
    }
}
