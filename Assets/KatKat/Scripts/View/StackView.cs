using System.Collections.Generic;
using KatKat.Core;
using UnityEngine;

namespace KatKat.View
{
    /// <summary>
    /// Bir hücredeki katman yığınının statik görünümü. Bütün katmanlar tek ağda çizilir:
    /// her katman için koyu kenar şeridi + işaretli üst yüz; alt katmanlar dar şerit olarak görünür.
    /// Kök = hücre merkezi; "body" alt kenardan esnetilir (sıkışma/sekme).
    /// </summary>
    public sealed class StackView : MonoBehaviour
    {
        // v10: 0.084 → 0.10 (alt katman şeritleri daha geniş görünsün; tahta düzeni yığın yüksekliğinden hesaplanır).
        public static float ThicknessRatio => Thick ? ThickRatio : 0.10f;

        /// <summary>
        /// 2026-12-03 kalın taş görünümü (kullanıcı: "taşlarımızı bu şekilde kalınlaştırıp 3d görünümü"; "sen bunları kalınlaştırarak
        /// 3d görünüm vereceksin"): her katman ayrı, kalın, yuvarlak kenarlı bir taş; yan bant parlak çizgili ve alta doğru koyulaşır.
        /// Yalnız Test listesindeki katmanlı yapı bölümlerinde açık (GameController.V1Prepare); ana oyun değişmez.
        /// </summary>
        public static bool Thick;
        /// <summary>
        /// Kalın görünümde katman adımı (taş boyu oranı): 3D taş kalınlığı 0,28 × cos(50°) (Editor/StoneRender3D; kamera yataydan 50°).
        /// 2026-12-04 (kullanıcı: "taşlar böyle görünecek. bu şekilde üst üste konacak … 3 boyut görünüm"): her katman 3D modelden
        /// render edilmiş taş görseli; alttan üste çizilir, üstteki alttakinin yüzünü örter, alttakinin yan bandı görünür kalır.
        /// </summary>
        public const float ThickRatio = 0.18f;
        /// <summary>Kalın görünümde üst yüzün ekrandaki yüksekliği / genişlik (sin 50°); satır adımı da sütun adımının bu oranı.</summary>
        public const float ThickFaceY = 0.766f;
        /// <summary>Atlas hücresinin taş boyuna oranı (render payı dahil) ve hücre merkezinin üst yüz merkezinden aşağı kayması.</summary>
        private const float ThickSpriteW = 1.04f, ThickSpriteH = 1.04f * 486f / 512f, ThickFaceDy = 0.09f;

        private static Rect ThickUv(LayerColor c)
        {
            int i;
            switch (c)
            {
                case LayerColor.Coral: i = 0; break;
                case LayerColor.Blue: i = 1; break;
                case LayerColor.Purple: i = 2; break;
                case LayerColor.Yellow: i = 3; break;
                case LayerColor.Navy: i = 4; break;
                default: i = 1; break; // yeşilin modeli yok: turkuaz, yeşile boyanır
            }
            return new Rect((i % 3) / 3f, 0.5f - (i / 3) * 0.5f, 1f / 3f, 0.5f);
        }

        private static Color32 ThickTint(LayerColor c) => c == LayerColor.Green ? new Color32(120, 255, 130, 255) : new Color32(255, 255, 255, 255);
        /// <summary>Tahta tepsisindeki boş hücre yuvası ve yığın altı temas gölgesi: temadan (BoardView.SetTheme).</summary>
        private Color32 _slot = ThemeDefinition.Coast.Slot, _contact = ThemeDefinition.Coast.ContactShadow;
        private Mesh _shadowMesh;

        public void SetPalette(Color32 slot, Color32 contact)
        {
            _slot = slot;
            _contact = contact;
            if (_shadowMesh != null) ColorShadow();
            Rebuild();
        }

        private void ColorShadow()
        {
            var b = new LayerMeshBuilder();
            b.AddQuad(Vector2.zero, Vector2.one, _contact, Vector2.zero, 0f, 1f, LayerMeshBuilder.Flat);
            b.ApplyTo(_shadowMesh);
        }
        private static float RimDrop => Thick ? 1f : 0.8f;

        private readonly List<LayerColor> _layers = new List<LayerColor>(4);
        private readonly LayerMeshBuilder _builder = new LayerMeshBuilder();
        private Transform _body;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private MeshRenderer _shadow;
        private LayerColor? _detachedRim;
        private object _rimOwner;
        private object _bodyOwner;
        private bool _showBase;
        private SpriteRenderer _clip;
        private readonly SpriteRenderer[] _dots = new SpriteRenderer[2];
        private SpriteRenderer _star;
        private int _clipHits;
        private bool _hasStar;
        // Premium-v2 örtüleri: buz (cam çerçeve + soluk dolgu), renk kilidi (asma kilit + hedef renk taşı + sayaç).
        private SpriteRenderer _iceFill, _ice, _lock, _lockRibbon, _lockChip, _envelope, _envelopeSeal, _envelopeDisc;
        private bool _hasEnvelope;
        private SpriteRenderer _rotor;
        private bool _hasRotor, _rotorActive;
        private LayerColor _envelopeColor;
        private TextMesh _lockCount, _lockCountShadow;
        private int _iceHits, _lockRemaining;
        private LayerColor _lockColor;

        public float Size { get; private set; }
        public int ClipHits => _clipHits;
        public bool HasStar => _hasStar;
        public SpriteRenderer ClipRenderer => _clip;
        public SpriteRenderer StarRenderer => _star;
        /// <summary>Dört katmanlı tahtada toplam yükseklik üç katmanı geçmesin diye katman inceltilir.</summary>
        public float Thickness => LayerStepOverride > 0f ? LayerStepOverride : Size * ThicknessRatio * _thicknessScale;

        /// <summary>
        /// 2026-12-04 gerçek 3D tahta (Board3D/Board3DBridge, yalnız Test listesindeki 3D bölümler): taş gövdesi ve gölgesi çizilmez
        /// (taşları 3D tahta çizer); yığın kökü 3D hücrenin 1. katman üst yüzünün ekran izdüşümünde, katman adımı 3D katman adımının
        /// izdüşümü (<see cref="LayerStepOverride"/>, tahta yerel birimi). Efektler ve işaretler 3D taşın üst yüzünden çıkar.
        /// </summary>
        public static bool Hidden3D;
        /// <summary>2026-12-05 blok indirme buzu: 2B buz işareti çizilmez (3D tahta kendi buz kapağını çizer).</summary>
        public static bool HideIce3D;
        public static float LayerStepOverride;
        private float _thicknessScale = 1f;

