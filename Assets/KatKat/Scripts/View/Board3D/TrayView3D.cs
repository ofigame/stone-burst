using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// Gerçek 3D tepsi (prefab Resources/Board3D/Tray): düzleştirilmiş Tripo tepsisi, genişlik 1 model birimi, pivot alt yüz merkezi.
    /// Farklı ızgara ölçülerine uyum: model, kenar (dudak) istenen dünya genişliğinde olacak ölçekte büyütülür; köşe ve kenar
    /// bölgesindeki köşe noktaları yalnız kaydırılır, iç taban bölgesi doğrusal esner (köşe kıvrımı ve kenar kalınlığı bozulmaz).
    /// İç taban yüksekliği <see cref="FloorY"/> (BoardFloorAnchor çocuğu da orada).
    /// </summary>
    public sealed class TrayView3D : MonoBehaviour
    {
        // Model biriminde (genişlik 1), Editor/Board3DBuild ölçer.
        [SerializeField] private float _floorY = 0.08f;
        [SerializeField] private float _innerMinX = -0.425f, _innerMaxX = 0.425f, _innerMinZ = -0.27f, _innerMaxZ = 0.29f;
        [SerializeField] private float _rimWidth = 0.075f;
        [SerializeField] private Mesh _source;
        [SerializeField] private MeshFilter _filter;
        [SerializeField] private Transform _floorAnchor;

        private Mesh _warped;

        /// <summary>Dünya biriminde iç taban yüksekliği (son Fit sonrası).</summary>
        public float FloorY { get; private set; }
        public Transform FloorAnchor => _floorAnchor;

        public void Bind(Mesh source, MeshFilter filter, Transform floorAnchor, float floorY, Rect innerXZ, float rimWidth)
        {
            _source = source; _filter = filter; _floorAnchor = floorAnchor; _floorY = floorY;
            _innerMinX = innerXZ.xMin; _innerMaxX = innerXZ.xMax; _innerMinZ = innerXZ.yMin; _innerMaxZ = innerXZ.yMax;
            _rimWidth = rimWidth;
        }

        /// <summary>
        /// İç alanı (merkez kökte) <paramref name="innerWidth"/> × <paramref name="innerDepth"/> olacak biçimde tepsi ağını kurar.
        /// Kök konumu/ölçeği değişmez; ağın kendisi dünya ölçüsünde üretilir.
        /// </summary>
        /// <param name="baseHeight">İç tabanın tepsi altından yüksekliği (dünya).</param>
        /// <param name="rimHeight">Kenar dudağının iç tabandan yüksekliği (dünya); model buna parça parça indirilir (kullanıcı 2026-12-04:
        /// "kenarlar çok yüksek. Çok az yüksekliği olsun").</param>
        public void Fit(float innerWidth, float innerDepth, float rimWorld, float baseHeight, float rimHeight)
        {
            float s = rimWorld / Mathf.Max(1e-4f, _rimWidth);
            float topY = 0f;
            foreach (var p in _source.vertices) topY = Mathf.Max(topY, p.y);
            // Y: [0, taban] → [0, baseHeight], [taban, üst] → [baseHeight, baseHeight + rimHeight]; X/Z ölçeği s.
            float kyLo = baseHeight / Mathf.Max(1e-4f, _floorY), kyHi = rimHeight / Mathf.Max(1e-4f, topY - _floorY);
            float cx = (_innerMinX + _innerMaxX) * 0.5f, cz = (_innerMinZ + _innerMaxZ) * 0.5f;
            // Ölçekli model iç sınırları (iç merkez kökte) ve hedef sınırlar.
            float a0 = (_innerMinX - cx) * s, b0 = (_innerMaxX - cx) * s;
            float c0 = (_innerMinZ - cz) * s, d0 = (_innerMaxZ - cz) * s;
            float a1 = -innerWidth * 0.5f, b1 = innerWidth * 0.5f, c1 = -innerDepth * 0.5f, d1 = innerDepth * 0.5f;
            // Bükülme sınırı: iç duvarın biraz içi (duvar eğrisi tamamen kayar).
            float m = 0.02f * s;
            var src = _source.vertices;
            var dst = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var p = src[i];
                float x = (p.x - cx) * s, z = (p.z - cz) * s;
                float y = p.y <= _floorY ? p.y * kyLo : baseHeight + (p.y - _floorY) * kyHi;
                dst[i] = new Vector3(Remap(x, a0 + m, b0 - m, a1 + m, b1 - m), y, Remap(z, c0 + m, d0 - m, c1 + m, d1 - m));
            }
            // Normaller: eşit olmayan ölçekte ters ölçekle (X/Z s, Y bölgeye göre).
            var sn = _source.normals;
            var nrm = new Vector3[sn.Length];
            for (int i = 0; i < sn.Length; i++)
            {
                float ky = src[i].y <= _floorY ? kyLo : kyHi;
                nrm[i] = new Vector3(sn[i].x / s, sn[i].y / Mathf.Max(1e-4f, ky), sn[i].z / s).normalized;
            }
            if (_warped == null) _warped = new Mesh { name = "TrayWarped", hideFlags = HideFlags.DontSave };
            _warped.Clear();
            _warped.indexFormat = src.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            _warped.vertices = dst;
            _warped.uv = _source.uv;
            _warped.normals = nrm;
            _warped.triangles = _source.triangles;
            _warped.RecalculateBounds();
            _filter.sharedMesh = _warped;
            FloorY = baseHeight;
            if (_floorAnchor != null) _floorAnchor.localPosition = new Vector3(0f, FloorY, 0f);
            // 2026-12-04 (kullanıcı: "tepsinin çevresindeki üst kısımlara ışık ... içine gölge ve ışık ver ama düzlüğünü bozma"):
            // KatKat/Board3DTray gölgelendiricisi kenar üstünü ve iç zemini bu ölçülerle (nesne uzayı) renklendirir; ağ değişmez.
            var mr = _filter.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                var mpb = new MaterialPropertyBlock();
                mr.GetPropertyBlock(mpb);
                mpb.SetVector("_Inner", new Vector4(a1, c1, b1, d1));
                mpb.SetFloat("_FloorY", baseHeight);
                mpb.SetFloat("_TopY", baseHeight + rimHeight);
                mr.SetPropertyBlock(mpb);
            }
        }

        /// <summary>Renk çarpanı (ortak malzeme korunur, özellik bloğu).</summary>
        public void SetShade(float v, float smoothness)
        {
            var mr = _filter != null ? _filter.GetComponent<MeshRenderer>() : null;
            if (mr == null) return;
            var mpb = new MaterialPropertyBlock();
            mr.GetPropertyBlock(mpb);
            // Taban rengi malzemede (dokulu eski tepside beyaz; 2026-12-04 smart mesh tepside dokusuz renk).
            var c = mr.sharedMaterial != null ? mr.sharedMaterial.color : Color.white;
            mpb.SetColor("_Color", new Color(c.r * v, c.g * v, c.b * v, 1f));
            mpb.SetFloat("_Glossiness", smoothness);
            mr.SetPropertyBlock(mpb);
        }

        /// <summary>Parçalı doğrusal: [lo, hi] dışı yalnız kayar, içi doğrusal esner.</summary>
        private static float Remap(float v, float lo, float hi, float lo2, float hi2)
        {
            if (v <= lo) return v + (lo2 - lo);
            if (v >= hi) return v + (hi2 - hi);
            return Mathf.Lerp(lo2, hi2, (v - lo) / (hi - lo));
        }

        private void OnDestroy()
        {
            if (_warped == null) return;
            if (Application.isPlaying) Destroy(_warped); else DestroyImmediate(_warped);
        }
    }
}
