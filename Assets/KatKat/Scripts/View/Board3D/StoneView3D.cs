using KatKat.Core;
using UnityEngine;

namespace KatKat.Board3D
{
    /// <summary>
    /// Gerçek 3D taş (prefab Resources/Board3D/Stone_&lt;renk&gt;): kök dönüşsüz ve ölçeksiz, pivot alt yüz merkezi; "Visual" çocuğu
    /// standart ağı (genişlik 1, yükseklik 1, derinlik 1; Editor/Board3DBuild) ayar ölçüsüne getirir. Çarpıştırıcı yalnız hücrenin
    /// en üstteki taşında açık (alt katmana dokunulamaz). Taş başına Update yok; animasyonu tahta yürütür.
    /// </summary>
    public sealed class StoneView3D : MonoBehaviour
    {
        public int Row { get; private set; }
        public int Column { get; private set; }
        public int Layer { get; private set; }
        public LayerColor Color { get; private set; }
        public bool IsTopLayer { get; private set; }

        [SerializeField] private Transform _visual;
        [SerializeField] private BoxCollider _collider;

        public Transform Visual => _visual;
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _mpb;
        private static readonly int ColorId = Shader.PropertyToID("_Color"), EmissionId = Shader.PropertyToID("_EmissionColor"),
            GlossId = Shader.PropertyToID("_Glossiness"), MetalId = Shader.PropertyToID("_Metallic");

        /// <summary>
        /// Yüksekliğe göre derinlik tonu (1: tam parlak) ve ayardaki malzeme değerleri (pürüzsüzlük, metalik, kendi renginde ışıma).
        /// Ortak malzeme korunur (özellik bloğu); ayar değişince oyun içinde hemen görünür.
        /// </summary>
        /// <summary>2026-12-05 sürpriz taş: gövde gümüş-lila, üstte soru işaretli kapak (BoardRenderer3D.SetMysteryStone).</summary>
        public bool Mystery;
        public Renderer MysteryCap;
        /// <summary>2026-12-08: inen bloktaki buzlu / kasalı taşın düşerken görünen kapağı (BoardRenderer3D.SetFallCover).</summary>
        public Renderer FallIce, FallCrate, FallSnow;
        public float LastShade = 1f;

        /// <summary>
        /// 2026-12-07 doğal taş (BoardRenderer3D.Natural): Visual altında taş modeli (Gem) ve kalın platform (Platform); eski kare ağ
        /// gizlenir. PlatformKey platform ağının seçimi (komşuya göre kalınlık ve dama tonu), -1 yeniden seçilir.
        /// </summary>
        public Transform Gem, Platform, Shadow;
        public Vector3 GemScale = Vector3.one;
        public Vector2 ShadowBase, ShadowCell = Vector2.one;
        public MeshFilter PlatformFilter;
        public int PlatformKey = -1;
        public Vector2 SwayPhase;
        public Quaternion GemYaw = Quaternion.identity;

        public void SetShade(float v, BoardVisualSettings s)
        {
            LastShade = v;
            if (_renderer == null)
            {
                _renderer = _visual.GetComponent<MeshRenderer>();
                var mats = _renderer.sharedMaterials;
                _base = new UnityEngine.Color[mats.Length];
                _emit = new UnityEngine.Color[mats.Length];
                _gloss = new float[mats.Length];
                _metal = new float[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    _base[i] = m != null ? m.color : UnityEngine.Color.white;
                    // 2026-12-04: ışıma, pürüzsüzlük ve metaliklik malzemenin kendisinden (üst yüz PNG'si ile yan yüz farklı).
                    _emit[i] = m != null && m.IsKeywordEnabled("_EMISSION") ? m.GetColor(EmissionId) : UnityEngine.Color.black;
                    _gloss[i] = m != null && m.HasProperty(GlossId) ? m.GetFloat(GlossId) : s.StoneSmoothness;
                    _metal[i] = m != null && m.HasProperty(MetalId) ? m.GetFloat(MetalId) : s.StoneMetallic;
                }
            }
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            // Malzeme başına (gövde, simge): taban rengi × derinlik tonu. Dokulu eski taşlarda taban rengi beyaz (doku renk verir);
            // 2026-12-04 smart mesh taşlarda dokusuz, renk malzemede.
            for (int i = 0; i < _base.Length; i++)
            {
                var c = Mystery ? KatKat.View.MysteryArt.Body : _base[i];
                _mpb.Clear();
                _mpb.SetColor(ColorId, new UnityEngine.Color(c.r * v, c.g * v, c.b * v, 1f));
                var e = Mystery ? new UnityEngine.Color(0.06f, 0.05f, 0.09f) : _emit[i];
                _mpb.SetColor(EmissionId, new UnityEngine.Color(e.r * v, e.g * v, e.b * v, 1f));
                _mpb.SetFloat(GlossId, _gloss[i]);
                _mpb.SetFloat(MetalId, _metal[i]);
                _renderer.SetPropertyBlock(_mpb, i);
            }
        }

        private UnityEngine.Color[] _base, _emit;
        private float[] _gloss, _metal;

        public void Place(int row, int column, int layer, LayerColor color)
        {
            Row = row; Column = column; Layer = layer; Color = color;
            name = $"Stone_Layer_{layer}";
        }

        public void ApplySize(BoardVisualSettings s)
        {
            _visual.localScale = new Vector3(s.StoneWidth, s.StoneHeight, s.StoneDepth);
            _visual.localPosition = Vector3.zero;
            _visual.localRotation = Quaternion.identity;
            _collider.center = new Vector3(0f, s.StoneHeight * 0.5f, 0f);
            _collider.size = new Vector3(s.StoneWidth, s.StoneHeight, s.StoneDepth);
        }

        public void SetTop(bool top, int physicsLayer)
        {
            IsTopLayer = top;
            _collider.enabled = top;
            gameObject.layer = physicsLayer;
        }

        [SerializeField] private Mesh _crownMesh, _flatMesh;

        /// <summary>
        /// 2026-12-04 (kullanıcı: "taşlar üst üste bindiğinde alttaki taşın üst yüzeyi yuvarlak olmamalı ki taşlar tam otursun"):
        /// yığının en üstündeki taş yuvarlak üst kenarlı ve simgeli (taç), gömülü taşlar düz üstlü ve simgesiz. Patlayan taş görünüşünü
        /// korur; alttaki taş üste çıkınca taç olur. Düz ağ yoksa (eski dokulu taşlar) değişmez.
        /// </summary>
        public void SetCrown(bool crown)
        {
            if (_flatMesh == null || _crownMesh == null) return;
            var mf = _visual.GetComponent<MeshFilter>();
            var want = crown ? _crownMesh : _flatMesh;
            if (mf.sharedMesh != want) mf.sharedMesh = want;
        }

        /// <summary>Editor/Board3DBuild prefab kurulumunda.</summary>
        public void Bind(Transform visual, BoxCollider col) { _visual = visual; _collider = col; }

        public void BindMeshes(Mesh crown, Mesh flat) { _crownMesh = crown; _flatMesh = flat; }
    }
}