        /// <param name="maxLayers">Tahtadaki en yüksek yığın; 4 ise katmanlar 2/3 kalınlıkta.</param>
        /// <summary>Katman kalınlığı çarpanı: dört katmanlı tahtada 2/3.</summary>
        public static float ThicknessScale(int maxLayers) => Thick ? 1f : maxLayers > 3 ? 2f / (maxLayers - 1) : 1f;

        public void SetMaxLayers(int maxLayers)
        {
            float s = ThicknessScale(maxLayers);
            if (Mathf.Approximately(s, _thicknessScale)) return;
            _thicknessScale = s;
            Rebuild();
        }
        public IReadOnlyList<LayerColor> Layers => _layers;
        public int SortingOrder => _renderer.sortingOrder;

        public void Init(float size, int sortingOrder, bool showBase = true)
        {
            Size = size;
            _showBase = showBase;
            if (_body == null)
            {
                _body = new GameObject("Body").transform;
                _body.SetParent(transform, false);
                _mesh = new Mesh { name = "StackMesh" };
                _mesh.MarkDynamic();
                _body.gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _renderer = _body.gameObject.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = ProceduralArt.LayerMaterial;

                var sh = new GameObject("Shadow");
                sh.transform.SetParent(transform, false);
                _shadowMesh = new Mesh { name = "StackShadow" };
                ColorShadow();
                sh.AddComponent<MeshFilter>().sharedMesh = _shadowMesh;
                _shadow = sh.AddComponent<MeshRenderer>();
                _shadow.sharedMaterial = ProceduralArt.ShadowMaterial;
            }
            _body.localPosition = new Vector3(0f, -size * 0.5f, 0f);
            _body.localScale = Vector3.one;
            _renderer.sortingOrder = sortingOrder;
            _shadow.sortingOrder = sortingOrder - 1;
            Rebuild();
        }

        public void SetLayers(IEnumerable<LayerColor> bottomToTop)
        {
            _layers.Clear();
            _layers.AddRange(bottomToTop);
            _detachedRim = null;
            _rimOwner = null;
            _bodyOwner = null;
            if (_body != null) _body.localScale = Vector3.one;
            Rebuild();
        }

        /// <summary>Kök uzayında k. katmanın üst yüz merkezi (gövde ölçeği 1 iken).</summary>
        public Vector3 FaceCenterLocal(int k) => new Vector3(0f, (k - 1) * Thickness, 0f);

        /// <summary>Üst katmanı soyulma ağına devretmek için yığından ayırır; kenar şeridi bir süre kalır.</summary>
        public LayerColor DetachTop(object owner)
        {
            var top = _layers[_layers.Count - 1];
            _layers.RemoveAt(_layers.Count - 1);
            _detachedRim = top;
            _rimOwner = owner;
            _bodyOwner = owner;
            Rebuild();
            return top;
        }

        public void ReleaseDetachedRim(object owner)
        {
            if (_detachedRim == null || _rimOwner != owner) return;
            _detachedRim = null;
            _rimOwner = null;
            Rebuild();
        }

        /// <summary>Gövdeyi alt kenardan esnetir (x, y ölçek).</summary>
        /// <remarks>Aynı yığında iki soyulma örtüşürse (zincir) gövdeyi en son başlayan yönetir.</remarks>
        public void SetBodyScale(object owner, Vector2 s)
        {
            if (owner != _bodyOwner) return;
            _body.localScale = new Vector3(s.x, s.y, 1f);
        }

        public Vector3 BodyLocalToRoot(Vector3 bodyLocal)
        {
            return _body.localPosition + Vector3.Scale(bodyLocal, _body.localScale);
        }

        /// <summary>Ataş (kalan hasar noktalarıyla) ve dip yıldızı işaretleri; mantıksal durumdan.</summary>
        public void SetMarks(int clipHits, bool star)
        {
            _clipHits = clipHits;
            _hasStar = star;
            UpdateMarks();
        }

        public int IceHits => _iceHits;
        public int LockRemaining => _lockRemaining;
        public SpriteRenderer IceRenderer => _ice;
        public SpriteRenderer LockRenderer => _lock;

        public SpriteRenderer EnvelopeRenderer => _envelope;

        /// <summary>Buz, renk kilidi ve zarf örtüleri; mantıksal durumdan.</summary>
        public void SetCovers(int iceHits, LayerColor lockColor, int lockRemaining, bool envelope = false, LayerColor envelopeColor = default)
        {
            _iceHits = iceHits;
            _lockColor = lockColor;
            _lockRemaining = lockRemaining;
            _hasEnvelope = envelope;
            _envelopeColor = envelopeColor;
            UpdateMarks();
        }

        public bool HasRotor => _hasRotor;
        public SpriteRenderer RotorRenderer => _rotor;

        /// <summary>Döner taban düğmesinin kök uzayındaki yeri: yığının sağ alt köşesi.</summary>
        public Vector3 RotorLocal => new Vector3(Size * 0.36f, -Size * 0.38f, 0f);

        /// <param name="active">Döndürülebilir mi (iki+ katman, örtüsüz); değilse düğme soluk.</param>
        public void SetRotor(bool has, bool active)
        {
            _hasRotor = has;
            _rotorActive = active;
            UpdateMarks();
        }

        public void SetEnvelope(bool on)
        {
            _hasEnvelope = on;
            UpdateMarks();
        }

        /// <summary>2026-11-21 çakıl örtüsü: yüzü tamamen örten çakıl yığını (çeşit hücreye göre).</summary>
        public void SetGravel(bool on, int variant = 0)
        {
            _gravelOn = on;
            _gravelVariant = variant;
            UpdateMarks();
        }

        public bool HasGravel => _gravelOn;
        public SpriteRenderer GravelRenderer => _gravel;
        private bool _gravelOn;
        private int _gravelVariant;
        private SpriteRenderer _gravel;
        /// <summary>Çakıl yığını genişliği (Size oranı): yüzü taşar, alttaki rengin yalnız kenarı sezilir.</summary>
        public const float GravelWidth = 1.08f;

