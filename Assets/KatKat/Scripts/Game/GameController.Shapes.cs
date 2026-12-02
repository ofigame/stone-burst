using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.UI;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-02 iki katlı bölüm testi (yalnız <c>StoneBurst.exe -shapetest</c>; diğer bölümler etkilenmez). Kullanıcı:
    /// "bölüm iki kat olacak. ilk katta … şekiller olacak; sürükle bırak yer değiştir yöntemi ile patlatma; ilk katmanda hamle
    /// sınırı olmayacak fakat patlayanlar yerine yeni gelenlerin bir sınırı olacak; ilk katman kilitlenene kadar veya tamamen
    /// temizlenene kadar alt katmana dokunulamayacak; … alt katman mevcut oyunumuz gibi oynanacak; ilk katmanda kalanlar oldukları
    /// yerde kalacaklar fakat bitişiğinde patlama olunca temizlenecek"; "alt katmandaki taşlar kare bir taşa sabit, hücre çukuru
    /// yerine kare yuva"; "üst kat düz patlama, alt katı etkilemez; kalan şekil temizlenince alttaki taş hemen oynanır; alt kat
    /// hamle sınırı şimdiki gibi, alt kat bitince bölüm biter".
    /// Kurallar <see cref="ShapeGrid"/>; kalan şekiller çekirdekte tek vuruşluk sarmaşıktır (seçilemez, bitişik soyulmayla çözülür),
    /// sarmaşık çizilmez (<see cref="StackView.HideClipArt"/>), şekil görünür. Zemin kare taş + kare yuva (<see cref="TrayArt.SquareSockets"/>).
    /// </summary>
    public sealed partial class GameController
    {
        public const int ShapeRefill = 24;
        private bool _shapePending, _shapeOn;
        private ShapeGrid _sg;
        private SpriteRenderer[] _sgR;
        private Transform _sgRoot;
        private bool _sgBusy, _sgBottom, _sgPress;
        private Vector2 _sgStart;
        private int _sgCell = -1;
        private RectTransform _sgPill;
        private Text _sgText;
        private int _sgSeed = 7;

        public bool ShapePhaseActive => _shapeOn && !_sgBottom;
        public ShapeGrid ShapeGridForTest => _sg;

        // ---- Açılış ---------------------------------------------------------------------------------------

        /// <summary>Komut satırında "-shapetest" varsa açılışta iki katlı test bölümü açılır.</summary>
        private bool TryShapeTestStart()
        {
            foreach (var a in System.Environment.GetCommandLineArgs())
                if (a == "-shapetest") { StartShapeTest(); return true; }
            return false;
        }

        /// <summary>İki katlı test bölümü: alt kat 6. bölümün tahtası ve görevi (hamle sınırı aynı).</summary>
        public void StartShapeTest(int seed = 7)
        {
            var asset = Res.Load<TextAsset>("Levels/level_006");
            if (asset == null) { Debug.LogError("[KatKat] Levels/level_006 yok"); return; }
            var d = KatKat.Levels.LevelParser.Parse(asset.text, "shape_test");
            d.Id = "shape_test";
            _sgSeed = seed;
            _menu.Hide();
            _hud.HidePanel();
            _levelIndex = 5;
            _nextKind = KatKat.Meta.SessionKind.Custom;
            _shapePending = true;
            Begin(d, 5);
        }

        /// <summary>Begin'de tahta kurulmadan: test bölümü bayrakları (kare yuva, sarmaşık yerine şekil).</summary>
        private void ShapesPrepare()
        {
            _shapeOn = _shapePending;
            _shapePending = false;
            TrayArt.SquareSockets = _shapeOn;
            StackView.HideClipArt = _shapeOn;
            if (!_shapeOn) ShapesClear();
        }

        /// <summary>Tahta kurulduktan sonra (ve yeniden başlatmada): üst katı doldurur.</summary>
        private void ShapesBegin()
        {
            ShapesClear();
            if (!_shapeOn) return;
            var b = _session.State.Board;
            var act = new bool[b.Width * b.Height];
            for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) act[y * b.Width + x] = b[x, y].Active;
            _sg = new ShapeGrid(b.Width, b.Height, act, ShapeArt.Count, ShapeRefill, _sgSeed);
            _sgBottom = false;
            _sgRoot = new GameObject("ShapeLayer").transform;
            _sgRoot.SetParent(_board.transform, false);
            // Kare taş + kare yuva: her hücrede taşların altında (zemin 2, yığın gölgesi 9+).
            for (int i = 0; i < act.Length; i++)
            {
                if (!act[i]) continue;
                var slab = new GameObject("Slab" + i).AddComponent<SpriteRenderer>();
                slab.transform.SetParent(_sgRoot, false);
                slab.sprite = ShapeArt.Slab;
                slab.sortingOrder = 4;
                var p = ShapePos(i);
                slab.transform.localPosition = new Vector3(p.x, p.y + SlabDy, 0f);
                slab.transform.localScale = Vector3.one * ShapeLocalCell;
            }
            _sgR = new SpriteRenderer[act.Length];
            for (int i = 0; i < act.Length; i++) if (_sg.Has(i)) _sgR[i] = MakeShape(i, _sg.Kind[i]);
            _board.ClipCleared = OnShapeClipCleared;
            BuildShapePill();
            UpdateShapePill();
        }

        private void ShapesClear()
        {
            if (_sgRoot != null) Kill(_sgRoot.gameObject);
            _sgRoot = null;
            _sgR = null;
            _sg = null;
            _sgBusy = _sgPress = false;
            _sgBottom = false;
            StopAllShapeRoutines();
            if (_sgPill != null) Kill(_sgPill.gameObject);
            _sgPill = null;
            _sgText = null;
        }

        private readonly List<Coroutine> _sgRoutines = new List<Coroutine>();
        private void StopAllShapeRoutines() { foreach (var c in _sgRoutines) if (c != null) StopCoroutine(c); _sgRoutines.Clear(); }

        private float ShapeLocalCell => _board.WorldCell / Mathf.Max(1e-4f, _board.transform.lossyScale.x);
        /// <summary>Kare taşın hücre merkezine göre dikey kayması (yığının oturduğu yüz).</summary>
        private const float SlabDy = 0f;

        private Vector3 ShapePos(int i) => ShapePos(i % _sg.Width, (float)(i / _sg.Width));
        private Vector3 ShapePos(int x, float y)
        {
            var a = _board.CellCenter(x, 0);
            float pitchY = _board.CellCenter(0, Mathf.Min(1, _sg.Height - 1)).y - _board.CellCenter(0, 0).y;
            if (_sg.Height <= 1) pitchY = -ShapeLocalCell;
            return new Vector3(a.x, a.y + pitchY * y, -0.6f);
        }

        private static void Kill(GameObject go) { if (Application.isPlaying) Destroy(go); else DestroyImmediate(go); }

        private SpriteRenderer MakeShape(int i, int kind)
        {
            var go = new GameObject("Shape" + i);
            go.transform.SetParent(_sgRoot, false);
            // Üst kat karosu: alt kattaki taşı örter (şekil kalktıkça alt kat görünür).
            var plate = new GameObject("Plate").AddComponent<SpriteRenderer>();
            plate.transform.SetParent(go.transform, false);
            plate.sprite = SpecialArt.Square;
            plate.color = new Color(0.97f, 0.94f, 0.87f, 0.97f);
            plate.sortingOrder = 848;
            plate.transform.localScale = Vector3.one * 1.12f;
            var sh = new GameObject("PlateShade").AddComponent<SpriteRenderer>();
            sh.transform.SetParent(go.transform, false);
            sh.sprite = SpecialArt.Square;
            sh.color = new Color(0.55f, 0.48f, 0.38f, 0.55f);
            sh.sortingOrder = 847;
            sh.transform.localScale = Vector3.one * 1.12f;
            sh.transform.localPosition = new Vector3(0.02f, -0.05f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = ShapeArt.Get(kind);
            sr.sortingOrder = 850;
            go.transform.localPosition = ShapePos(i);
            go.transform.localScale = Vector3.one * ShapeLocalCell * 0.8f;
            return sr;
        }

        private static void FadeShape(SpriteRenderer r, float a)
        {
            if (r == null) return;
            foreach (var s in r.GetComponentsInChildren<SpriteRenderer>())
            {
                var c = s.color;
                c.a = s == r ? a : (s.name == "Plate" ? 0.97f : 0.55f) * a;
                s.color = c;
            }
        }

        // ---- Sayaç ----------------------------------------------------------------------------------------

        private void BuildShapePill()
        {
            var parent = (RectTransform)_hud.Canvas.transform;
            _sgPill = UiFactory.Rect("ShapePill", parent);
            // Ekranın altında (tahtanın altı boş; üstte görev şeridi var).
            _sgPill.anchorMin = _sgPill.anchorMax = new Vector2(0.5f, 0f);
            _sgPill.sizeDelta = new Vector2(620f, 84f);
            _sgPill.anchoredPosition = new Vector2(0f, 150f);
            var bg = Ui3.Surface("Bg", _sgPill, 38f, Ui3.Purple, Ui3.PurpleDark, 0f, 4f, Ui3.Brass);
            UiFactory.Stretch(bg.rectTransform);
            _sgText = UiFactory.Title("Text", _sgPill, "", 36, Color.white, Ui3.PurpleDark);
            UiFactory.Stretch(_sgText.rectTransform, 24f, 24f, 4f, 8f);
            _sgText.enableAutoSizing = true; _sgText.fontSizeMax = 36; _sgText.fontSizeMin = 20;
        }

        private void UpdateShapePill()
        {
            if (_sgPill == null) return;
            if (_sgText != null) _sgText.text = _sgBottom ? Loc.T("shape.bottom") : Loc.F("shape.refill", _sg != null ? _sg.RefillLeft : 0);
        }

        /// <summary>Yakalama: hücrenin alt kat taşlarını kaldırır (boş kare yuva görünsün).</summary>
        public void ShapeEmptyCellForTest(int x, int y) { _session.State.Board[x, y].Layers.Clear(); _board.Sync(_session.State); }

        // ---- Girdi ---------------------------------------------------------------------------------------

        /// <summary>Update'te: şekil aşamasında bütün tahta girdisini tüketir (alt kata dokunulamaz).</summary>
        private bool ShapeTick()
        {
            if (!_shapeOn || _sg == null) return false;
            UpdateShapePill();
            if (_sgBottom) return false;
            if (_hud.PanelOpen || _menu.IsOpen) return true;
            bool down, held; Vector2 pos;
            if (Input.touchCount > 0)
            {
                var t = Input.GetTouch(0);
                pos = t.position;
                down = t.phase == TouchPhase.Began;
                held = t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled;
            }
            else
            {
                pos = Input.mousePosition;
                down = Input.GetMouseButtonDown(0);
                held = Input.GetMouseButton(0);
            }
            if (_sgBusy) { _sgPress = false; return true; }
            if (down)
            {
                if (UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()) return false;
                var world = _cam.ScreenToWorldPoint(pos);
                if (_board.TryCellAt(world, out int x, out int y) && _sg.Has(_sg.Index(x, y)))
                {
                    _sgPress = true; _sgStart = pos; _sgCell = _sg.Index(x, y);
                    Haptics.Tick();
                }
                return true;
            }
            if (_sgPress)
            {
                var d = pos - _sgStart;
                if (d.magnitude > CellScreenSize() * 0.3f)
                {
                    _sgPress = false;
                    int cx = _sgCell % _sg.Width, cy = _sgCell / _sg.Width;
                    if (Mathf.Abs(d.x) >= Mathf.Abs(d.y)) cx += d.x > 0f ? 1 : -1; else cy += d.y > 0f ? -1 : 1; // ekranda yukarı → satır −1
                    if (_sg.In(cx, cy)) ShapeSwap(_sgCell, _sg.Index(cx, cy));
                }
                else if (!held) _sgPress = false;
            }
            return true;
        }

        /// <summary>Testler/yakalama: iki hücreyi değiştirmeyi dener (animasyonsuz). Geçerliyse true.</summary>
        public bool ShapeSwapForTest(int a, int b)
        {
            var steps = _sg.TrySwap(a, b);
            if (steps == null) return false;
            RebuildShapes();
            AfterShapeSteps();
            return true;
        }

        /// <summary>Testler/yakalama: geçerli ilk yer değiştirmeyi yapar.</summary>
        public bool ShapeAutoSwapForTest()
        {
            for (int i = 0; i < _sg.Kind.Length; i++)
            {
                int x = i % _sg.Width;
                if (x + 1 < _sg.Width && _sg.CanSwap(i, i + 1)) return ShapeSwapForTest(i, i + 1);
                if (i + _sg.Width < _sg.Kind.Length && _sg.CanSwap(i, i + _sg.Width)) return ShapeSwapForTest(i, i + _sg.Width);
            }
            return false;
        }

        private void RebuildShapes()
        {
            for (int i = 0; i < _sgR.Length; i++)
            {
                if (_sgR[i] != null) Kill(_sgR[i].gameObject);
                _sgR[i] = _sg.Has(i) ? MakeShape(i, _sg.Kind[i]) : null;
            }
        }

        private void ShapeSwap(int a, int b)
        {
            if (!_sg.Has(a) || !_sg.Has(b)) return;
            _sgRoutines.Add(StartCoroutine(SwapRoutine(a, b)));
        }

        private IEnumerator Tween(float dur, System.Action<float> step)
        {
            for (float t = 0f; t < dur; t += Time.deltaTime) { step(Mathf.Clamp01(t / dur)); yield return null; }
            step(1f);
        }

        private IEnumerator SwapRoutine(int a, int b)
        {
            _sgBusy = true;
            var ra = _sgR[a]; var rb = _sgR[b];
            Vector3 pa = ShapePos(a), pb = ShapePos(b);
            var steps = _sg.TrySwap(a, b);
            yield return Tween(0.14f, u => { float e = Ease.InOutQuad(u); if (ra) ra.transform.localPosition = Vector3.Lerp(pa, pb, e); if (rb) rb.transform.localPosition = Vector3.Lerp(pb, pa, e); });
            if (steps == null)
            {
                // Eşleşme yok: geri döner.
                Haptics.Light();
                yield return Tween(0.14f, u => { float e = Ease.InOutQuad(u); if (ra) ra.transform.localPosition = Vector3.Lerp(pb, pa, e); if (rb) rb.transform.localPosition = Vector3.Lerp(pa, pb, e); });
                _sgBusy = false;
                yield break;
            }
            _sgR[a] = rb; _sgR[b] = ra;
            int chain = 0;
            foreach (var s in steps)
            {
                // Patlama: büyüyüp söner, kıvılcım.
                var pops = new List<SpriteRenderer>();
                foreach (var i in s.Cleared) { if (_sgR[i] != null) pops.Add(_sgR[i]); _sgR[i] = null; }
                if (!_sound.PlayV17("jelly-pop", chain * 1.5f, 0.9f)) _sound.Play(Sfx.Peel, chain);
                if (chain == 0) Haptics.Light(); else Haptics.Medium();
                float baseS = ShapeLocalCell * 0.8f;
                yield return Tween(0.2f, u =>
                {
                    foreach (var p in pops)
                    {
                        if (p == null) continue;
                        p.transform.localScale = Vector3.one * baseS * (1f + 0.35f * u);
                        FadeShape(p, 1f - u);
                    }
                });
                foreach (var p in pops) if (p != null) Kill(p.gameObject);
                // Düşme ve yeni gelenler.
                var moving = new List<(SpriteRenderer r, Vector3 from, Vector3 to)>();
                var tmp = (SpriteRenderer[])_sgR.Clone();
                foreach (var (from, to) in s.Falls) { var r = tmp[from]; _sgR[to] = r; if (_sgR[from] == r) _sgR[from] = null; if (r != null) moving.Add((r, ShapePos(from), ShapePos(to))); }
                var perCol = new Dictionary<int, int>();
                foreach (var sp in s.Spawns) { int col = sp.cell % _sg.Width; perCol[col] = perCol.TryGetValue(col, out int n) ? n + 1 : 1; }
                foreach (var sp in s.Spawns)
                {
                    int col = sp.cell % _sg.Width, row = sp.cell / _sg.Width;
                    var r = MakeShape(sp.cell, sp.kind);
                    var from = ShapePos(col, row - perCol[col] - 0.3f);
                    r.transform.localPosition = from;
                    _sgR[sp.cell] = r;
                    moving.Add((r, from, ShapePos(sp.cell)));
                }
                if (moving.Count > 0)
                    yield return Tween(0.24f, u => { float e = u * u; foreach (var m in moving) if (m.r) m.r.transform.localPosition = Vector3.LerpUnclamped(m.from, m.to, e); });
                UpdateShapePill();
                chain++;
            }
            AfterShapeSteps();
            _sgBusy = false;
        }

        private void AfterShapeSteps()
        {
            UpdateShapePill();
            if (_sg.Cleared || _sg.Locked) EnterBottomPhase();
        }

        /// <summary>Üst kat kilitlendi ya da temizlendi: kalan şekiller sarmaşık olur, alt kat oynanır.</summary>
        private void EnterBottomPhase()
        {
            if (_sgBottom) return;
            _sgBottom = true;
            var b = _session.State.Board;
            for (int i = 0; i < _sg.Kind.Length; i++)
                if (_sg.Has(i)) b[i % _sg.Width, i / _sg.Width].ClipHitsRemaining = 1;
            _board.Sync(_session.State);
            UpdateShapePill();
            _hud.ShowToast(Loc.T(_sg.Cleared ? "shape.cleared" : "shape.locked"), 2.6f);
            _sound.PlayV17("star-gain");
            Haptics.Medium();
            RefreshHint();
            if (_sgRoot != null) _sgRoutines.Add(StartCoroutine(Tween(0.35f, u =>
            {
                // kalan şekiller hafifçe söner: artık engel
                if (_sgR == null) return;
                foreach (var r in _sgR) if (r != null) { var c = r.color; c.r = c.g = c.b = Mathf.Lerp(1f, 0.82f, u); r.color = c; }
            })));
        }

        /// <summary>Alt kattaki bitişik patlama kalan şekli çözdü: şekil patlar, alttaki taş oynanır.</summary>
        private void OnShapeClipCleared(int x, int y, int remaining)
        {
            if (!_shapeOn || _sg == null || remaining > 0) return;
            int i = _sg.Index(x, y);
            var r = _sgR[i];
            _sgR[i] = null;
            _sg.Kind[i] = ShapeGrid.Empty;
            if (r == null) return;
            float baseS = r.transform.localScale.x;
            _sgRoutines.Add(StartCoroutine(PopAway(r, baseS)));
        }

        private IEnumerator PopAway(SpriteRenderer r, float baseS)
        {
            yield return Tween(0.22f, u =>
            {
                if (r == null) return;
                r.transform.localScale = Vector3.one * baseS * (1f + 0.4f * u);
                FadeShape(r, 1f - u);
            });
            if (r != null) Kill(r.gameObject);
        }
    }
}
