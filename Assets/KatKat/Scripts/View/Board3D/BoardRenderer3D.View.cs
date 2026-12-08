using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// 2026-12-08 kayan tahta (kullanıcı: "görünen satır kadar birde kayarak gelen satır olacak hani görünen satırın 2 katı olacak toplam
    /// satır. Hazır gelen satırların üzerine dolan her satırdan sonra ekran 1 satır aşağıya kayacak. En son satır dolunca ekran aşağıya
    /// kayıp ilk dolan satırlara konumlanacak ve patlatmalar oldukça yukarıdan taşlar aşağıya inecek"; animasyon onayı: "tıpkı
    /// animasyondaki gibi").
    /// <para>Tahta tüm satırlarıyla kurulur; kamera yalnız <see cref="ViewRows"/> satırlık pencereyi çerçeveler ve <see cref="ViewTop"/>
    /// değiştikçe kayar. Çerçeve pencereyle birlikte gider (ekranda sabit), zemin ızgarası tahtaya bağlı kalır (taşlarla hizalı).
    /// Pencere dışındaki satırların hücreleri (taş, kasa, buz, özel taş) ve inen taşlar gizlenir.</para>
    /// </summary>
    public sealed partial class BoardRenderer3D
    {
        private int _viewRows;
        private float _viewTop;
        private float _appliedScroll;

        /// <summary>Görünen satır sayısı (0: hepsi görünür).</summary>
        public int ViewRows
        {
            get => _viewRows;
            set { if (_viewRows == value) return; _viewRows = Mathf.Max(0, value); if (_rows > 0) { LayoutWell(); ApplyView(); } }
        }

        /// <summary>Pencerenin en üst satırı (kesirli; kayarken).</summary>
        public float ViewTop
        {
            get => _viewTop;
            set { if (Mathf.Approximately(_viewTop, value)) return; _viewTop = value; ApplyView(); }
        }

        private bool Windowed => _viewRows > 0 && _viewRows < _rows;
        private int VisRows => Windowed ? _viewRows : _rows;
        private float VisTop => Windowed ? Mathf.Clamp(_viewTop, 0f, _rows - _viewRows) : 0f;

        /// <summary>Ekranda sabit pencerenin dayandığı satır: tahtanın en alt <see cref="ViewRows"/> satırı. Kamera, çerçeve ve zemin buna göre
        /// kurulur ve kıpırdamaz (kullanıcı: "tahta ve çerçevesi sabit kalacak", "satırlar içeride kayacak").</summary>
        private int FixTop => Windowed ? _rows - _viewRows : 0;

        /// <summary>Satırların içeride kayması: pencere yukarıdaki satırlara baktıkça taşlar ekranda aşağı iner.</summary>
        private float ScrollZ => Windowed ? (VisTop - FixTop) * S.CellSizeZ : 0f;

        /// <summary>Pencere merkezinin ızgara yerel Z'si.</summary>
        private float WindowZ(float top) => ((_rows - 1) * 0.5f - (top + (VisRows - 1) * 0.5f)) * S.CellSizeZ;

        /// <summary>Satır pencerede (yarım satır payıyla) görünür mü.</summary>
        public bool RowVisible(float row) => !Windowed || (row > VisTop - 1f && row < VisTop + _viewRows - 0.4f); // üstten giren satır maskeyle kesilir

        private void ApplyView()
        {
            if (_rows <= 0 || GridRoot == null) return;
            if (_refFrame != null) _refFrame.transform.localPosition = new Vector3(0f, 0.002f, WindowZ(FixTop));
            LayoutTopMask();
            float sz = ScrollZ, dz = sz - _appliedScroll;
            _appliedScroll = sz;
            if (_cellRoots != null)
                for (int r = 0; r < _rows; r++)
                for (int c = 0; c < _cols; c++)
                {
                    int i = r * _cols + c;
                    if (i < _cellRoots.Length && _cellRoots[i] != null) _cellRoots[i].localPosition = CellLocal(r, c);
                }
            if (dz != 0f)
                foreach (var f in _falling)
                    if (f != null) f.transform.localPosition += new Vector3(0f, 0f, dz);
            ApplyRowVisibility();
        }

        /// <summary>Çerçevenin üst dış kenarı (görüş alanı); çerçeve yoksa kuyunun üst kenarı.</summary>
        public Vector2 FrameTopViewport()
        {
            if (_refFrame == null || !_refFrame.gameObject.activeSelf || BoardCamera == null) return WellEdgeViewport(true);
            var s = S;
            float hd = 0.5f * (VisRows * s.CellSizeZ - s.CellGap) + RefGap * s.CellSizeZ;
            var v = BoardCamera.WorldToViewportPoint(GridRoot.TransformPoint(new Vector3(0f, 0f, WindowZ(FixTop) + hd + FrameInT * (s.CellSizeX / FramePxPerCell))));
            return new Vector2(v.x, v.y);
        }

        /// <summary>Ekrandaki en üst satırın merkezi (görüş alanı; kayan tahtada sabit pencerenin üst satırı).</summary>
        public Vector2 TopRowViewport()
        {
            if (BoardCamera == null) return Vector2.zero;
            var v = BoardCamera.WorldToViewportPoint(GridRoot.TransformPoint(new Vector3(0f, 0f, WindowZ(FixTop) + 0.5f * (VisRows - 1) * S.CellSizeZ)));
            return new Vector2(v.x, v.y);
        }

        private MeshRenderer _topMask;

        /// <summary>Kayan tahtada en üst satırın üst sınırından yukarısını silen maske (kullanıcı: "normal tahtada en üst satırın hemen üst
        /// sınırına maske koy"): gizli satırların zemini ve yukarıdan içeri kayan taşlar sınırın üstünde görünmez; çerçeve bandı maskenin
        /// üstüne çizilir.</summary>
        private void LayoutTopMask()
        {
            bool on = Windowed && TopDown;
            if (!on) { if (_topMask != null) _topMask.gameObject.SetActive(false); return; }
            if (_topMask == null)
            {
                var sh = Resources.Load<Shader>("Shaders/KatKatClear");
                if (sh == null) return;
                var go = new GameObject("TopMask");
                go.layer = FloorLayer;
                go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
                _topMask = go.AddComponent<MeshRenderer>();
                _topMask.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _topMask.receiveShadows = false;
                _topMask.sharedMaterial = new Material(sh) { name = "TopMask", hideFlags = HideFlags.DontSave, renderQueue = 3240 }; // 2026-12-08: buz, kasa, özel taş (≤3230) da kesilsin
            }
            var s = S;
            const float tall = 100f;
            float edge = WindowZ(FixTop) + 0.5f * _viewRows * s.CellSizeZ; // en üst satırın üst sınırı
            _topMask.transform.SetParent(GridRoot, false);
            _topMask.gameObject.SetActive(true);
            _topMask.transform.localPosition = new Vector3(0f, 0.003f, edge + 0.5f * tall);
            _topMask.transform.localRotation = Quaternion.identity;
            _topMask.transform.localScale = new Vector3(tall, 1f, tall);
        }

        private float _wellW, _wellD;
        private Mesh _wellMesh, _wellQuad;

        /// <summary>Zemin yalnız pencere kadar çizilir: dörtgen pencereye kısalır, doku tam tahtanınkinden pencereye düşen dilimdir
        /// (hücreler taşlarla hizalı kalır, gizli satırların zemini çerçevenin dışında görünmez).</summary>
        private void ClipWell(float zc)
        {
            if (_well == null || _wellD <= 0f) return;
            var mf = _well.GetComponent<MeshFilter>();
            if (!Windowed)
            {
                if (_wellMesh != null && mf.sharedMesh == _wellMesh) { mf.sharedMesh = _wellQuad; _well.transform.localPosition = new Vector3(0f, -0.0015f, 0f); _well.transform.localScale = new Vector3(_wellW, 1f, _wellD); }
                return;
            }
            var s = S;
            float d = _wellD, dv = Mathf.Min(d, _viewRows * s.CellSizeZ - s.CellGap + 2f * WellPad);
            float v0 = (zc - 0.5f * dv + 0.5f * d) / d, v1 = (zc + 0.5f * dv + 0.5f * d) / d;
            if (_wellMesh == null)
            {
                _wellMesh = new Mesh { name = "WellWindow", hideFlags = HideFlags.DontSave };
                _wellMesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
                _wellMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                _wellMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            }
            if (mf.sharedMesh != _wellMesh) _wellQuad = mf.sharedMesh;
            _wellMesh.uv = new[] { new Vector2(0f, v0), new Vector2(1f, v0), new Vector2(1f, v1), new Vector2(0f, v1) };
            _wellMesh.RecalculateBounds();
            mf.sharedMesh = _wellMesh;
            _well.transform.localPosition = new Vector3(0f, -0.0015f, zc);
            _well.transform.localScale = new Vector3(_wellW, 1f, dv);
        }

        private void ApplyRowVisibility()
        {
            if (_cellRoots == null) return;
            for (int r = 0; r < _rows; r++)
            {
                bool on = RowVisible(r);
                for (int c = 0; c < _cols; c++)
                {
                    int i = r * _cols + c;
                    if (i >= _cellRoots.Length) return;
                    var t = _cellRoots[i];
                    if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                }
            }
            foreach (var f in _falling)
                if (f != null) { bool on = RowVisible(_fallRow.TryGetValue(f, out var fr) ? fr : 0f); if (f.gameObject.activeSelf != on) f.gameObject.SetActive(on); }
        }

        private readonly System.Collections.Generic.Dictionary<StoneView3D, float> _fallRow = new System.Collections.Generic.Dictionary<StoneView3D, float>();

        /// <summary>FitCamera'dan sonra (kamera sabit; yalnız içerik yeniden konumlanır).</summary>
        private void ViewFitted() => ApplyView();
    }
}