        private void UpdateGravel(Vector3 face)
        {
            if (_gravelOn && _gravel == null) _gravel = Mark("Gravel", GravelArt.Pile(_gravelVariant), 6);
            // 2026-11-21 (kullanıcı: "çakılın altında diğer taşlar görünmesin çakıl orada tek başına düzgün şekilde otursun ve
            // çakıl kalktığında taşlar görünsün"): çakıl varken yığın gövdesi ve gölgesi çizilmez; çakıl tek katlı yığın
            // yüksekliğinde, hücreye oturur. Kalkınca gövde geri gelir.
            if (_body != null) _body.gameObject.SetActive(!_gravelOn);
            if (_shadow != null) _shadow.enabled = !_gravelOn && (_layers.Count > 0 || _detachedRim.HasValue);
            if (_gravel == null) return;
            _gravel.gameObject.SetActive(_gravelOn);
            if (!_gravelOn) return;
            _gravel.sprite = GravelArt.Pile(_gravelVariant);
            _gravel.sortingOrder = _renderer.sortingOrder + 6;
            _gravel.color = Color.white;
            _gravel.flipX = false; // kullanıcı: "çakılın ışığında problem var" — çevirme ışık yönünü ters çeviriyordu
            FitOnFace(_gravel, FaceCenterLocal(0), new Vector2(0f, 0.02f), GravelWidth);
        }

        public void SetIceHits(int hits)
        {
            _iceHits = hits;
            UpdateMarks();
        }

        public void SetLockRemaining(int remaining)
        {
            _lockRemaining = remaining;
            UpdateMarks();
        }

        public void SetClipHits(int clipHits)
        {
            _clipHits = clipHits;
            UpdateMarks();
        }

        public void SetStar(bool star)
        {
            _hasStar = star;
            UpdateMarks();
        }

        // ---- M09–M11 görselleri -----------------------------------------------------------------------

        private SpriteRenderer _sponge, _button, _ghost;
        private SpriteRenderer[] _spongeSlots;
        private int _spongeNeed, _spongeHave;

        public SpriteRenderer SpongeRenderer => _sponge;
        public SpriteRenderer ButtonRenderer => _button;

        /// <summary>Sünger yastığı + gereken renk yuvaları (dolu = renkli disk, boş = soluk halka).</summary>
        public void SetSponge(int need, int have)
        {
            _spongeNeed = need;
            _spongeHave = have;
            if (need == 0)
            {
                if (_sponge != null) _sponge.gameObject.SetActive(false);
                if (_spongeSlots != null) foreach (var s in _spongeSlots) s.gameObject.SetActive(false);
                return;
            }
            if (_sponge == null)
            {
                _sponge = Mark("Sponge", SpecialArt.Sponge, 2);
                _spongeSlots = new SpriteRenderer[LayerColors.Count];
                for (int i = 0; i < _spongeSlots.Length; i++) _spongeSlots[i] = Mark("SpongeSlot", SpecialArt.Disc, 3);
            }
            _sponge.gameObject.SetActive(true);
            _sponge.sortingOrder = _renderer.sortingOrder + 2;
            var face = TopFaceLocal;
            FitOnFace(_sponge, face, Vector2.zero, 1.0f);
            int count = 0;
            for (int c = 0; c < LayerColors.Count; c++) if ((need & (1 << c)) != 0) count++;
            int k = 0;
            for (int c = 0; c < LayerColors.Count; c++)
            {
                var slot = _spongeSlots[c];
                bool needed = (need & (1 << c)) != 0;
                slot.gameObject.SetActive(needed);
                if (!needed) continue;
                bool full = (have & (1 << c)) != 0;
                Color col = LayerPalette.FrontColor((LayerColor)c);
                slot.color = full ? col : new Color(col.r, col.g, col.b, 0.35f);
                slot.sortingOrder = _renderer.sortingOrder + 3;
                float x = (k - (count - 1) * 0.5f) * 0.16f;
                slot.transform.localPosition = face + new Vector3(Size * x, -Size * 0.37f, 0f);
                slot.transform.localScale = Vector3.one * (Size * (full ? 0.094f : 0.072f) / slot.sprite.bounds.size.x);
                k++;
            }
        }

        /// <summary>M10: bağlı ataş = ataş görseli, gruba göre renk tonu (aynı renk aynı grup).</summary>
        public void SetLinkTint(int linkId)
        {
            // 2026-11-18 sarmaşık: grup rengi sarmaşığı boyamaz; aynı renk çiçek açar (aynı çiçekliler birlikte açılır).
            _linkId = linkId;
            UpdateFlower();
        }

        private SpriteRenderer _flower;
        private int _linkId;
        private static readonly Color[] FlowerTints = { new Color(1f, 0.55f, 0.78f), new Color(1f, 0.82f, 0.3f), new Color(0.62f, 0.6f, 1f), new Color(1f, 0.45f, 0.35f) };

        private void UpdateFlower()
        {
            bool on = _linkId > 0 && _clip != null && _clipHits > 0 && SpecialArt.VineFlower != null;
            if (!on) { if (_flower != null) _flower.gameObject.SetActive(false); return; }
            if (_flower == null) _flower = Mark("VineFlower", SpecialArt.VineFlower, 3);
            _flower.gameObject.SetActive(true);
            _flower.sortingOrder = _renderer.sortingOrder + 3;
            _flower.color = FlowerTints[(_linkId - 1) % FlowerTints.Length];
            FitOnFace(_flower, TopFaceLocal, new Vector2(0.02f, 0.02f), 0.36f);
        }

        /// <summary>M11: dipteki düğme (yığının sol alt köşesi).</summary>
        public void SetButton(bool has)
        {
            if (!has) { if (_button != null) _button.gameObject.SetActive(false); return; }
            if (_button == null) _button = Mark("Button", SpecialArt.Button, 6);
            _button.gameObject.SetActive(true);
            _button.sortingOrder = _renderer.sortingOrder + 6;
            _button.transform.localPosition = new Vector3(-Size * 0.3f, -Size * 0.34f, 0f);
            _button.transform.localScale = Vector3.one * (Size * 0.5f / _button.sprite.bounds.size.x);
        }

        private SpriteRenderer _crystal, _crystalGlow, _fuseSpark;
        private float _bombClock, _bombSparkAt;
        private Vector3 _bombBase;
        private float _bombScale;
        public bool IsProtected => _crystal != null && _crystal.gameObject.activeSelf;

