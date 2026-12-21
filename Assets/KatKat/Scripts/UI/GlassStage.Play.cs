using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>Cam Atlas: girdi, hamle çözümü ve F4 hareket takvimi (kırılış 0–76 yükselme / 76–120 sönme, yerçekimi 128'de,
    /// roket ışını 164, bomba halkası 186, prizma 108+156, kazanış C4).</summary>
    public sealed partial class GlassStage
    {
        private readonly Stack<GlassState> _undo = new Stack<GlassState>();
        private readonly List<GlassAction> _hist = new List<GlassAction>();
        private bool _busy, _over, _targeting, _railDrag, _swapped;
        private float _idle, _dropIntro;
        private int _hintShown, _selected = -1, _downCell = -1;
        private Vector2 _downPos;
        private RectTransform _openSheet;
        private readonly System.Random _rng = new System.Random(20261220);

        private bool CanAct => !_busy && !_over && _openSheet == null;

        // ---- Saat -----------------------------------------------------------------------------------------------------------
        private sealed class Tw
        {
            public float Start, Dur;
            public Action<float> F;
            public Action Done;
            public string Tag;
        }

        private readonly List<Tw> _tw = new List<Tw>(), _twAdd = new List<Tw>();
        private float _now;

        private void T(float delay, float dur, Action<float> f, Action done = null, string tag = null) =>
            _twAdd.Add(new Tw { Start = _now + delay, Dur = Mathf.Max(0.0001f, dur), F = f, Done = done, Tag = tag });

        private void After(float delay, Action a) => T(delay, 0f, null, a);

        private void KillTweens(string tag = null)
        {
            if (tag == null) { _tw.Clear(); _twAdd.Clear(); return; }
            _tw.RemoveAll(t => t.Tag == tag);
            _twAdd.RemoveAll(t => t.Tag == tag);
        }

        /// <summary>Sahne saati (Update çağırır; yakalama araçları kare kare de ilerletebilir).</summary>
        public void Tick(float dt)
        {
            Relayout();
            _now += dt;
            if (_twAdd.Count > 0) { _tw.AddRange(_twAdd); _twAdd.Clear(); }
            for (int k = 0; k < _tw.Count; k++)
            {
                var t = _tw[k];
                if (_now < t.Start) continue;
                float p = Mathf.Clamp01((_now - t.Start) / t.Dur);
                bool dead = false;
                try { t.F?.Invoke(p); }
                catch (MissingReferenceException) { dead = true; }
                catch (NullReferenceException) { dead = true; }
                if (p >= 1f || dead)
                {
                    _tw.RemoveAt(k--);
                    if (!dead)
                    {
                        try { t.Done?.Invoke(); }
                        catch (MissingReferenceException) { }
                    }
                }
            }
            Ambient();
            if (CanAct && !_railDrag && _downCell < 0)
            {
                _idle += dt;
                // P0.1: 3.5 s'de gerçek duruma göre yararlı hamle, 7 s'de yolu çiz.
                if (_hintShown == 0 && _idle >= 3.5f || _hintShown == 1 && _idle >= 7f) ShowHint();
            }
        }

        /// <summary>Nesneyi hemen gizler ve siler; düzenleyici yakalamasında da (Destroy orada çalışmaz) gerçekten kalkar.</summary>
        private static void Kill(Component c) { if (c) Kill(c.gameObject); }

        private static void Kill(GameObject go)
        {
            if (!go) return;
            go.SetActive(false);
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private static void KillChildren(Transform t)
        {
            if (!t) return;
            for (int i = t.childCount - 1; i >= 0; i--) Kill(t.GetChild(i).gameObject);
        }

        /// <summary>Yakalama/test: bütün hareketleri bitirir.</summary>
        public void FastForward()
        {
            for (int i = 0; i < 4000 && (_tw.Count > 0 || _twAdd.Count > 0); i++) Tick(1f / 30f);
        }

        /// <summary>Hiçbir şey resim gibi durmasın: zemin ışıkları nefes alır, özel taşların halesi atar, kol hafifçe süzülür.</summary>
        private void Ambient()
        {
            float s = 1f + 0.035f * Mathf.Sin(_now * 0.9f);
            _glowA.rectTransform.localScale = new Vector3(s, s, 1f);
            _glowB.rectTransform.localScale = new Vector3(2f - s, 2f - s, 1f);
            for (int i = 0; i < N; i++)
            {
                var v = _sv[i];
                if (v?.Halo == null || !v.Halo) continue;
                float a = 0.45f + 0.35f * (0.5f + 0.5f * Mathf.Sin(_now * 3.6f + i));
                v.Halo.color = GlassArt.A(Color.white, a);
                if (v.Kind == 'X' && v.Icon) v.Icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _now * 40f);
            }
            if (_handle.gameObject.activeSelf && !_railDrag && !_busy)
                PlaceHandle(-384f + 2.5f * Mathf.Sin(_now * 2.4f));
            UpdateLesson();
            AmbientAim();
            AmbientStones();
            AmbientRibbon();
            // Altın çerçevelerde 3200 ms'de bir 360 ms'lik ışıltı kenarı süpürür; yıldız çubuğunda gezen parıltı.
            for (int i = 0; i < N; i++)
            {
                var f = _fv[i];
                if (f == null || f.Open || !f.Glint) continue;
                float ph = Mathf.Repeat(_now + i * 0.37f, 3.2f) / 0.36f;
                bool on = ph < 1f;
                f.Glint.color = GlassArt.A(Color.white, on ? Mathf.Sin(ph * Mathf.PI) : 0f);
                if (on) f.Glint.rectTransform.anchoredPosition = Vector2.Lerp(new Vector2(-46f, 46f), new Vector2(46f, -46f), ph);
            }
            if (_starGlint)
            {
                float w = 862f * _fill;
                float ph = Mathf.Repeat(_now, 2.6f) / 1.1f;
                _starGlint.gameObject.SetActive(w > 40f && ph < 1f);
                _starGlint.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-40f, w + 40f, ph), 0f);
            }
        }

        // ---- Koordinat ------------------------------------------------------------------------------------------------------
        private Vector2 ToDesign(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_top, e.position, e.pressEventCamera, out var lp);
            return new Vector2(lp.x + 540f, -lp.y);
        }

        private static int CellAt(Vector2 p)
        {
            int col = Mathf.FloorToInt((p.x - OX) / P), rowTop = Mathf.FloorToInt((p.y - OY) / P);
            if (col < 0 || col >= W || rowTop < 0 || rowTop >= H) return -1;
            return GlassRules.Pos(col + 1, H - rowTop);
        }

        private Vector2 FlyPos(RectTransform rt)
        {
            var w = rt.TransformPoint(rt.rect.center);
            var l = _fly.InverseTransformPoint(w);
            return new Vector2(l.x, l.y);
        }

        // ---- Ray girdisi ----------------------------------------------------------------------------------------------------
        private void RailDown(PointerEventData e)
        {
            if (!CanAct || _st.PairIndex >= _lv.Pairs.Count || _st.MovesLeft <= 0 || _targeting) return;
            Touch();
            _railDrag = true;
            MoveHandle(e);
            Haptic?.Invoke(0);
        }

        private void RailDrag(PointerEventData e) { if (_railDrag) MoveHandle(e); }

        private void RailUp(PointerEventData e)
        {
            if (!_railDrag) return;
            _railDrag = false;
            ShowGhost(-1);
            int col = _handleCol;
            var dp = ToDesign(e);
            bool offGrid = dp.y > OY + H * P + 40f || dp.y < 300f;
            if (offGrid || GlassRules.DropLanding(_st.Board, col) < 0)
            {
                // Izgara dışında bırakma ya da dolu sütun: harcamadan iptal (V1.1 P0.1).
                float from = _handleX, to = ColX(col);
                T(0f, 0.18f, p => { _handleX = Mathf.Lerp(from, to, GlassArt.EO(p)) + 10f * Mathf.Sin(p * 18f) * (1f - p); SetHandle(col, false); });
                Sound?.Invoke("ui-button", -5f, 0.6f);
                return;
            }
            Do(GlassAction.Drop(col + 1));
        }

        private void MoveHandle(PointerEventData e)
        {
            var p = ToDesign(e);
            _handleX = Mathf.Clamp(p.x, ColX(0), ColX(W - 1));
            int col = Mathf.Clamp(Mathf.RoundToInt((_handleX - OX) / P - 0.5f), 0, W - 1);
            if (col != _handleCol) { Haptic?.Invoke(0); Sound?.Invoke("ui-stone-tap", col * 0.5f, 0.35f); }
            _handleCol = col;
            SetHandle(col, false);
            ShowGhost(col);
        }

        private bool _podHidden;

        /// <summary>Sıradaki kutusu (solda), kol 1–2. sütundayken 60 ms I'de söner; kol ayrılınca 120 ms O'da döner. Sürüklemeyi asla tutmaz.</summary>
        private void SetPodHidden(bool hide)
        {
            if (hide == _podHidden) return;
            _podHidden = hide;
            var cg = _pod.GetComponent<CanvasGroup>();
            if (cg == null) cg = _pod.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            float from = cg.alpha, to = hide ? 0f : 1f;
            KillTweens("pod");
            T(0f, hide ? 0.08f : 0.12f, q => cg.alpha = Mathf.Lerp(from, to, hide ? GlassArt.EI(q) : GlassArt.EO(q)), null, "pod");
        }

        // ---- Tahta girdisi --------------------------------------------------------------------------------------------------
        private void BoardDown(PointerEventData e)
        {
            if (!CanAct) return;
            Touch();
            var p = ToDesign(e);
            int cell = CellAt(p);
            if (_targeting)
            {
                if (cell >= 0) Shot(GlassRules.Y(cell));
                else { _targeting = false; UpdateLesson(); }
                return;
            }
            if (_st.MovesLeft <= 0) return; // son şans: yalnız tepsi roketi
            _downCell = cell;
            if (cell >= 0 && GlassRules.IsSpecial(_st.Board[cell])) ShowZone(cell);
            _downPos = p;
            _swapped = false;
        }

        private void BoardDrag(PointerEventData e)
        {
            if (_downCell < 0 || _swapped || !CanAct) return;
            var d = ToDesign(e) - _downPos;
            if (d.magnitude < 36f) return;
            _swapped = true;
            HideZone();
            int x = GlassRules.X(_downCell), y = GlassRules.Y(_downCell);
            if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) x += d.x > 0 ? 1 : -1; else y += d.y > 0 ? -1 : 1;
            if (x < 1 || x > W || y < 1 || y > H) return;
            Deselect();
            TrySwap(_downCell, GlassRules.Pos(x, y));
        }

        private void BoardUp(PointerEventData e)
        {
            HideZone();
            if (_downCell < 0) return;
            int cell = _downCell;
            _downCell = -1;
            if (_swapped || !CanAct) return;
            char c = _st.Board[cell];
            if (GlassRules.IsSpecial(c)) { Deselect(); Do(GlassAction.Activate(GlassRules.X(cell), GlassRules.Y(cell))); return; }
            if (_selected >= 0 && _selected != cell && Adjacent(_selected, cell)) { int s = _selected; Deselect(); TrySwap(s, cell); return; }
            if (GlassRules.IsColor(c) && _selected != cell) Select(cell); else Deselect();
        }

        private static bool Adjacent(int a, int b) => Mathf.Abs(GlassRules.X(a) - GlassRules.X(b)) + Mathf.Abs(GlassRules.Y(a) - GlassRules.Y(b)) == 1;

        private void Select(int cell)
        {
            _selected = cell;
            _select.gameObject.SetActive(true);
            _select.rectTransform.anchoredPosition = CellPos(cell);
            _select.rectTransform.SetAsLastSibling();
            Pop(_select.rectTransform, 1.12f, 0.18f);
            Sound?.Invoke("ui-stone-tap", 0f, 0.6f);
            Haptic?.Invoke(0);
        }

        private void Deselect()
        {
            _selected = -1;
            _select.gameObject.SetActive(false);
        }

        private void TrySwap(int a, int b)
        {
            var va = _sv[a]; var vb = _sv[b];
            if (va != null && vb != null && GlassRules.IsSpecial(_st.Board[a]) && GlassRules.IsSpecial(_st.Board[b]))
            {
                Do(GlassAction.Merge(GlassRules.X(a), GlassRules.Y(a), GlassRules.X(b), GlassRules.Y(b)));
                return;
            }
            if (va == null || !GlassRules.IsColor(_st.Board[a])) return;
            if (GlassRules.SwapMatches(_st.Board, a, b))
            {
                Do(GlassAction.Swap(GlassRules.X(a), GlassRules.Y(a), GlassRules.X(b), GlassRules.Y(b)));
                return;
            }
            // Eşleşme kurmayan değişim ücretsiz geri döner (112 ms O).
            _busy = true;
            Vector2 pa = CellPos(a), pb = CellPos(b);
            Sound?.Invoke("stone-swap", -3f, 0.5f);
            Haptic?.Invoke(0);
            T(0f, 0.112f, p =>
            {
                float k = GlassArt.EO(p) * 0.42f;
                va.Rt.anchoredPosition = Vector2.Lerp(pa, pb, k);
                if (vb != null) vb.Rt.anchoredPosition = Vector2.Lerp(pb, pa, k);
            }, () => T(0f, 0.112f, p =>
            {
                float k = (1f - GlassArt.EO(p)) * 0.42f;
                va.Rt.anchoredPosition = Vector2.Lerp(pa, pb, k);
                if (vb != null) vb.Rt.anchoredPosition = Vector2.Lerp(pb, pa, k);
            }, () => _busy = false));
        }

        private void TrayTap(int k)
        {
            if (!CanAct || !TrayOn) return;
            Touch();
            if (k >= _st.TrayRockets)
            {
                var r = _sockets[k];
                T(0f, 0.25f, p => r.localRotation = Quaternion.Euler(0, 0, 8f * Mathf.Sin(p * 24f) * (1f - p)), () => r.localRotation = Quaternion.identity);
                return;
            }
            _targeting = !_targeting;
            _aimSocket = k;
            if (_targeting) ClearAim();
            Pop(_sockets[k], 1.1f, 0.086f);
            UpdateLesson();
        }

        private Text _cueToast;

        private void Toast(string s)
        {
            if (_cueToast == null)
            {
                var box = GlassArt.Box("Toast", _top, GlassArt.A(GlassArt.DeepTeal, 0.92f), 30f);
                Place(box.rectTransform, 540f, 1000f, 760f, 84f);
                _cueToast = GlassArt.Label("T", box.transform, "", 34, GlassArt.Ivory);
                UiFactory.Stretch(_cueToast.rectTransform);
            }
            _cueToast.text = s;
            var bx = (RectTransform)_cueToast.transform.parent;
            bx.gameObject.SetActive(true);
            bx.SetAsLastSibling();
            Pop(bx, 1.06f, 0.2f);
        }

        private void HideToast() { if (_cueToast != null) _cueToast.transform.parent.gameObject.SetActive(false); }

        private void Shot(int row)
        {
            _targeting = false;
            HideToast();
            bool any = false;
            for (int x = 1; x <= W; x++) if (_st.Board[GlassRules.Pos(x, row)] != '.') any = true;
            if (!any) return;
            _st.TrayRockets--;
            Do(GlassAction.Shot(row));
        }

        private void Touch()
        {
            _idle = 0f;
            if (_hintShown > 0) ClearHint();
        }

        // ---- Hamle ----------------------------------------------------------------------------------------------------------
        private void Do(GlassAction act)
        {
            if (!CanAct) return;
            if (act.Kind != 'T' && _st.MovesLeft <= 0) return;
            var before = _st.Clone();
            if (act.Kind == 'T') before.TrayRockets++; // geri alınca roket geri gelir
            AnNoteMerge(act);
            int movesBefore = _st.MovesLeft;
            char want = GlassFeed.Current(_lv, _st);
            var res = GlassRules.Advance(_st, act, _lv);
            if (res == null) { if (act.Kind == 'T') _st.TrayRockets++; return; }
            _undo.Push(before);
            _hist.Add(act);
            bool costs = act.Kind != 'T';
            if (costs) { _st.MovesLeft--; _st.MovesUsed++; }
            AnMove(act, movesBefore);
            bool gained = false;
            int chainBefore = _st.TrayChain;
            if (TrayOn && costs)
            {
                // P0.1 (rules.py step): zincir yalnız tepside yer varken ve taş kırıldıysa ilerler; üçüncüde roket.
                int stones = 0; foreach (var w in res.Waves) stones += w.Removed.Count;
                if (_st.TrayRockets < 2 && stones > 0)
                {
                    _st.TrayChain++;
                    if (_st.TrayChain >= 3) { _st.TrayChain = 0; _st.TrayRockets++; gained = true; }
                }
                else _st.TrayChain = 0;
            }
            var feed = GlassFeed.Commit(_st, _lv, res, want);
            _lastFeed = feed;
            if (feed.Fed && feed.Supply.Repair != StoneBurst.GlassAtlas.P0.AtlasSupply.Patch.None) _repairTip = feed.Supply;
            if (GlassRules.Units(_st, _lv) > 0 && GlassRules.Units(_st, _lv) <= _st.MovesLeft) _safe = _st.Clone();
            _busy = true;
            _railDrag = false;
            _targeting = false;
            _idle = 0f;
            _hintShown = 0;
            ClearHint();
            ClearAim();
            HideReady();
            UpdateLesson();
            Deselect();
            SetMovesLook();
            if (costs) Pop(_movesText.rectTransform, 1.18f, 0.2f);
            Animate(act, res, () => AnimFeed(feed, want, () =>
            {
                RefreshHud(true);
                RefreshTray();
                if (gained) ChargeSocket(_st.TrayRockets - 1);
                _busy = false;
                for (int i = 0; i < N; i++) SizeStone(i);
                SyncFrames();
                PaintWells();
                OnTurn(act, res, chainBefore, gained);
                AnTurn(act, res, before.ColorLeft, gained);
                AfterTurn();
            }));
        }

        // ---- Yakalama/test yardımcıları -------------------------------------------------------------------------------------
        public void PreviewDropForTest(int col)
        {
            _railDrag = true;
            _handleCol = col;
            _handleX = ColX(col);
            SetHandle(col, false);
            ShowGhost(col);
        }

        public void OpenPauseForTest() => OpenPause();
        /// <summary>Gerçek kayıp yolu (V1.1 P0.3): L01'de D1, D2, D3, D4.</summary>
        public void LoseForTest()
        {
            foreach (int c in new[] { 1, 2, 3, 4 }) { ApplyForTest(GlassAction.Drop(c)); FastForward(); }
        }
        public void IdleForTest(float s) => _idle = s;

        /// <summary>Bölümü kayıtlı çözüm yoluyla çözer ve camını saklar (mozaik görüntüleri için).</summary>
        public static void SaveSolvedForTest(int id)
        {
            var l = Level(id);
            if (l == null) return;
            var s = GlassState.Start(l);
            foreach (var a in l.Witness) GlassFeed.Step(s, l, a, out _);
            var sb = new System.Text.StringBuilder();
            foreach (int f in l.Frames) sb.Append(s.Inks.TryGetValue(f, out var c) ? c : l.Palette[0]);
            SaveInk(id, sb.ToString());
        }

        public static void ClearSavedForTest()
        {
            for (int i = 1; i <= LevelCount; i++) { PlayerPrefs.DeleteKey("glass_v1_ink_" + i); PlayerPrefs.DeleteKey("glass_v1_stars_" + i); }
            foreach (var k in new[] { "glass_v1_gold", "glass_v1_tool_swap", "glass_v1_tool_bomb", "glass_v1_tool_plus3" }) PlayerPrefs.DeleteKey(k);
            PlayerPrefs.Save();
        }

        public bool ApplyForTest(GlassAction a)
        {
            if (a.Kind == 'T') { if (_st.TrayRockets <= 0) _st.TrayRockets++; _st.TrayRockets--; }
            int n = _hist.Count;
            Do(a);
            return _hist.Count > n;
        }

        private void Animate(GlassAction act, GlassResult res, Action done)
        {
            float lead = 0f;
            switch (act.Kind)
            {
                case 'D': lead = AnimDrop(res.Landing); break;
                case 'S':
                {
                    int a = GlassRules.Pos(act.A, act.B), b = GlassRules.Pos(act.C, act.D);
                    var va = _sv[a]; var vb = _sv[b];
                    Vector2 pa = CellPos(a), pb = CellPos(b);
                    _sv[a] = vb; _sv[b] = va;
                    Sound?.Invoke("stone-swap", 0f, 0.8f);
                    Haptic?.Invoke(0);
                    T(0f, 0.136f, p =>
                    {
                        float k = GlassArt.ES(p);
                        if (va != null) va.Rt.anchoredPosition = Vector2.Lerp(pa, pb, k);
                        if (vb != null) vb.Rt.anchoredPosition = Vector2.Lerp(pb, pa, k);
                    });
                    lead = 0.136f;
                    break;
                }
                case 'M':
                {
                    // Kaynak hedefe kayar ve onunla birleşir (136 ms S), ardından birleşik etki.
                    int a = GlassRules.Pos(act.A, act.B), b = GlassRules.Pos(act.C, act.D);
                    var va = _sv[a];
                    Vector2 pa = CellPos(a), pb = CellPos(b);
                    Sound?.Invoke("special-charge", 0f, 1f);
                    Haptic?.Invoke(2);
                    if (va != null) T(0f, 0.136f, p => va.Rt.anchoredPosition = Vector2.Lerp(pa, pb, GlassArt.ES(p)));
                    if (_sv[b] != null) Pop(_sv[b].Body, 1.2f, 0.136f);
                    Flash(pb, Color.white, 2.6f * P, 0.26f);
                    lead = 0.136f;
                    break;
                }
                case 'A':
                {
                    var v = _sv[GlassRules.Pos(act.A, act.B)];
                    if (v != null) Pop(v.Body, 1.18f, 0.12f);
                    lead = 0.08f;
                    break;
                }
                case 'T':
                    lead = AnimShot(act.A);
                    break;
            }
            After(lead, () => Wave(res, 0, done));
        }

        private float AnimDrop(int land)
        {
            if (land < 0) return 0f;
            string pair = _lv.Pairs[_st.PairIndex - 1];
            float hx = ColX(GlassRules.X(land) - 1);
            float from = _handleX;
            _handleX = hx;
            _handle.anchoredPosition = new Vector2(hx, -384f);
            _pairLo.gameObject.SetActive(false); _pairHi.gameObject.SetActive(false);
            float dur = 0f;
            for (int k = 0; k < 2; k++)
            {
                int cell = land + k * W;
                var v = MakeStone(cell, pair[k], '\0');
                _sv[cell] = v;
                SizeStone(cell);
                var start = new Vector2(hx, k == 0 ? -414f : -354f);
                var end = CellPos(cell);
                float rows = Mathf.Max(0.5f, (-end.y - (k == 0 ? 414f : 354f)) / P);
                float d = 0.110f + 0.019f * rows;
                dur = Mathf.Max(dur, d);
                v.Rt.anchoredPosition = start;
                float s0 = 56f / (0.82f * P);
                v.Body.localScale = new Vector3(s0, s0, 1f);
                T(0f, d, p =>
                {
                    v.Rt.anchoredPosition = Vector2.LerpUnclamped(start, end, GlassArt.EI(p));
                    float s = Mathf.Lerp(s0, 1f, GlassArt.EO(Mathf.Clamp01(p * 1.6f)));
                    v.Body.localScale = new Vector3(s, s, 1f);
                }, () => Squash(v.Body, 0.92f));
            }
            After(dur * 0.9f, () => { Sound?.Invoke("block-land", 0f, 1f); Haptic?.Invoke(0); });
            After(dur + 0.05f, () =>
            {
                _pairLo.gameObject.SetActive(true); _pairHi.gameObject.SetActive(true);
                RefreshRail();
                if (_handle.gameObject.activeSelf) { Pop(_pairLo, 1.15f, 0.2f); Pop(_pairHi, 1.15f, 0.2f); }
            });
            return dur + 0.054f + 0.084f;
        }

        private float AnimShot(int row)
        {
            int k = Mathf.Clamp(_st.TrayRockets, 0, 1);
            var rocket = GlassArt.Pic("ShotRocket", _fly, GlassArt.Res("DropSatin/icon_rocket"), Color.white);
            var rt = rocket.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(96f, 96f);
            var from = FlyPos(_sockets[k]);
            var y = CellPos(GlassRules.Pos(1, row)).y;
            var to = new Vector2(OX - 40f, y);
            Sound?.Invoke("rocket-sweep", 0f, 1f);
            Haptic?.Invoke(1);
            T(0f, 0.22f, p =>
            {
                float e = GlassArt.ES(p);
                var c = Vector2.Lerp(from, to, e) + new Vector2(0f, 140f * Mathf.Sin(p * Mathf.PI));
                rt.anchoredPosition = c;
                rt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(0f, -45f, p));
            }, () =>
            {
                Beam(new Vector2(OX + W * P * 0.5f, y), true, 0.164f);
                T(0f, 0.164f, p => rt.anchoredPosition = new Vector2(Mathf.Lerp(OX - 40f, OX + W * P + 40f, GlassArt.EO(p)), y), () => Kill(rocket));
            });
            return 0.22f + 0.12f;
        }

        private void Wave(GlassResult res, int idx, Action done)
        {
            if (idx >= res.Waves.Count) { After(0.12f, done); return; }
            var w = res.Waves[idx];
            float fx = 0f;
            foreach (var f in w.Fired) fx = Mathf.Max(fx, FireFx(f.cell, f.kind, f.zone));
            float breakAt = w.Fired.Count > 0 ? Mathf.Min(0.12f, fx) : 0f;
            After(breakAt, () =>
            {
                var removed = new HashSet<int>();
                foreach (var r in w.Removed) removed.Add(r.cell);
                int colorFly = w.ColorCollected;
                foreach (var r in w.Removed)
                {
                    var v = _sv[r.cell];
                    _sv[r.cell] = null;
                    if (v != null) BreakView(v, r.was);
                    if (colorFly > 0 && r.was == _lv.Color) { colorFly--; Shard(CellPos(r.cell), GlassArt.Ink(r.was), 'K', GlassArt.Stone(r.was)); }
                }
                foreach (var f in w.Frames) OpenFrame(f.cell, f.ink);
                foreach (int i in w.IceBroken) if (_ice[i]) { var ice = _ice[i]; _ice[i] = null; FadeOut(ice.rectTransform, 0.2f, 1.2f); Shard(CellPos(i), GlassArt.Hex(0xCDEBFA), 'I', null); }
                foreach (var cr in w.CrateHits)
                {
                    var old = _sv[cr.cell];
                    _sv[cr.cell] = null;
                    if (old != null) BreakView(old, '.');
                    if (cr.after != '.') { _sv[cr.cell] = MakeStone(cr.cell, cr.after, '\0'); Pop(_sv[cr.cell].Body, 1.12f, 0.2f); }
                    else Shard(CellPos(cr.cell), Color.white, 'W', GlassArt.Res("DropHud/Crate/CrateWood"));
                    Sound?.Invoke(cr.after == '.' ? "crate-break" : "crate-armor", 0f, 0.8f);
                }
                foreach (var c in w.Created)
                {
                    var v = MakeStone(c.cell, c.kind, OriginGuess(w, c.cell));
                    _sv[c.cell] = v;
                    v.Body.localScale = Vector3.zero;
                    var body = v.Body;
                    T(0.10f, 0.22f, p => { float s = GlassArt.EP(p); body.localScale = new Vector3(s, s, 1f); });
                    Sound?.Invoke("special-charge", 0f, 0.8f);
                }
                if (w.Removed.Count > 0)
                {
                    Sound?.Invoke("stone-break", Mathf.Min(idx * 1.5f, 9f), 1f);
                    Haptic?.Invoke(idx == 0 ? 0 : 1);
                }
                // Yerçekimi (128 ms'de başlar; 80 + 26 × satır, en çok 224 ms).
                float fallEnd = 0f;
                foreach (var fl in w.Falls)
                {
                    var v = _sv[fl.from];
                    _sv[fl.from] = null;
                    _sv[fl.to] = v;
                    if (v == null) continue;
                    float rows = (GlassRules.Y(fl.from) - GlassRules.Y(fl.to));
                    float d = Mathf.Min(0.224f, 0.08f + 0.026f * rows);
                    fallEnd = Mathf.Max(fallEnd, d);
                    Vector2 a = CellPos(fl.from), b = CellPos(fl.to);
                    var vv = v;
                    T(0.128f, d, p => vv.Rt.anchoredPosition = Vector2.Lerp(a, b, GlassArt.EI(p)), () => Squash(vv.Body, 0.95f));
                }
                for (int i = 0; i < N; i++) SizeStone(i);
                SyncFrames();
                float prog = Progress() * (2f / 3f);
                float f0 = _fill;
                T(0.1f, 0.3f, p => SetStarFill(Mathf.Lerp(f0, prog, GlassArt.ES(p))));
                After(Mathf.Max(0.128f + fallEnd + 0.03f, 0.16f), () => Wave(res, idx + 1, done));
            });
        }

        private char OriginGuess(GlassWave w, int cell)
        {
            foreach (var r in w.Removed) if (r.cell == cell && GlassRules.IsColor(r.was)) return r.was;
            return _lv.Palette[0];
        }

        // ---- Efektler -------------------------------------------------------------------------------------------------------
        private void Pop(RectTransform rt, float peak, float dur)
        {
            if (!rt) return;
            T(0f, dur, p =>
            {
                float s = p < 0.35f ? Mathf.Lerp(1f, peak, GlassArt.EO(p / 0.35f)) : Mathf.LerpUnclamped(peak, 1f, GlassArt.EP((p - 0.35f) / 0.65f));
                rt.localScale = new Vector3(s, s, 1f);
            });
        }

        /// <summary>İniş ezilmesi: 54 ms, sonra 84 ms P ile toparlanır.</summary>
        private void Squash(RectTransform body, float y)
        {
            if (!body) return;
            float x = 1f + (1f - y) * 0.6f;
            T(0f, 0.054f, p => body.localScale = new Vector3(Mathf.Lerp(1f, x, p), Mathf.Lerp(1f, y, p), 1f),
                () => T(0f, 0.084f, p => body.localScale = new Vector3(Mathf.LerpUnclamped(x, 1f, GlassArt.EP(p)), Mathf.LerpUnclamped(y, 1f, GlassArt.EP(p)), 1f)));
        }

        private void FadeOut(RectTransform rt, float delay, float dur)
        {
            var cg = rt.GetComponent<CanvasGroup>();
            if (cg == null) cg = rt.gameObject.AddComponent<CanvasGroup>();
            T(delay, dur, p => cg.alpha = 1f - p, () => Kill(rt));
        }

        /// <summary>Kırılış: 0–76 ms yükselip 1.09'a büyür, 76–120 ms içine çöker; 5 kıymık saçılır.</summary>
        private void BreakView(StoneView v, char was)
        {
            var rt = v.Rt;
            rt.SetParent(_fx, true);
            var cg = rt.gameObject.AddComponent<CanvasGroup>();
            var body = v.Body;
            var y0 = rt.anchoredPosition;
            T(0f, 0.076f, p =>
            {
                float s = Mathf.Lerp(1f, 1.09f, GlassArt.EO(p));
                body.localScale = new Vector3(s, s, 1f);
                rt.anchoredPosition = y0 + new Vector2(0f, 8f * GlassArt.EO(p));
            }, () => T(0f, 0.044f, p =>
            {
                float s = Mathf.Lerp(1.09f, 0.25f, GlassArt.EI(p));
                body.localScale = new Vector3(s, s, 1f);
                cg.alpha = 1f - p;
            }, () => Kill(rt)));
            var col = GlassRules.IsColor(was) ? GlassArt.Ink(was) : GlassRules.IsSpecial(was) ? Color.white : GlassArt.Hex(0xB98A56);
            Flash(y0, col, 1.4f * P, 0.2f);
            // Sanat paketi: 5 kıymık, 76 ms'de taşın rengiyle; uzun kenar 0.05p–0.13p, 210 ms O ile 0.18p–0.46p yol, sönerek.
            for (int k = 0; k < 5; k++)
            {
                var chip = GlassArt.Pic("Shard", _fx, GlassArt.Sheet("FX_StoneShard"), Color.Lerp(col, Color.white, 0.15f));
                var c = chip.rectTransform;
                c.anchorMin = c.anchorMax = new Vector2(0f, 1f);
                float size = Mathf.Lerp(0.05f, 0.13f, (float)_rng.NextDouble()) * P * 1.6f;
                c.sizeDelta = new Vector2(size * 0.88f, size);
                c.anchoredPosition = y0;
                c.localScale = Vector3.zero;
                float ang = (k / 5f + (float)_rng.NextDouble() * 0.15f) * Mathf.PI * 2f;
                float dist = Mathf.Lerp(0.18f, 0.46f, (float)_rng.NextDouble()) * P;
                float spin = ((float)_rng.NextDouble() - 0.5f) * 540f;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                T(0.076f, 0.21f, p =>
                {
                    float e = GlassArt.EO(p);
                    c.anchoredPosition = y0 + dir * dist * e;
                    c.localScale = Vector3.one;
                    c.localRotation = Quaternion.Euler(0, 0, spin * p);
                    chip.color = GlassArt.A(chip.color, 1f - p);
                }, () => Kill(chip));
            }
        }

        private void Flash(Vector2 at, Color col, float size, float dur)
        {
            var g = GlassArt.Pic("Flash", _fx, GlassArt.Glow(), GlassArt.A(Color.Lerp(col, Color.white, 0.5f), 0.9f));
            var rt = g.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(size, size);
            T(0f, dur, p =>
            {
                float s = Mathf.Lerp(0.6f, 1.2f, GlassArt.EO(p));
                rt.localScale = new Vector3(s, s, 1f);
                g.color = GlassArt.A(g.color, 0.9f * (1f - p));
            }, () => Kill(g));
        }

        /// <summary>Özel taş temasında yumuşak halka: 0.3p → 1.5p, 220 ms O, sönerek.</summary>
        private void BurstRing(Vector2 at)
        {
            var ring = GlassArt.Pic("Burst", _fx, GlassArt.Sheet("FX_BurstRing"), Color.white);
            var rt = ring.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.anchoredPosition = at;
            T(0f, 0.22f, p =>
            {
                float s = Mathf.Lerp(0.3f, 1.5f, GlassArt.EO(p)) * P;
                rt.sizeDelta = new Vector2(s, s);
                ring.color = GlassArt.A(Color.white, 1f - p);
            }, () => Kill(ring));
        }

        /// <summary>Cam pırıltısı: 0.6 → 1 → 0 ölçek, 60 ms'de en parlak, 190 ms'de söner.</summary>
        private void Sparkle(Vector2 at, int n, RectTransform layer = null)
        {
            for (int k = 0; k < n; k++)
            {
                var sp = GlassArt.Pic("Sparkle", layer ?? _fx, GlassArt.Sheet("FX_GlassSparkle"), Color.white);
                var rt = sp.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                float ang = (k / (float)n) * Mathf.PI * 2f + (float)_rng.NextDouble();
                float r = 20f + (float)_rng.NextDouble() * 34f;
                rt.anchoredPosition = at + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                float size = 22f + (float)_rng.NextDouble() * 16f;
                rt.sizeDelta = new Vector2(size * 0.7f, size);
                rt.localScale = Vector3.zero;
                float delay = k * 0.03f;
                T(delay, 0.19f, p =>
                {
                    float s = p < 0.32f ? Mathf.Lerp(0.6f, 1f, p / 0.32f) : Mathf.Lerp(1f, 0f, (p - 0.32f) / 0.68f);
                    rt.localScale = new Vector3(s, s, 1f);
                }, () => Kill(sp));
            }
        }

        private float FireFx(int cell, char kind, HashSet<int> zone)
        {
            var at = CellPos(cell);
            BurstRing(at);
            switch (kind)
            {
                case 'H':
                    Beam(new Vector2(OX + W * P * 0.5f, at.y), true, 0.164f);
                    Sound?.Invoke("rocket-sweep", 0f, 1f); Haptic?.Invoke(1);
                    return 0.164f;
                case 'V':
                    Beam(new Vector2(at.x, -(OY + H * P * 0.5f)), false, 0.164f);
                    Sound?.Invoke("rocket-sweep", 2f, 1f); Haptic?.Invoke(1);
                    return 0.164f;
                case 'O':
                {
                    var ring = GlassArt.Pic("Ring", _fx, GlassArt.Sheet("FX_BurstRing"), GlassArt.A(GlassArt.Gold, 0.95f));
                    var rt = ring.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.anchoredPosition = at;
                    T(0f, 0.186f, p =>
                    {
                        float s = Mathf.Lerp(0.5f, 3.4f, GlassArt.EO(p)) * P;
                        rt.sizeDelta = new Vector2(s, s);
                        ring.color = GlassArt.A(GlassArt.Gold, 0.95f * (1f - p * p));
                    }, () => Kill(ring));
                    Flash(at, Color.white, 3.2f * P, 0.26f);
                    Shake(10f, 0.2f);
                    Sound?.Invoke("bomb-blast", 0f, 1f); Haptic?.Invoke(2);
                    return 0.186f;
                }
                default:
                {
                    var v = _sv[cell];
                    if (v != null) { var b = v.Body; T(0f, 0.108f, p => b.localRotation = Quaternion.Euler(0, 0, 35f * GlassArt.EO(p))); }
                    foreach (int z in zone)
                    {
                        if (z == cell) continue;
                        var to = CellPos(z);
                        var rib = GlassArt.Pic("Ribbon", _fx, GlassArt.Beam(), GlassArt.A(Color.white, 0.95f));
                        rib.preserveAspect = false;
                        var rt = rib.rectTransform;
                        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                        var d = to - at;
                        rt.anchoredPosition = (at + to) * 0.5f;
                        rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                        float len = d.magnitude + 40f;
                        T(0.108f, 0.156f, p =>
                        {
                            rt.sizeDelta = new Vector2(len * GlassArt.EO(Mathf.Clamp01(p * 1.5f)), 36f);
                            var rc = Color.HSVToRGB(Mathf.Repeat(p + z * 0.07f, 1f), 0.35f, 1f);
                            rc.a = 1f - p * 0.6f;
                            rib.color = rc;
                        }, () => Kill(rib));
                    }
                    Flash(at, Color.white, 2.2f * P, 0.3f);
                    Sound?.Invoke("laser-zap", 0f, 0.9f); Haptic?.Invoke(2);
                    return 0.108f + 0.156f;
                }
            }
        }

        private void Beam(Vector2 center, bool horizontal, float dur)
        {
            var b = GlassArt.Pic("Beam", _fx, GlassArt.Beam(), GlassArt.A(GlassArt.Gold, 1f));
            b.preserveAspect = false;
            var rt = b.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.anchoredPosition = center;
            if (!horizontal) rt.localRotation = Quaternion.Euler(0, 0, 90f);
            float len = (horizontal ? W : H) * P + 160f;
            var core = GlassArt.Pic("Core", rt, GlassArt.Beam(), Color.white);
            core.preserveAspect = false;
            UiFactory.Stretch(core.rectTransform, 0f, 0f, 22f, 22f);
            T(0f, dur, p => rt.sizeDelta = new Vector2(len * GlassArt.EO(p), 96f),
                () => T(0f, 0.16f, p => { b.color = GlassArt.A(GlassArt.Gold, 1f - p); core.color = GlassArt.A(Color.white, 1f - p); }, () => Kill(b)));
        }

        private void Shake(float amp, float dur)
        {
            var basePos = _top.anchoredPosition;
            T(0f, dur, p => _top.anchoredPosition = basePos + new Vector2(Mathf.Sin(p * 60f), Mathf.Cos(p * 47f)) * amp * (1f - p),
                () => _top.anchoredPosition = basePos);
        }

        /// <summary>Çerçeve açılır (sanat README): kapalı çerçevenin köşeleri 0.10p dışa açılırken altın kenar açık hale geçer (122 ms),
        /// cam 190 ms'de aydınlanır, 4 pırıltı; yeşim kenar ve onay belirir; cam parçası hedefe uçar.</summary>
        private void OpenFrame(int cell, char ink)
        {
            var f = _fv[cell];
            if (f == null || f.Open) return;
            f.Open = true;
            var tone = GlassArt.GlassTone(ink);
            var closed = f.Closed.rectTransform;
            T(0f, 0.122f, p =>
            {
                float e = GlassArt.EO(p);
                float s = 1f + 0.10f * P / 116.56f * 2f * e;
                closed.localScale = new Vector3(s, s, 1f);
                f.Closed.color = GlassArt.A(Color.white, 1f - p);
                f.OpenRim.color = GlassArt.A(Color.white, p);
            });
            f.Strip.gameObject.SetActive(true);
            f.Glass.gameObject.SetActive(true);
            var strip = f.Strip.rectTransform;
            T(0f, 0.19f, p =>
            {
                float s = Mathf.LerpUnclamped(0.7f, 1f, GlassArt.EP(p));
                strip.localScale = new Vector3(s, s, 1f);
                f.Strip.color = GlassArt.A(tone, p);
                f.Glass.color = GlassArt.A(Color.white, p);
            });
            T(0.12f, 0.2f, p =>
            {
                f.Check.gameObject.SetActive(true);
                float s = Mathf.LerpUnclamped(0.4f, 1f, GlassArt.EP(p));
                f.Check.rectTransform.localScale = new Vector3(s, s, 1f);
            });
            Sparkle(CellPos(cell), 4);
            Flash(CellPos(cell), tone, 1.6f * P, 0.3f);
            Sound?.Invoke("crystal-chime", 0f, 0.9f);
            Haptic?.Invoke(1);
            After(0.18f, () => Shard(CellPos(cell), tone, 'F', null));
            // Pencere kalıcıdır: yalnız kapalı çerçeve ve parıltı kalkar (V1.1.1 P0-02).
            f.Glint.gameObject.SetActive(false);
            After(0.13f, () => { if (f.Closed) f.Closed.gameObject.SetActive(false); });
        }

        /// <summary>Hedefe uçan parça (260 ms S); varınca sayaç bir azalır.</summary>
        private void Shard(Vector2 from, Color col, char goal, Sprite sprite)
        {
            int gi = _goals.FindIndex(g => g.kind == goal);
            if (gi < 0) return;
            var g = _goals[gi];
            var img = sprite != null ? GlassArt.Pic("Shard", _fly, sprite, Color.white)
                : goal == 'F' ? GlassArt.Pic("Shard", _fly, GlassArt.Sheet("Frame_Glass"), col) : GlassArt.Box("Shard", _fly, col, 14f);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(64f, 64f);
            var to = FlyPos(g.icon.rectTransform);
            var ctrl = (from + to) * 0.5f + new Vector2((from.x < to.x ? -1f : 1f) * 120f, 160f);
            T(0f, 0.26f, p =>
            {
                float e = GlassArt.ES(p);
                var a = Vector2.Lerp(from, ctrl, e);
                var b = Vector2.Lerp(ctrl, to, e);
                rt.anchoredPosition = Vector2.Lerp(a, b, e);
                float s = Mathf.Lerp(1f, 0.7f, e);
                rt.localScale = new Vector3(s, s, 1f);
                rt.localRotation = Quaternion.Euler(0, 0, 200f * e);
            }, () =>
            {
                // Varınca 80 ms'de tamamen söner ve kalkar; çerçeve rozeti örtülmez (V1.1.1 P1-01).
                var c0 = img.color;
                T(0f, 0.08f, q => img.color = GlassArt.A(c0, c0.a * (1f - q)), () => Kill(img));
                if (int.TryParse(g.num.text, out int left) && left > 0) SetGoalCount(g, left - 1);
                Pop(g.icon.rectTransform, 1.22f, 0.22f);
                Pop((RectTransform)g.num.transform.parent, 1.12f, 0.2f);
                Sound?.Invoke("goal-collect", 0f, 0.7f);
            });
        }

        public void Undo()
        {
            if (_undo.Count == 0) return;
            if (_anLossOpen) AnLoss("undo");
            _anLossOpen = false;
            _anAidUsed = true;
            if (_run != null) KatKat.Game.Telemetry.Board("aid_event", _run, ("aid", "undo"), ("stage", "used"), ("source", "free"), ("action_index", _run.ActionIndex));
            KillTweens();
            _st = _undo.Pop();
            if (_hist.Count > 0) _hist.RemoveAt(_hist.Count - 1);
            _over = false; _busy = false; _targeting = false;
            HideToast();
            CloseCard();
            Rebuild();
            Sound?.Invoke("ui-button", -2f, 0.8f);
        }

        public void Restart()
        {
            if (_anLossOpen) AnLoss("retry");
            AnEnd(_anLossOpen ? "loss" : "restart");
            CloseCard();
            KillTweens();
            HideToast();
            _targeting = false;
            Load(_lv.Id);
        }

        // ---- İpucu ----------------------------------------------------------------------------------------------------------
        /// <summary>Kayıtlı açılış yolu durumla örtüşüyorsa onun sıradaki adımı; yoksa kazandıran ya da en çok ilerleten hamle.</summary>
        public GlassAction? FindHint()
        {
            var routes = new List<List<GlassAction>> { _lv.Witness };
            routes.AddRange(_lv.Openings);
            foreach (var r in routes)
            {
                if (r.Count <= _hist.Count) continue;
                bool prefix = true;
                for (int k = 0; k < _hist.Count && prefix; k++) if (!r[k].Same(_hist[k])) prefix = false;
                if (prefix) return r[_hist.Count];
            }
            var legal = GlassRules.Actions(_st, _lv);
            GlassAction? best = null;
            int bestCost = int.MaxValue;
            char want = GlassFeed.Current(_lv, _st);
            foreach (var a in legal)
            {
                var s = _st.Clone();
                var r = GlassRules.Advance(s, a, _lv);
                if (r == null) continue;
                // P0.1: kalan birim = konum hedefleri + şerit; bu hamle şerit kutusunu dolduruyorsa bir eksik.
                int c = GlassRules.Units(s, _lv) - (want != '\0' && GlassFeed.Count(r, want) >= 3 ? 1 : 0);
                if (c < bestCost) { bestCost = c; best = a; }
            }
            return best;
        }

        private readonly List<RectTransform> _hinted = new List<RectTransform>();
        private readonly List<Image> _hintRings = new List<Image>();

        private void HintRing(int cell)
        {
            var outer = GlassArt.Box("HintRing", _fx, GlassArt.Jade, 0.2f * P, 5f);
            var r = outer.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
            r.sizeDelta = Vector2.one * (0.96f * P + 10f);
            r.anchoredPosition = CellPos(cell);
            var inner = GlassArt.Box("Ivory", outer.transform, GlassArt.Ivory, 0.18f * P, 2f);
            Mid(inner.rectTransform, 0f, 0f, 0.96f * P, 0.96f * P);
            _hintRings.Add(outer);
            T(0f, 0.12f, p => outer.color = GlassArt.A(GlassArt.Jade, p), null, "hint");
        }

        private void ShowHint()
        {
            _hintShown++;
            var h = FindHint();
            if (h == null) return;
            var a = h.Value;
            switch (a.Kind)
            {
                case 'D':
                {
                    // Pasif ipucu gerçek kolu oynatmaz: iniş çizgileri gösterilir, 420 ms S'de %78 → %100 → %78 atar.
                    int col = a.A - 1;
                    int land = GlassRules.DropLanding(_st.Board, col);
                    if (land < 0) break;
                    _ghostA.anchoredPosition = CellPos(land);
                    _ghostB.anchoredPosition = CellPos(land + W);
                    _ghostA.gameObject.SetActive(true); _ghostB.gameObject.SetActive(true);
                    _ghostA.SetAsLastSibling(); _ghostB.SetAsLastSibling();
                    var ia = _ghostA.GetChild(0).GetComponent<Image>(); var ib = _ghostB.GetChild(0).GetComponent<Image>();
                    T(0f, 0.42f, p =>
                    {
                        float k = 0.78f + 0.22f * Mathf.Sin(p * Mathf.PI);
                        ia.color = ib.color = GlassArt.A(Color.white, k);
                        float s = 1f + 0.06f * Mathf.Sin(p * Mathf.PI);
                        _ghostA.localScale = _ghostB.localScale = new Vector3(s, s, 1f);
                    }, () => { if (!_railDrag && !ReadyOutlines()) { _ghostA.gameObject.SetActive(false); _ghostB.gameObject.SetActive(false); } }, "hint");
                    break;
                }
                case 'S':
                {
                    // V1.1: iki taş 5 birim yeşim + 2 birim fildişi çizgiyle sarılır; ilk taş 0.05p kalkar (75 ms O),
                    // ikinciye 0.12p dürtülür ve 420 ms S'de döner. Mantıksal durum değişmez.
                    int i = GlassRules.Pos(a.A, a.B), j = GlassRules.Pos(a.C, a.D);
                    var vi = _sv[i]; var vj = _sv[j];
                    if (vi == null || vj == null) break;
                    foreach (int c in new[] { i, j }) HintRing(c);
                    Vector2 pi = CellPos(i), pj = CellPos(j);
                    var dir = (pj - pi).normalized;
                    _hinted.Add(vi.Rt);
                    T(0f, 0.075f, p => vi.Rt.anchoredPosition = pi + new Vector2(0f, 0.05f * P * GlassArt.EO(p)), null, "hint");
                    T(0.075f, 0.42f, p =>
                    {
                        float e = Mathf.Sin(GlassArt.ES(p) * Mathf.PI);
                        vi.Rt.anchoredPosition = pi + new Vector2(0f, 0.05f * P * (1f - GlassArt.ES(p))) + dir * 0.12f * P * e;
                    }, () => vi.Rt.anchoredPosition = pi, "hint");
                    break;
                }
                default:
                {
                    var v = a.Kind == 'A' ? _sv[GlassRules.Pos(a.A, a.B)] : null;
                    if (v == null) break;
                    var b = v.Body;
                    for (int k = 0; k < 3; k++)
                        T(k * 0.45f, 0.4f, p => { float s = 1f + 0.1f * Mathf.Sin(p * Mathf.PI); b.localScale = new Vector3(s, s, 1f); }, null, "hint");
                    break;
                }
            }
        }

        private void ClearHint()
        {
            KillTweens("hint");
            _ghostA.localScale = _ghostB.localScale = Vector3.one;
            if (!_railDrag) ShowGhost(-1);
            for (int i = 0; i < N; i++)
            {
                var v = _sv[i];
                if (v == null) continue;
                if (_hinted.Contains(v.Rt)) v.Rt.anchoredPosition = CellPos(i);
            }
            _hinted.Clear();
            foreach (var r in _hintRings) if (r) Kill(r);
            _hintRings.Clear();
            if (!_busy) SetHandle(_handleCol, true);
            if (ReadyOutlines()) ShowReady();
        }
    }

}