        /// <summary>
        /// v12 deneme "koruma": kristal yığın (bir katmanı bile soyulursa bölüm kaybedilir). Üst yüzün sol üst köşesinde
        /// kristal rozeti ve yığının çevresinde buz mavisi parıltı. Katman çizimi değişmez.
        /// </summary>
        public void SetProtected(bool on)
        {
            if (!on)
            {
                if (_crystal != null) _crystal.gameObject.SetActive(false);
                if (_crystalGlow != null) _crystalGlow.gameObject.SetActive(false);
                if (_fuseSpark != null) _fuseSpark.gameObject.SetActive(false);
                return;
            }
            if (_crystalGlow == null) _crystalGlow = Mark("CrystalGlow", SpecialArt.Glow, -1);
            _crystalGlow.gameObject.SetActive(true);
            _crystalGlow.color = new Color(1f, 0.45f, 0.2f, 0.6f);
            _crystalGlow.sortingOrder = _renderer.sortingOrder - 1;
            _crystalGlow.transform.localPosition = TopFaceLocal * 0.5f;
            _crystalGlow.transform.localScale = Vector3.one * (Size * 1.5f / _crystalGlow.sprite.bounds.size.x);
            // 2026-11-21 (kullanıcı): kristal yerine ipi kıvılcım saçan, kızıl, hareketli bomba (FuseBombArt).
            if (_crystal == null) _crystal = Mark("FuseBomb", FuseBombArt.Body, 9);
            _crystal.sprite = FuseBombArt.Body;
            _crystal.gameObject.SetActive(true);
            _crystal.sortingOrder = _renderer.sortingOrder + 9;
            _bombBase = TopFaceLocal;
            _bombScale = Size * 1.15f / _crystal.sprite.bounds.size.x;
            _crystal.transform.localPosition = _bombBase;
            _crystal.transform.localScale = Vector3.one * _bombScale;
            if (_fuseSpark == null) _fuseSpark = Mark("FuseSpark", FxKit.Glow, 10);
            _fuseSpark.gameObject.SetActive(true);
            _fuseSpark.sortingOrder = _renderer.sortingOrder + 10;
            AnimateBomb(0f);
        }

        /// <summary>Yakalama: bomba işaretini verilen süre (sn) canlandırır.</summary>
        public void AnimateMarksForTest(float dt) => AnimateBomb(dt);

        /// <summary>Bomba işareti: hafif sallanma ve nefes; fitil ucunda titreşen kıvılcım, ara ara saçılan çakmalar.</summary>
        private void AnimateBomb(float dt)
        {
            if (_crystal == null || !_crystal.gameObject.activeSelf) { if (_fuseSpark != null) _fuseSpark.gameObject.SetActive(false); return; }
            _bombClock += dt;
            bool still = KatKat.UI.Motion.Reduced;
            float t = _bombClock;
            float sway = still ? 0f : Mathf.Sin(t * 2f * Mathf.PI / 1.3f) * 6f;
            float breathe = still ? 1f : 1f + 0.035f * Mathf.Sin(t * 2f * Mathf.PI / 0.9f);
            var tr = _crystal.transform;
            tr.localRotation = Quaternion.Euler(0f, 0f, sway);
            tr.localScale = Vector3.one * _bombScale * breathe;
            tr.localPosition = _bombBase;
            // Fitil ucu: sprite uzayından yığın uzayına (dönüş ve ölçekle).
            float w = _crystal.sprite.bounds.size.x * _bombScale * breathe;
            var tip = tr.localPosition + tr.localRotation * new Vector3(FuseBombArt.FuseTip.x * w, FuseBombArt.FuseTip.y * w, 0f);
            float flick = still ? 0.8f : 0.7f + 0.3f * Mathf.PerlinNoise(t * 9f, 0.37f);
            _fuseSpark.transform.localPosition = tip + new Vector3(0f, 0f, -0.002f);
            _fuseSpark.transform.localScale = Vector3.one * (Size * 0.55f * flick / _fuseSpark.sprite.bounds.size.x);
            _fuseSpark.color = new Color(1f, 0.85f - 0.25f * (1f - flick), 0.35f, 0.95f);
            var pfx = FxParticles.Active;
            if (still || pfx == null || dt <= 0f || t < _bombSparkAt) return;
            _bombSparkAt = t + 0.07f + 0.08f * Mathf.PerlinNoise(t * 3.1f, 1.7f);
            var world = transform.TransformPoint(tip);
            float a = Mathf.Lerp(-0.2f, Mathf.PI + 0.2f, Mathf.PerlinNoise(t * 7.3f, 4.1f));
            var dir = new Vector3(Mathf.Cos(a), Mathf.Abs(Mathf.Sin(a)) + 0.3f, 0f).normalized;
            float s = Size * transform.lossyScale.x;
            pfx.Emit(FxKit.Dot, true, _renderer.sortingOrder + 11, world, dir * s * 1.6f, 0.35f, s * 0.09f, s * 0.02f,
                new Color(1f, 0.95f, 0.6f, 1f), new Color(1f, 0.4f, 0.1f, 0f), gravity: -s * 4f, drag: 1.5f, stretch: 0.04f);
        }

        /// <summary>M11 geçit hayaleti: henüz açılmamış hücrede gelecek üst rengin soluk karesi.</summary>
        public readonly List<LayerColor> GhostLayers = new List<LayerColor>();

        public void SetGhost(bool on, IList<LayerColor> layers = null)
        {
            GhostLayers.Clear();
            if (!on || layers == null || layers.Count == 0) { if (_ghost != null) _ghost.gameObject.SetActive(false); return; }
            GhostLayers.AddRange(layers);
            var top = layers[layers.Count - 1];
            if (_ghost == null) _ghost = Mark("Ghost", SpecialArt.Square, 1);
            _ghost.gameObject.SetActive(true);
            Color c = LayerPalette.FrontColor(top);
            _ghost.color = new Color(c.r, c.g, c.b, 0.32f);
            _ghost.transform.localPosition = Vector3.zero;
            _ghost.transform.localScale = Vector3.one * (Size * 0.92f / _ghost.sprite.bounds.size.x);
        }

        // ---- v5 özel taş simgesi ------------------------------------------------------------------------

        private SpriteRenderer _special, _special2;
        private SpecialKind _specialKind;
        /// <summary>2026-11-26 çift roket: iki roket yan yana (satır çiftinde alt alta, sütun çiftinde yan yana), biraz küçük.</summary>
        private const float TwinScale = 0.78f, TwinGap = 0.19f;
        private Vector3 TwinShift => _specialKind.IsDoubleRocket() ? (_specialKind.IsRowRocket() ? new Vector3(0f, Size * TwinGap, 0f) : new Vector3(Size * TwinGap, 0f, 0f)) : Vector3.zero;
        private float _specialClock, _popT = 10f;

        /// <summary>Doğma animasyonunu başlatır (simge küçükten büyüyüp yaylanarak oturur).</summary>
        public void PopSpecial() => _popT = 0f;

        public SpecialKind Special => _specialKind;
        public SpriteRenderer SpecialRenderer => _special;

        /// <summary>Üst yüzde duran özel taş: roket (sütun roketi 90° döner) ya da gökkuşağı (göbek = grubun rengi).</summary>
        public void SetSpecial(SpecialKind kind, LayerColor color)
        {
            _specialKind = kind;
            if (kind == SpecialKind.None)
            {
                if (_special != null) _special.gameObject.SetActive(false);
                if (_special2 != null) _special2.gameObject.SetActive(false);
                return;
            }
            if (_special == null) _special = Mark("Special", SpecialArt.Rocket, 8);
            _special.gameObject.SetActive(true);
            _special.sprite = SpecialArt.For(kind);
            _special.sortingOrder = _renderer.sortingOrder + 8;
            _special.color = Color.white;
            Vector2 offset = TileSkin.SpecialOffset(kind);
            _special.transform.localPosition = TopFaceLocal + (Vector3)(offset * Size);
            _special.transform.localRotation = Quaternion.Euler(0f, 0f, TileSkin.SpecialAngle(kind));
            _special.transform.localScale = Vector3.one * SpecialScale();
            bool twin = kind.IsDoubleRocket();
            if (twin && _special2 == null) _special2 = Mark("Special2", SpecialArt.Rocket, 8);
            if (_special2 != null) _special2.gameObject.SetActive(twin);
            if (twin)
            {
                _special2.sprite = _special.sprite;
                _special2.sortingOrder = _special.sortingOrder;
                _special2.color = Color.white;
                _special2.transform.localRotation = _special.transform.localRotation;
                _special.transform.localPosition += TwinShift;
                _special2.transform.localPosition = _special.transform.localPosition - 2f * TwinShift;
                _special.transform.localScale *= TwinScale;
                _special2.transform.localScale = _special.transform.localScale;
            }
            // 2026-12-06 (kullanıcı: "Sanki üst üste prizma var hücrede"): gerçek 3D tahtada özel taşı 3D çizer; 2B işaret gizli.
            _special.forceRenderingOff = Hidden3D;
            if (_special2 != null) _special2.forceRenderingOff = Hidden3D;
        }

        /// <summary>Boşta özel taş: hafif nefes (ölçek) ve gökkuşağında yavaş dönüş; oyuncunun gözü takılsın.</summary>
        private void LateUpdate()
        {
            AnimateBomb(Time.unscaledDeltaTime);
            if (_waterFill != null && (_waterUnits > 0 || _waterDrain >= 0f)) AnimateWater(Time.unscaledDeltaTime);
            if (_special == null || !_special.gameObject.activeSelf) return;
            _specialClock += Time.unscaledDeltaTime;
            _popT += Time.unscaledDeltaTime;
            float baseScale = SpecialScale();
            float k = 1f + 0.012f * Mathf.Sin(_specialClock * 2f * Mathf.PI / 1.6f);
            // Doğma: 0 → 1.25 → 1 (420 ms, yaylı).
            if (_popT < 0.42f)
            {
                float x = _popT / 0.42f;
                k *= x < 0.55f ? Mathf.Lerp(0f, 1.04f, Ease.OutCubic(x / 0.55f)) : Mathf.Lerp(1.04f, 1f, Ease.InOutQuad((x - 0.55f) / 0.45f));
            }
            if (_specialKind.IsDoubleRocket()) k *= TwinScale;
            _special.transform.localScale = Vector3.one * baseScale * k;
            if (_special2 != null && _special2.gameObject.activeSelf) _special2.transform.localScale = _special.transform.localScale;
        }

        // ---- Su kipi (2026-11-25, kullanıcı: "Taşların ortasındaki şekilleri su ile dolduralım su dolu hücredeki taşların"): sulu
        // hücrenin en üst taşının ortasındaki şekil su birimi kadar dolu (üçte bir / üçte iki / tam), yüzeyi dalgalanır. Üst taş kalkınca
        // alttakinin şekli dolu gelir. Hücre dibine kadar boşalınca şekildeki su boşalır (BoardView akışı başlar).
        private int _waterUnits;
        private SpriteRenderer _waterFill;
        private float _waterClock, _waterDrain = -1f;
        private LayerColor _waterColor;
        public int WaterUnits => _waterUnits;

        /// <summary>Şekil kutusunun yüz genişliğine oranı (taş görselindeki simgeyle hizalı).</summary>
        public const float SymbolWidth = 1f; // doku taş yüzünün tamamı; oyuk şekli görselden ölçülü

        public void SetWater(int units, bool drain = false)
        {
            units = Mathf.Clamp(units, 0, 3);
            if (units == _waterUnits && !drain) { AnimateWater(0f); return; }
            if (units == 0 && _waterUnits > 0 && drain && !KatKat.UI.Motion.Reduced && _waterFill != null) _waterDrain = 0f;
            _waterUnits = units;
            if (units > 0) _waterDrain = -1f;
            if (_renderer == null) return;
            if (units > 0 && _waterFill == null) _waterFill = Mark("WaterFill", WaterArt.SymbolFill(LayerColor.Coral, 1, 0), 3);
            AnimateWater(0f);
        }

        private void AnimateWater(float dt)
        {
            if (_waterFill == null) return;
            _waterClock += dt;
            bool show = (_waterUnits > 0 && _layers.Count > 0) || _waterDrain >= 0f;
            _waterFill.gameObject.SetActive(show);
            UpdateFountain(show);
            if (!show) return;
            if (_layers.Count > 0) _waterColor = _layers[_layers.Count - 1];
            int frame = KatKat.UI.Motion.Reduced ? 0 : Mathf.FloorToInt((_waterClock + transform.position.x * 0.37f) * 10f);
            // Dolu; boşalırken seviye yukarıdan aşağı iner (su şeklin en altından akar: BoardView akışı oradan başlar).
            int level = _waterDrain >= 0f ? Mathf.RoundToInt(WaterArt.FillLevels * (1f - Mathf.Clamp01(_waterDrain))) : WaterArt.FillLevels;
            // 2026-11-28 (kullanıcı: "Parlak Sulu Beşli İkon Seti.png bunları kullanalım"): rengin sulu taş yüzü varsa taşın yüzünü
            // örter (oyuğu suyla dolu hazır görsel) ve oyuk suyunda kayan ışık katmanı; boşalırken ikisi söner. Yoksa eski dolgu.
            var icon = WaterArt.WaterIcon(_waterColor);
            _waterFill.sprite = icon != null ? icon : WaterArt.SymbolFill(_waterColor, level, frame);
            _waterFill.sortingOrder = _renderer.sortingOrder + 3;
            UpdateWaterShimmer(icon != null, frame);
            float a = 1f, sy = 1f;
            if (_waterDrain >= 0f)
            {
                // Boşalma: seviye 0,45 sn'de dibe iner.
                _waterDrain += dt / 0.45f;
                if (_waterDrain >= 1f) { _waterDrain = -1f; _waterFill.gameObject.SetActive(false); return; }
                if (icon != null) a = 1f - Mathf.Clamp01(_waterDrain);
            }
            _waterFill.color = new Color(1f, 1f, 1f, a);
            if (_waterShim != null) _waterShim.color = new Color(1f, 1f, 1f, a);
            const float pulse = 1f; // oyuğa oturur, büyüyüp küçülmez
            float w = Size * SymbolWidth * pulse / Mathf.Max(0.01f, _waterFill.sprite.bounds.size.x);
            _waterFill.transform.localPosition = TopFaceLocal - new Vector3(0f, Size * SymbolWidth * 0.5f * (1f - sy), 0f);
            _waterFill.transform.localScale = new Vector3(w, w * sy, 1f);
        }

        private SpriteRenderer _waterShim;

        /// <summary>Sulu taş yüzünün oyuk suyunda kayan ışık (yüz görselinin çocuğu: aynı yer ve boy, 1 birim).</summary>
        private void UpdateWaterShimmer(bool on, int frame)
        {
            if (!on) { if (_waterShim != null) _waterShim.enabled = false; return; }
            if (_waterShim == null)
            {
                var go = new GameObject("WaterShimmer");
                go.transform.SetParent(_waterFill.transform, false);
                _waterShim = go.AddComponent<SpriteRenderer>();
            }
            _waterShim.enabled = true;
            _waterShim.sprite = WaterArt.IconShimmer(_waterColor, frame);
            _waterShim.sortingOrder = _waterFill.sortingOrder + 1;
            float k = _waterFill.sprite.bounds.size.x / Mathf.Max(0.001f, _waterShim.sprite.bounds.size.x);
            _waterShim.transform.localScale = new Vector3(k, k, 1f);
        }

        // 2026-11-28 (kullanıcı: "3 boyutlu ortasından yükselen fişkiye" → "taşma serbest olsun, yap"): havuzun ortasından fıskiye.
        private WaterFountain _fountain;

        private void UpdateFountain(bool show)
        {
            bool want = show && WaterArt.DropStyle && WaterArt.Fountain3D &&!KatKat.UI.Motion.Reduced && _renderer != null;
            if (!want) { if (_fountain != null) _fountain.gameObject.SetActive(false); return; }
            bool fresh = false;
            if (_fountain == null)
            {
                var go = new GameObject("WaterFountain");
                go.transform.SetParent(transform, false);
                _fountain = go.AddComponent<WaterFountain>();
                fresh = true;
            }
            if (!_fountain.gameObject.activeSelf) { _fountain.gameObject.SetActive(true); fresh = true; }
            _fountain.transform.localPosition = TopFaceLocal;
            _fountain.Setup(Size * SymbolWidth, _renderer.sortingOrder, WaterArt.FountainBaseY);
            _fountain.SetPower(_waterDrain >= 0f ? 0f : 1f, fresh);
        }

        private float SpecialScale()
        {
            Vector2 box = TileSkin.SpecialBox(_specialKind);
            Vector3 bounds = _special.sprite.bounds.size;
            return Size * Mathf.Min(box.x / bounds.x, box.y / bounds.y);
        }

        /// <summary>Üst yüzün kök uzayındaki merkezi (yığın boşsa taban).</summary>
        /// 2026-12-08 (kullanıcı: "prizma ve roket kullanıldığında hücrenin alt kısmına konumlanıyorlar. Ortada kalıp patlamaları lazım"):
        /// 3D tahtada yığın kökü zaten 1. katın üst yüzünün izdüşümü; taşsız (özel taş) ya da tek katlı hücrede üst yüz kökün kendisi
        /// (önce iki kat aşağısı sayılıyordu, efektler hücrenin altından başlıyordu).
        public Vector3 TopFaceLocal => KatKat.Board3D.Board3DBridge.IsOn
            ? new Vector3(0f, Mathf.Max(0, _layers.Count - 1) * Thickness, 0f)
            : new Vector3(0f, (_layers.Count - 2) * Thickness, 0f);

        /// <summary>Yıldız rozetinin kök uzayındaki yeri: yığının ön alt kenarı, boşken taban ortası.</summary>
        // 2026-11-16 (kullanıcı: "taşların tam ortasında olsun"): yıldız üst yüzün ortasında.
        public Vector3 StarLocal => TopFaceLocal;
        /// <summary>Dip yıldızı genişliği (Size oranı); 2026-11-17 kullanıcı: "ataç ve yıldız, taşları taşıyor biraz küçükletelim" (1,3 → 1,0).</summary>
        public const float StarBoardWidth = 1.0f;

        private SpriteRenderer Mark(string name, Sprite sprite, int orderOffset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = _renderer.sortingOrder + orderOffset;
            return sr;
        }

        private bool _showDigPreview;
        private SpriteRenderer _digPreview;

        public void SetDigPreview(bool show)
        {
            _showDigPreview = show;
            UpdateDigPreview();
        }

        private void UpdateDigPreview()
        {
            bool visible = _showDigPreview && _layers.Count > 1;
            if (visible && _digPreview == null) _digPreview = Mark("NextLayer", null, 7);
            if (_digPreview == null) return;
            _digPreview.gameObject.SetActive(visible);
            if (!visible) return;

            _digPreview.sprite = KatKat.View.UiStoneArt.Chip(_layers[_layers.Count - 2]);
            _digPreview.sortingOrder = _renderer.sortingOrder + 7;
            FitOnFace(_digPreview, TopFaceLocal, new Vector2(0.30f, -0.27f), 0.30f);
        }

        private void UpdateMarks()
        {
            UpdateDigPreview();
            if (_renderer == null) return;
            if (_clipHits > 0 && _clip == null)
            {
                _clip = Mark("Clip", SpecialArt.Clip(false), 1);
                for (int i = 0; i < _dots.Length; i++) _dots[i] = Mark("ClipDot", ProceduralArt.DotSprite, 2);
            }
            if (_hasStar && _star == null) _star = Mark("Star", SpecialArt.V6("tripo/bottom-star") ?? ProceduralArt.StarSprite, 2);

            var face = TopFaceLocal;
            if (_clip != null)
            {
                _clip.gameObject.SetActive(_clipHits > 0);
                _clip.sortingOrder = _renderer.sortingOrder + 1;
                // Sarmaşık (2026-11-18): 2 vuruşta kalın, 1 vuruşta ince.
                if (_clipHits > 0) { var v = SpecialArt.Vine(_clipHits); if (v != null) _clip.sprite = v; }
                // v4 ataş kıskacı: renk kilidinin altın asma kilidiyle karışmasın diye büyük ve gümüş, yüzün üst yarısında.
                FitOnFace(_clip, face, Vector2.zero, TileSkin.ClipBoardWidth); // 2026-11-16: tam ortada, büyük
                _clip.color = Color.white;
                for (int i = 0; i < _dots.Length; i++)
                {
                    var d = _dots[i];
                    d.gameObject.SetActive(i < _clipHits);
                    d.sortingOrder = _renderer.sortingOrder + 2;
                    float off = _clipHits == 2 ? (i == 0 ? -0.11f : 0.11f) : 0f;
                    d.transform.localPosition = face + new Vector3(Size * off, -Size * 0.44f, 0f);
                    d.transform.localScale = Vector3.one * Size * 0.2f;
                }
            }
            UpdateIce(face);
            UpdateLock(face);
            UpdateGravel(face);
            UpdateEnvelope(face);
            UpdateRotor();
            UpdateFlower();
            if (_waterFill != null) AnimateWater(0f);
            if (_star != null)
            {
                _star.gameObject.SetActive(_hasStar);
                _star.sortingOrder = _renderer.sortingOrder + 5; // alttaki satırın yığını rozeti örtmesin
                _star.transform.localPosition = _showDigPreview ? StarLocal + new Vector3(Size * 0.30f, Size * 0.27f, 0f) : StarLocal;
                // Sprite boyutundan bağımsız (Tripo yıldızı 512 px; eski çizim 1 birim).
                _star.transform.localScale = Vector3.one * Size * (_showDigPreview ? 0.30f : StarBoardWidth) / Mathf.Max(0.01f, _star.sprite.bounds.size.x);
                _star.color = Color.white;
            }
        }

        /// <summary>Sprite'ı üst yüze, verilen genişlik oranında yerleştirir (sprite boyutundan bağımsız).</summary>
        private void FitOnFace(SpriteRenderer sr, Vector3 face, Vector2 offset, float widthRatio)
        {
            float w = sr.sprite.bounds.size.x;
            sr.transform.localPosition = face + new Vector3(Size * offset.x, Size * offset.y, 0f);
            sr.transform.localScale = Vector3.one * (Size * widthRatio / w);
        }

        private void UpdateIce(Vector3 face)
        {
            bool on = _iceHits > 0 && !HideIce3D;
            // v5: buz kodla çizilen, taş yüzüyle aynı yuvarlatılmış kare blok (kullanıcı: "buz efekti tam oturmamış";
            // paketteki kabuk görselinin saydam kenarı yüzden küçük bir çıkartma gibi duruyordu). Taş rengi altından okunur;
            // iki vuruşlu buz daha opak, tek vuruşu kalan buz çatlaklı. Mantıksal kutu değişmedi.
            if (on && _ice == null) _ice = Mark("Ice", SpecialArt.Ice(false), 2);
            if (_iceFill != null) _iceFill.gameObject.SetActive(false);
            if (_ice == null) return;
            _ice.gameObject.SetActive(on);
            if (!on) return;
            _ice.sortingOrder = _renderer.sortingOrder + 2;
            _ice.sprite = SpecialArt.Ice(_iceHits < 2);
            _ice.color = Color.white;
            FitOnFace(_ice, face, Vector2.zero, TileSkin.IceWidth);
        }

        private void UpdateLock(Vector3 face)
        {
            bool on = _lockRemaining > 0;
            if (on && _lock == null)
            {
                // v4 montajı: ayrı kilit kayışı (arkada) + ayrı altın asma kilit (önde). Yoksa v2 birleşik görsel.
                var ribbon = TileSkin.Sprite("mechanics/lock-ribbon");
                var padlock = PremiumArt.V4("icons/lock");
                if (ribbon != null && padlock != null)
                {
                    _lockRibbon = Mark("LockRibbon", ribbon, 2);
                    _lock = Mark("Lock", padlock, 3);
                }
                else _lock = Mark("Lock", PremiumArt.Get("ov_lock") ?? ProceduralArt.ClipSprite, 2);
                _lockChip = Mark("LockColor", PremiumArt.Chip(_lockColor) ?? ProceduralArt.StarSprite, 4);
                _lockCountShadow = Count("LockCountShadow", new Color(0.29f, 0.21f, 0.18f, 1f), 5);
                _lockCount = Count("LockCount", Color.white, 6);
            }
            if (_lock == null) return;
            _lock.gameObject.SetActive(on);
            if (_lockRibbon != null) _lockRibbon.gameObject.SetActive(on);
            _lockChip.gameObject.SetActive(on);
            _lockCount.gameObject.SetActive(on);
            _lockCountShadow.gameObject.SetActive(on);
            if (!on) return;
            _lock.color = Color.white;
            if (_lockRibbon != null)
            {
                _lockRibbon.sortingOrder = _renderer.sortingOrder + 2;
                FitOnFace(_lockRibbon, face, TileSkin.RibbonOffset, TileSkin.RibbonWidth);
                _lock.sortingOrder = _renderer.sortingOrder + 3;
                FitOnFace(_lock, face, TileSkin.LockOffset, TileSkin.LockWidth);
            }
            else
            {
                _lock.sortingOrder = _renderer.sortingOrder + 2;
                FitOnFace(_lock, face, new Vector2(0f, 0.04f), 0.98f);
            }
            // Hedef renk taşı + kalan sayı sağ altta: kilit rengi şekil işaretiyle de okunur (rehber §7).
            _lockChip.sprite = PremiumArt.Chip(_lockColor) ?? _lockChip.sprite;
            _lockChip.sortingOrder = _renderer.sortingOrder + 4;
            FitOnFace(_lockChip, face, new Vector2(0.3f, -0.3f), 0.38f);
            string n = _lockRemaining.ToString();
            _lockCount.text = _lockCountShadow.text = n;
            var p = face + new Vector3(Size * 0.3f, -Size * 0.31f, 0f);
            float cs = Size * 0.3f;
            _lockCount.transform.localPosition = p;
            _lockCountShadow.transform.localPosition = p + new Vector3(Size * 0.012f, -Size * 0.016f, 0f);
            _lockCount.transform.localScale = _lockCountShadow.transform.localScale = new Vector3(cs, cs, 1f);
            _lockCount.GetComponent<MeshRenderer>().sortingOrder = _renderer.sortingOrder + 6;
            _lockCountShadow.GetComponent<MeshRenderer>().sortingOrder = _renderer.sortingOrder + 5;
        }

        /// <summary>
        /// Mühürlü zarf: paketteki zarf + mühür yerinde mühür renginin taşı (renk şekil işaretiyle de okunur, rehber §7).
        /// Zarf yığının üst yüzünü örter ama yan şeritler görünür: içerik rastgele değildir (rehber §10 M07).
        /// </summary>
        private void UpdateEnvelope(Vector3 face)
        {
            if (_hasEnvelope && _envelope == null)
            {
                _envelope = Mark("Envelope", TileSkin.Sprite("mechanics/envelope-closed") ?? PremiumArt.Get("ov_envelope") ?? ProceduralArt.StarSprite, 2);
                _envelopeDisc = Mark("SealDisc", ProceduralArt.DiscSprite, 3);
                _envelopeSeal = Mark("Seal", PremiumArt.Chip(_envelopeColor) ?? ProceduralArt.StarSprite, 4);
            }
            if (_envelope == null) return;
            _envelope.gameObject.SetActive(_hasEnvelope);
            _envelopeDisc.gameObject.SetActive(_hasEnvelope);
            _envelopeSeal.gameObject.SetActive(_hasEnvelope);
            if (!_hasEnvelope) return;
            _envelope.sortingOrder = _renderer.sortingOrder + 2;
            _envelope.color = Color.white;
            FitOnFace(_envelope, face, Vector2.zero, TileSkin.EnvelopeWidth);
            // Krem disk paketteki kırmızı mührü tamamen örter; her mühür rengi zarf zemininden ayrışır.
            _envelopeDisc.sortingOrder = _renderer.sortingOrder + 3;
            FitOnFace(_envelopeDisc, face, TileSkin.SealOffset, 0.28f);
            _envelopeSeal.sprite = PremiumArt.Chip(_envelopeColor) ?? _envelopeSeal.sprite;
            _envelopeSeal.sortingOrder = _renderer.sortingOrder + 4;
            FitOnFace(_envelopeSeal, face, TileSkin.SealOffset, 0.21f);
        }

        /// <summary>Döner taban düğmesi (paketteki altın dönüş tabanı, küçük). Dokunma alanı BoardView.TryRotorAt.</summary>
        private void UpdateRotor()
        {
            if (_hasRotor && _rotor == null) _rotor = Mark("Rotor", PremiumArt.V4("mechanics/rotor-base") ?? PremiumArt.Get("ov_rotor") ?? ProceduralArt.StarSprite, 6);
            if (_rotor == null) return;
            _rotor.gameObject.SetActive(_hasRotor);
            if (!_hasRotor) return;
            _rotor.sortingOrder = _renderer.sortingOrder + 6;
            _rotor.color = _rotorActive ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            float w = _rotor.sprite.bounds.size.x;
            _rotor.transform.localPosition = RotorLocal;
            _rotor.transform.localScale = Vector3.one * (Size * 0.38f / w);
        }

        /// <summary>Dünya uzayında gerçek metin (kilit sayacı). Yerleşik yazı tipi; resim değil.</summary>
        private TextMesh Count(string name, Color color, int orderOffset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<TextMesh>();
            // Nunito 800 (ağırlık fonttan; sahte kalınlık yok).
            var font = KatKat.UI.UiTypography.WorldBold;
            t.font = font;
            t.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            t.fontSize = 64;
            t.characterSize = 0.1f;
            t.fontStyle = FontStyle.Normal;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.color = color;
            t.GetComponent<MeshRenderer>().sortingOrder = _renderer.sortingOrder + orderOffset;
            return t;
        }

        private void Rebuild()
        {
            if (_mesh == null) return;
            _renderer.forceRenderingOff = Hidden3D;
            _shadow.forceRenderingOff = Hidden3D;
            _builder.Clear();
            float t = Thickness;
            var faceSize = new Vector2(Size, Size);
            _renderer.sharedMaterial = Thick ? ProceduralArt.ThickStoneMaterial : ProceduralArt.LayerMaterial;
            if (Thick)
            {
                // Taban yuvası tahta tepsisinde; soyulan katman kendi ağında uçar, yerinde kenar şeridi kalmaz.
                int m = _layers.Count;
                var sz = new Vector2(Size * ThickSpriteW, Size * ThickSpriteH);
                for (int k = 0; k < m; k++)
                {
                    float fy = Size * 0.5f + (k - 1) * t; // gövde uzayında k. katmanın üst yüz merkezi
                    _builder.AddUvQuad(new Vector2(0f, fy - Size * ThickFaceDy), sz, ThickTint(_layers[k]), ThickUv(_layers[k]));
                }
                _builder.ApplyTo(_mesh);
                // Temas gölgesi en alttaki taşın tabanında (üst yüzden bir katman aşağıda).
                _shadow.transform.localPosition = new Vector3(0f, -2f * t - Size * 0.04f, 0f);
                _shadow.transform.localScale = new Vector3(Size * 1.1f, Size * ThickFaceY * 1.1f, 1f);
                _shadow.enabled = m > 0;
                UpdateMarks();
                return;
            }
            if (_showBase)
            {
                // Aktif hücrenin silik taban yuvası.
                _builder.AddQuad(new Vector2(0f, Size * 0.5f - t * 1.1f), faceSize * 0.96f, _slot, Vector2.zero, 0f, 1f, LayerMeshBuilder.Flat);
            }
            int n = _layers.Count;
            for (int k = 0; k < n; k++) AddLayer(k, _layers[k], faceSize, t, true);
            if (_detachedRim.HasValue) AddLayer(n, _detachedRim.Value, faceSize, t, false);
            _builder.ApplyTo(_mesh);
            _shadow.transform.localPosition = new Vector3(0f, -t * 1.6f, 0f);
            _shadow.transform.localScale = new Vector3(Size * 1.12f, Size * 1.08f, 1f);
            _shadow.enabled = (n > 0 || _detachedRim.HasValue);
            UpdateMarks();
        }

        private void AddLayer(int k, LayerColor c, Vector2 faceSize, float t, bool withFace)
        {
            float y = Size * 0.5f + (k - 1) * t;
            _builder.AddQuad(new Vector2(0f, y - t * RimDrop), faceSize, LayerPalette.RimColor(c), Vector2.zero, 0f, 1f, LayerMeshBuilder.Side, Thick ? t / Size : 1f);
            if (withFace) _builder.AddQuad(new Vector2(0f, y), faceSize, LayerPalette.FrontColor(c), LayerPalette.IconCell(c), 1f);
        }
    }
}
