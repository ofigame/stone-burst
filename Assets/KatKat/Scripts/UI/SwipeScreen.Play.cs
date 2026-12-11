using System;
using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// Master V2 A2 oynanış sunumu: kaydırma girişi (eşik hücrenin %25'i, baskın eksen, eşitlikte yatay), özel taşa dokunma,
    /// tur olaylarının temel animasyonları (06_ANIMATION başlangıç süreleri), görev uçuşu, yıldız çubuğu, karıştırma, ipucu,
    /// kazanma ve kaybetme panelleri. Mantık <see cref="SwEngine"/>'de; burası yalnız olay listesini oynatır, sonunda tahtayı
    /// motorla eşitler. Girdi yalnız boştayken (01_CORE); duraklatınca animasyon durur.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        public event Action WinContinue;
        public event Action Retry;

        private SwEngine E => _data?.Engine;

        // Üst bölüm ve hedef referansları (Build* doldurur).
        private Text _movesText;
        private RectTransform _fill;
        private float _barK, _barTx0, _barTx1, _barY, _barH;
        private readonly Image[] _starImgs = new Image[3];
        private RectTransform[] _goalIcons = new RectTransform[0];
        private Text[] _goalCounts = new Text[0];
        private Image[] _goalChecks = new Image[0];
        private int[] _shownGoals = new int[0];

        // Tahta.
        private RectTransform _pieces, _fx, _input, _endPanel, _toast;
        private RectTransform[,] _views;
        private string[,] _keys;
        private float _tk, _stoneSize, _crateSize;

        private bool _busy, _dragging, _swiped, _hintOn;
        private SwPos _down;
        private Vector2 _downLocal;
        private float _idle;
        private int _anims, _flights;
        private Coroutine _hintRoutine;
        private readonly List<Coroutine> _running = new List<Coroutine>();

        public bool Busy => _busy;
        public bool EndVisible => _endPanel != null;

        private bool InputOpen => E != null && !_busy && E.Result == SwResult.Playing && _pause == null && _goalCard == null && _endPanel == null;

        // ---- kurulum (Rebuild çağırır) --------------------------------------------------------------------------------

        private void StopPlay()
        {
            StopAllCoroutines();
            _running.Clear();
            _cardRoutine = null; _hintRoutine = null;
            _busy = _dragging = _hintOn = false;
            _anims = _flights = 0;
            _endPanel = null;
        }

        private static Sprite _crateSprite;
        private static readonly Sprite[] _woodPieces = new Sprite[6];

        private static Sprite TexSprite(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CrateSprite => _crateSprite != null ? _crateSprite : _crateSprite = TexSprite("DropHud/Crate/CrateWood");

        private static Sprite WoodPiece(int i) => _woodPieces[i] != null ? _woodPieces[i] : _woodPieces[i] = TexSprite("DropHud/Crate/WoodPiece" + i);

        /// <summary>Hedef simgesi: renk taşı ya da 'k' ahşap kasa.</summary>
        public static Sprite GoalSprite(char c) => c == 'k' ? CrateSprite : StoneSprite(c);

        /// <summary>Taş ve engel görünümlerini kurar (A1 statik verisi ya da motor tahtası).</summary>
        private void BuildPieces(float tk, float stoneSize, float crateSize)
        {
            var L = Layout;
            _tk = tk; _stoneSize = stoneSize; _crateSize = crateSize;
            _pieces = UiFactory.Rect("Pieces", _root);
            Place(_pieces, L.Grid.CenterX, L.Grid.CenterY, L.Grid.W, L.Grid.H);
            var mask = _pieces.gameObject.AddComponent<RectMask2D>();
            float pad = L.Cell * 0.3f;
            mask.padding = new Vector4(-pad, -pad, -pad, 0f); // yalnız üst kenar keser: dolum tahtanın üstünden iner
            int rows = _data.Grid.GetLength(0), cols = _data.Grid.GetLength(1);
            _views = new RectTransform[rows, cols];
            _keys = new string[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var cell = E != null ? E.Cells[r, c] : new SwCell { Color = _data.Grid[r, c] };
                    if (cell.IsEmpty) continue;
                    _views[r, c] = MakePiece(cell, r, c);
                    _keys[r, c] = Key(cell);
                }
        }

        private static string Key(SwCell c) => c.IsEmpty ? null : $"{c.Color}{(int)c.Special}{(int)c.Obstacle}{c.Hp}";

        private Vector2 Local(int r, int c)
        {
            var (x, y) = Layout.CellCenter(c, r);
            return new Vector2(x - Layout.Grid.X - 0.5f * _tk, y - Layout.Grid.Y);
        }

        /// <summary>Hücre merkezi kök (tuval) koordinatında.</summary>
        private Vector2 RootPos(int r, int c) => Local(r, c) + new Vector2(Layout.Grid.X, Layout.Grid.Y);

        private RectTransform MakePiece(SwCell cell, int r, int c, float rowOverride = float.NaN)
        {
            var rt = UiFactory.Rect($"P{r}_{c}", _pieces);
            var p = Local(r, c);
            if (!float.IsNaN(rowOverride)) p.y = LocalRowY(rowOverride);
            Place(rt, p.x, p.y, _stoneSize, _stoneSize);
            if (cell.Obstacle == SwObstacle.Wood)
            {
                var img = UiFactory.Image("Crate", rt, CrateSprite, Color.white);
                float e = (_crateSize - _stoneSize) * 0.5f;
                UiFactory.Stretch(img.rectTransform, -e, -e, -e, -e);
                if (cell.Hp >= 2) img.color = new Color(0.85f, 0.78f, 0.7f); // 2 can: koyu (hasar görseli A3'te)
                return rt;
            }
            var st = UiFactory.Image("Stone", rt, StoneSprite(cell.Color), Color.white);
            st.preserveAspect = true;
            UiFactory.Stretch(st.rectTransform);
            if (cell.Special != SwSpecial.None) AddSpecialOverlay(rt, cell.Special);
            return rt;
        }

        private float LocalRowY(float row)
        {
            // Satır aralığı sabit: 0. ve 1. satır merkezlerinden doğrusal (satır < 0 tahtanın üstü).
            float y0 = Local(0, 0).y, y1 = Layout.Grid.H > 0 && E != null && E.Rows > 1 ? Local(1, 0).y : y0 - Layout.Cell;
            return y0 + (y1 - y0) * row;
        }

        private void AddSpecialOverlay(RectTransform rt, SwSpecial k)
        {
            string sprite = k == SwSpecial.Bomb ? "proto_bomb" : k == SwSpecial.Prism ? "proto_prism" : "b09_rocket";
            var o = UiFactory.Image("Special", rt, DevSprite(sprite), Color.white);
            o.preserveAspect = true;
            float s = k == SwSpecial.Prism ? 0.82f : 0.66f;
            float sz = _stoneSize * s;
            Place(o.rectTransform, _stoneSize * 0.5f, _stoneSize * 0.5f, sz, sz);
            if (k == SwSpecial.RocketH) o.rectTransform.localRotation = Quaternion.Euler(0, 0, -45f); // görsel 45° sağ-üst bakar
            if (k == SwSpecial.RocketV) o.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
        }

        /// <summary>Rebuild sonu: giriş yüzeyi ve efekt katmanı (motorlu bölümde).</summary>
        private void AfterRebuild()
        {
            if (E == null) return;
            var L = Layout;
            var hit = UiFactory.Image("Input", _root, null, new Color(0, 0, 0, 0));
            Place(hit.rectTransform, L.Grid.CenterX, L.Grid.CenterY, L.Grid.W, L.Grid.H);
            hit.raycastTarget = true;
            hit.gameObject.AddComponent<SwipeInput>().Screen = this;
            _input = hit.rectTransform;
            _fx = UiFactory.Stretch(UiFactory.Rect("Fx", _root));
            _shownGoals = new int[E.Goals.Count];
            for (int i = 0; i < E.Goals.Count; i++) _shownGoals[i] = E.Goals[i].Remaining;
            for (int i = 0; i < _shownGoals.Length; i++) SetGoalCount(i, _shownGoals[i], false);
            SetProgress(E.Progress);
            _idle = 0f;
            if (E.Result != SwResult.Playing) ShowEnd(E.Result == SwResult.Win);
        }

        // ---- üst bölüm güncellemeleri ---------------------------------------------------------------------------------

        private void SetMoves(int m) { if (_movesText != null) _movesText.text = m.ToString(); }

        private void SetProgress(float p)
        {
            p = Mathf.Clamp01(p);
            if (_fill != null)
            {
                float fw = Mathf.Max(50f * _barK, p * (_barTx1 - _barTx0));
                Place(_fill, _barTx0 + fw * 0.5f, _barY, fw, _barH);
            }
            for (int i = 0; i < 3; i++)
                if (_starImgs[i] != null) _starImgs[i].sprite = DevSprite(p >= (i + 1) / 3f ? "b09_star_full" : "b09_star_empty");
        }

        private void SetGoalCount(int i, int v, bool pulse)
        {
            if (i < 0 || i >= _goalCounts.Length || _goalCounts[i] == null) return;
            v = Mathf.Max(0, v);
            _goalCounts[i].text = v.ToString();
            _goalCounts[i].gameObject.SetActive(v > 0);
            if (_goalChecks[i] != null) _goalChecks[i].gameObject.SetActive(v == 0);
            if (pulse && _goalIcons[i] != null) Go(Pulse(_goalIcons[i], 1.18f, 0.12f));
        }

        // ---- giriş ----------------------------------------------------------------------------------------------------

        /// <summary>Tahta üstündeki saydam yüzeyin olay köprüsü.</summary>
        private sealed class SwipeInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            public SwipeScreen Screen;
            public void OnPointerDown(PointerEventData e) => Screen.OnDown(e);
            public void OnDrag(PointerEventData e) => Screen.OnDragged(e);
            public void OnPointerUp(PointerEventData e) => Screen.OnUp(e);
        }

        private bool ToLocal(PointerEventData e, out Vector2 lp) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_input, e.position, Canvas.worldCamera, out lp);

        private bool CellAt(Vector2 lp, out SwPos p)
        {
            p = default;
            float gx = lp.x + Layout.Grid.W * 0.5f + Layout.Grid.X, gy = lp.y + Layout.Grid.H * 0.5f + Layout.Grid.Y;
            int bc = -1, br = -1; float dc = float.MaxValue, dr = float.MaxValue;
            for (int c = 0; c < E.Cols; c++) { float d = Mathf.Abs(Layout.CellCenter(c, 0).x - gx); if (d < dc) { dc = d; bc = c; } }
            for (int r = 0; r < E.Rows; r++) { float d = Mathf.Abs(Layout.CellCenter(0, r).y - gy); if (d < dr) { dr = d; br = r; } }
            if (dc > Layout.Cell * 0.6f || dr > Layout.Cell * 0.6f) return false;
            p = new SwPos(br, bc);
            return true;
        }

        private void OnDown(PointerEventData e)
        {
            ClearHint();
            _idle = 0f;
            if (!InputOpen || !ToLocal(e, out var lp) || !CellAt(lp, out var p)) return;
            _dragging = true; _swiped = false; _down = p; _downLocal = lp;
        }

        private void OnDragged(PointerEventData e)
        {
            if (!_dragging || _swiped || !InputOpen || !ToLocal(e, out var lp)) return;
            var d = lp - _downLocal;
            float th = Layout.Cell * 0.25f; // 01_CORE: hücre genişliğinin %25'i
            if (Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) < th) return;
            _swiped = true;
            SwPos to = Mathf.Abs(d.x) >= Mathf.Abs(d.y)
                ? new SwPos(_down.R, _down.C + (d.x > 0 ? 1 : -1))
                : new SwPos(_down.R + (d.y > 0 ? -1 : 1), _down.C); // tuvalde y yukarı, satır 0 üstte
            if (!E.InBounds(to) || !E.At(_down).HasStone || !E.At(to).HasStone) { Sfx?.Invoke("ui-button"); return; }
            Go(PlaySwap(_down, to));
        }

        private void OnUp(PointerEventData e)
        {
            bool tap = _dragging && !_swiped;
            _dragging = false;
            if (!tap || !InputOpen) return;
            if (E.At(_down).IsSpecial) Go(PlayTap(_down));
        }

        // ---- ipucu ----------------------------------------------------------------------------------------------------

        private float HintDelay => E != null && E.Level.Id == 1 && E.Turns == 0 ? 2f : 5f;

        private void TickPlay()
        {
            if (!InputOpen || _dragging || _hintOn) { if (!InputOpen) _idle = 0f; return; }
            _idle += Time.deltaTime;
            if (_idle < HintDelay || !E.FindHint(out var a, out var b)) return;
            _hintOn = true;
            _hintRoutine = StartCoroutine(Hint(a, b));
        }

        private IEnumerator Hint(SwPos a, SwPos b)
        {
            var va = _views[a.R, a.C]; var vb = _views[b.R, b.C];
            Vector2 dir = a == b ? Vector2.zero : (RootPos(b.R, b.C) - RootPos(a.R, a.C)).normalized;
            float amp = Layout.Cell * 0.09f;
            Vector2 pa = va != null ? va.anchoredPosition : default, pb = vb != null ? vb.anchoredPosition : default;
            for (float t = 0; _hintOn; t += Time.deltaTime)
            {
                float s = Mathf.Sin(t * 7f) * (Mathf.Repeat(t, 2.4f) < 1.2f ? 1f : 0f);
                if (a == b) { if (va != null) va.localScale = Vector3.one * (1f + 0.08f * Mathf.Abs(s)); }
                else
                {
                    if (va != null) va.anchoredPosition = pa + dir * amp * Mathf.Max(0, s);
                    if (vb != null) vb.anchoredPosition = pb - dir * amp * Mathf.Max(0, s);
                }
                yield return null;
            }
        }

        private void ClearHint()
        {
            if (!_hintOn) return;
            _hintOn = false;
            if (_hintRoutine != null) StopCoroutine(_hintRoutine);
            _hintRoutine = null;
            if (_views == null) return;
            for (int r = 0; r < _views.GetLength(0); r++)
                for (int c = 0; c < _views.GetLength(1); c++)
                {
                    var v = _views[r, c];
                    if (v == null) continue;
                    v.localScale = Vector3.one;
                    v.anchoredPosition = Local(r, c);
                }
        }

        // ---- zamanlama yardımcıları (duraklatınca durur) --------------------------------------------------------------

        private void Go(IEnumerator e) => StartCoroutine(Track(e));

        private IEnumerator Track(IEnumerator e) { _anims++; try { yield return e; } finally { _anims--; } }

        private IEnumerator Wait(float s) { for (float t = 0; t < s;) { if (_pause == null) t += Time.deltaTime; yield return null; } }

        private IEnumerator Tween(float dur, Action<float> step)
        {
            for (float t = 0; t < dur;) { if (_pause == null) t += Time.deltaTime; step(Mathf.Clamp01(t / dur)); yield return null; }
            step(1f);
        }

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

        private IEnumerator Pulse(RectTransform rt, float peak, float dur)
        {
            yield return Tween(dur, t => { if (rt != null) rt.localScale = Vector3.one * Mathf.Lerp(peak, 1f, t); });
        }

        private void HapticLevel(int level) { if (GetVibration()) KatKat.Game.Haptics.Level(level); }

        // ---- tur oynatma ----------------------------------------------------------------------------------------------

        private IEnumerator PlaySwap(SwPos a, SwPos b)
        {
            _busy = true;
            var va = _views[a.R, a.C]; var vb = _views[b.R, b.C];
            Vector2 pa = Local(a.R, a.C), pb = Local(b.R, b.C);
            var t = E.Swap(a, b);
            Sfx?.Invoke("stone-swap");
            yield return Tween(0.14f, x => { float k = EaseOut(x); if (va) va.anchoredPosition = Vector2.Lerp(pa, pb, k); if (vb) vb.anchoredPosition = Vector2.Lerp(pb, pa, k); });
            if (!t.Valid)
            {
                HapticLevel(2); // geçersiz: 140 ms dönüş, kısa 40 ms titreşim, hamle yok
                yield return Tween(0.14f, x => { float k = EaseOut(x); if (va) va.anchoredPosition = Vector2.Lerp(pb, pa, k); if (vb) vb.anchoredPosition = Vector2.Lerp(pa, pb, k); });
                _busy = false; _idle = 0f;
                yield break;
            }
            _views[a.R, a.C] = vb; _views[b.R, b.C] = va;
            (_keys[a.R, a.C], _keys[b.R, b.C]) = (_keys[b.R, b.C], _keys[a.R, a.C]);
            yield return PlayTurn(t);
        }

        private IEnumerator PlayTap(SwPos p)
        {
            _busy = true;
            var t = E.Tap(p);
            if (!t.Valid) { _busy = false; yield break; }
            yield return PlayTurn(t);
        }

        private IEnumerator PlayTurn(SwTurn t)
        {
            SetMoves(t.MovesLeft);
            HapticLevel(0);
            for (int i = 0; i < t.Waves.Count; i++) yield return PlayWave(t.Waves[i], i);
            SyncViews();
            for (float w = 0; _flights > 0 && w < 1f; w += Time.deltaTime) yield return null;
            for (int i = 0; i < E.Goals.Count; i++) if (_shownGoals[i] != E.Goals[i].Remaining) { _shownGoals[i] = E.Goals[i].Remaining; SetGoalCount(i, _shownGoals[i], false); }
            SetProgress(E.Progress);
            if (t.Shuffled) yield return PlayShuffle();
            if (t.SafetyRebuild) Debug.LogWarning("[SwipeA2] " + string.Join(" | ", E.Errors));
            if (E.Result != SwResult.Playing)
            {
                yield return Wait(0.2f);
                Sfx?.Invoke(E.Result == SwResult.Win ? "win-jingle" : "lose-jingle");
                HapticLevel(E.Result == SwResult.Win ? 2 : 1);
                ShowEnd(E.Result == SwResult.Win);
            }
            _busy = false;
            _idle = 0f;
        }

        /// <summary>Ateş merkezinden d hücre uzaktaki darbenin gecikmesi (s): roket 100 + 45/hücre (≤450), bomba 120 + halka, prizma 180 + 35 aralık.</summary>
        private static float HitTime(SwSpecial k, int d) => k switch
        {
            SwSpecial.RocketH or SwSpecial.RocketV => Mathf.Min(0.1f + d * 0.045f, 0.45f),
            SwSpecial.Bomb => 0.12f + d * 0.06f,
            SwSpecial.Prism => 0.18f + d * 0.035f,
            _ => 0f,
        };

        private IEnumerator PlayWave(SwWave w, int waveIndex)
        {
            var start = new float[w.Fires.Count];
            for (int i = 0; i < w.Fires.Count; i++)
            {
                var f = w.Fires[i];
                start[i] = f.Parent < 0 ? 0f : start[f.Parent] + HitTime(w.Fires[f.Parent].Kind, f.ParentDelay);
            }
            float end = 0.27f;
            bool anyMatch = false;
            Vector2 energySum = Vector2.zero; int energyN = 0;

            for (int i = 0; i < w.Fires.Count; i++) { Go(FireFx(w.Fires[i], start[i])); end = Mathf.Max(end, start[i] + 0.5f); }

            foreach (var c in w.Clears)
            {
                float at = 0f;
                if (c.Fire >= 0) { var f = w.Fires[c.Fire]; at = c.P == f.P ? start[c.Fire] : start[c.Fire] + HitTime(f.Kind, c.Delay); }
                else anyMatch = true;
                end = Mathf.Max(end, at + 0.27f);
                var v = _views[c.P.R, c.P.C];
                _views[c.P.R, c.P.C] = null; _keys[c.P.R, c.P.C] = null;
                if (v == null) continue;
                if (c.Goal < 0) { energySum += RootPos(c.P.R, c.P.C); energyN++; }
                Go(ClearFx(v, c, at));
            }
            foreach (var h in w.Hits)
            {
                float at = h.Fire >= 0 ? start[h.Fire] + HitTime(w.Fires[h.Fire].Kind, h.Delay) : 0f;
                end = Mathf.Max(end, at + 0.3f);
                var v = _views[h.P.R, h.P.C];
                if (h.HpAfter == 0) { _views[h.P.R, h.P.C] = null; _keys[h.P.R, h.P.C] = null; }
                else _keys[h.P.R, h.P.C] = Key(E.Cells[h.P.R, h.P.C]);
                if (v != null) Go(HitFx(v, h, at));
            }
            foreach (var b in w.Born)
            {
                var cell = new SwCell { Color = b.Color, Special = b.Kind };
                var v = MakePiece(cell, b.P.R, b.P.C);
                v.localScale = Vector3.zero;
                _views[b.P.R, b.P.C] = v; _keys[b.P.R, b.P.C] = Key(cell);
                Go(BornFx(v, 0.2f));
                end = Mathf.Max(end, 0.36f);
            }
            if (anyMatch) { Sfx?.Invoke("stone-break"); }
            if (energyN > 0) Go(EnergyFx(energySum / energyN, 0.18f, w.ScoreAfter));
            else SetProgressLater(w.ScoreAfter, end);

            yield return Wait(end);

            // Yer çekimi ve dolum: hücre başı 75 ms (≤320), dolum 25 ms aralık, inişte 60 ms ezilme.
            var spawnIdx = new Dictionary<int, int>();
            float fallEnd = 0f;
            foreach (var f in w.Falls)
            {
                RectTransform v;
                float delay = 0f;
                if (f.Spawned)
                {
                    spawnIdx.TryGetValue(f.C, out int k); spawnIdx[f.C] = k + 1;
                    delay = k * 0.025f;
                    v = MakePiece(new SwCell { Color = f.Color, Special = f.Special }, f.ToR, f.C, f.FromR);
                }
                else
                {
                    v = _views[f.FromR, f.C];
                    _views[f.FromR, f.C] = null; _keys[f.FromR, f.C] = null;
                }
                _views[f.ToR, f.C] = v; _keys[f.ToR, f.C] = Key(new SwCell { Color = f.Color, Special = f.Special });
                if (v == null) continue;
                v.name = $"P{f.ToR}_{f.C}";
                float dur = Mathf.Min(0.32f, 0.075f * (f.ToR - f.FromR));
                fallEnd = Mathf.Max(fallEnd, delay + dur + 0.06f);
                Go(FallFx(v, LocalRowY(f.FromR), Local(f.ToR, f.C).y, delay, dur));
            }
            if (w.Falls.Count > 0) Sfx?.Invoke("block-land");
            yield return Wait(fallEnd);
        }

        private void SetProgressLater(int score, float delay) => Go(ProgressAt(score, delay));

        private IEnumerator ProgressAt(int score, float delay)
        {
            yield return Wait(delay);
            SetProgress(E.Level.Stars[2] <= 0 ? 0f : score / (float)E.Level.Stars[2]);
        }

        // ---- efektler -------------------------------------------------------------------------------------------------

        /// <summary>Taşı efekt katmanına taşır (maskesiz); konumu kök koordinatında korunur.</summary>
        private void ToFx(RectTransform v) => v.SetParent(_fx, true);

        private IEnumerator ClearFx(RectTransform v, SwClear c, float at)
        {
            if (at > 0f) yield return Wait(at);
            if (v == null) yield break;
            // 90 ms: 1 → 1,12 → 0,85
            yield return Tween(0.09f, t => { if (v) v.localScale = Vector3.one * (t < 0.5f ? Mathf.Lerp(1f, 1.12f, t * 2f) : Mathf.Lerp(1.12f, 0.85f, t * 2f - 1f)); });
            if (v == null) yield break;
            bool whole = c.Color == 'R' || c.Color == 'W'; // kırmızı ve beyaz bütün uçar, diğerleri parçalanır (D5)
            if (!whole) Shards(v, StoneSprite(c.Color), 6, 0.18f);
            if (c.Goal >= 0 && c.Goal < _goalIcons.Length && _goalIcons[c.Goal] != null)
            {
                ToFx(v);
                if (!whole) v.localScale = Vector3.one * 0.6f;
                yield return Fly(v, c.Goal, 0.42f + 0.2f * Mathf.Clamp01(c.Delay / 6f));
                yield break;
            }
            yield return Tween(0.18f, t => { if (v) { v.localScale = Vector3.one * Mathf.Lerp(0.85f, 0.2f, t); SetAlpha(v, 1f - t); } });
            if (v) UiFactory.Kill(v.gameObject);
        }

        private static void SetAlpha(RectTransform v, float a)
        {
            foreach (var g in v.GetComponentsInChildren<Graphic>()) { var col = g.color; col.a = a; g.color = col; }
        }

        private void Shards(RectTransform v, Sprite s, int n, float dur)
        {
            if (s == null || _fx == null) return;
            var origin = (Vector2)_fx.InverseTransformPoint(v.position);
            for (int i = 0; i < n; i++)
            {
                var img = UiFactory.Image("Shard", _fx, s, Color.white);
                img.raycastTarget = false;
                float size = _stoneSize * UnityEngine.Random.Range(0.18f, 0.28f);
                Place(img.rectTransform, origin.x, origin.y, size, size);
                float ang = (i / (float)n) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.3f, 0.3f);
                var to = origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * _stoneSize * UnityEngine.Random.Range(0.55f, 0.9f);
                var rt = img.rectTransform;
                float rot = UnityEngine.Random.Range(-180f, 180f);
                Go(ShardFx(rt, img, origin, to, rot, dur + 0.08f));
            }
        }

        private IEnumerator ShardFx(RectTransform rt, Image img, Vector2 from, Vector2 to, float rot, float dur)
        {
            yield return Tween(dur, t =>
            {
                if (!rt) return;
                rt.anchoredPosition = Vector2.Lerp(from, to, EaseOut(t));
                rt.localRotation = Quaternion.Euler(0, 0, rot * t);
                var c = img.color; c.a = 1f - t; img.color = c;
            });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        /// <summary>Görev uçuşu (420–620 ms bezier); varışta sayaç bir azalır ve simge nabız atar.</summary>
        private IEnumerator Fly(RectTransform v, int goal, float dur)
        {
            _flights++;
            try
            {
                Vector2 from = v.anchoredPosition, to = _goalIcons[goal].anchoredPosition;
                Vector2 ctrl = new Vector2(Mathf.Lerp(from.x, to.x, 0.3f) + (from.x < to.x ? -1f : 1f) * Layout.Cell, Mathf.Max(from.y, to.y) + Layout.Cell * 0.6f);
                float s0 = v.localScale.x, s1 = Mathf.Min(1f, _goalIcons[goal].rect.width / Mathf.Max(1f, _stoneSize));
                yield return Tween(dur, t =>
                {
                    if (!v) return;
                    float k = t * t * (3f - 2f * t);
                    v.anchoredPosition = (1 - k) * (1 - k) * from + 2 * (1 - k) * k * ctrl + k * k * to;
                    v.localScale = Vector3.one * Mathf.Lerp(s0, s1, k);
                });
                if (v) UiFactory.Kill(v.gameObject);
                if (goal < _shownGoals.Length)
                {
                    _shownGoals[goal] = Mathf.Max(E.Goals[goal].Remaining, _shownGoals[goal] - 1);
                    SetGoalCount(goal, _shownGoals[goal], true);
                    Sfx?.Invoke("goal-collect");
                }
            }
            finally { _flights--; }
        }

        /// <summary>Hedef dışı kırılışların skor katkısı: yıldız çubuğuna tek, gruplanmış enerji (D5).</summary>
        private IEnumerator EnergyFx(Vector2 from, float delay, int scoreAfter)
        {
            yield return Wait(delay);
            var img = UiFactory.Image("Energy", _fx, UiArt.Circle, new Color(1f, 0.92f, 0.45f, 0.95f));
            img.raycastTarget = false;
            float s = _stoneSize * 0.34f;
            Place(img.rectTransform, from.x, from.y, s, s);
            var rt = img.rectTransform;
            float p = E.Level.Stars[2] <= 0 ? 0f : Mathf.Clamp01(scoreAfter / (float)E.Level.Stars[2]);
            Vector2 to = new Vector2(Mathf.Lerp(_barTx0, _barTx1, p), _barY);
            yield return Tween(0.42f, t => { if (rt) { float k = t * t; rt.anchoredPosition = Vector2.Lerp(from, to, k); rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.5f, k); } });
            if (rt) UiFactory.Kill(rt.gameObject);
            SetProgress(p);
            Sfx?.Invoke("star-gain");
        }

        private IEnumerator HitFx(RectTransform v, SwHit h, float at)
        {
            if (at > 0f) yield return Wait(at);
            if (v == null) yield break;
            if (h.HpAfter > 0)
            {
                Sfx?.Invoke("crate-armor");
                yield return Tween(0.14f, t => { if (v) v.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * Mathf.PI * 4f) * 8f * (1f - t)); });
                if (v) foreach (var g in v.GetComponentsInChildren<Image>()) g.color = new Color(0.82f, 0.74f, 0.66f);
                yield break;
            }
            // Ahşap: 280 ms, 6 kıymık; hedefse kasa simgesi görev ikonuna uçar.
            Sfx?.Invoke("crate-break");
            HapticLevel(1);
            var origin = (Vector2)_fx.InverseTransformPoint(v.position);
            for (int i = 0; i < 6; i++)
            {
                var sp = WoodPiece(i);
                if (sp == null) continue;
                var img = UiFactory.Image("Wood", _fx, sp, Color.white);
                img.raycastTarget = false;
                float size = _crateSize * 0.42f;
                Place(img.rectTransform, origin.x, origin.y, size, size);
                float ang = i / 6f * Mathf.PI * 2f + 0.4f;
                var to = origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) + 0.3f) * _crateSize * 0.9f;
                Go(ShardFx(img.rectTransform, img, origin, to, UnityEngine.Random.Range(-220f, 220f), 0.28f));
            }
            if (h.Goal >= 0 && h.Goal < _goalIcons.Length && _goalIcons[h.Goal] != null)
            {
                ToFx(v);
                v.localScale = Vector3.one * 0.7f;
                yield return Fly(v, h.Goal, 0.5f);
                yield break;
            }
            if (v) UiFactory.Kill(v.gameObject);
        }

        private IEnumerator BornFx(RectTransform v, float at)
        {
            yield return Wait(at);
            Sfx?.Invoke("bomb-charge");
            yield return Tween(0.16f, t => { if (v) v.localScale = Vector3.one * (t < 0.6f ? Mathf.Lerp(0f, 1.15f, t / 0.6f) : Mathf.Lerp(1.15f, 1f, (t - 0.6f) / 0.4f)); });
        }

        private IEnumerator FallFx(RectTransform v, float fromY, float toY, float delay, float dur)
        {
            var p = v.anchoredPosition; p.y = fromY; v.anchoredPosition = p;
            if (delay > 0f) yield return Wait(delay);
            yield return Tween(dur, t => { if (v) { var q = v.anchoredPosition; q.y = Mathf.Lerp(fromY, toY, t * t); v.anchoredPosition = q; } });
            yield return Tween(0.06f, t => { if (v) v.localScale = new Vector3(1f + 0.08f * Mathf.Sin(t * Mathf.PI), 1f - 0.1f * Mathf.Sin(t * Mathf.PI), 1f); });
        }

        private IEnumerator FireFx(SwFire f, float at)
        {
            if (at > 0f) yield return Wait(at);
            HapticLevel(1);
            var o = RootPos(f.P.R, f.P.C);
            switch (f.Kind)
            {
                case SwSpecial.RocketH:
                case SwSpecial.RocketV:
                {
                    Sfx?.Invoke("rocket-sweep");
                    bool h = f.Kind == SwSpecial.RocketH;
                    int n = h ? E.Cols : E.Rows;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int cells = h ? (s < 0 ? f.P.C : E.Cols - 1 - f.P.C) : (s < 0 ? E.Rows - 1 - f.P.R : f.P.R);
                        var img = UiFactory.Image("Rocket", _fx, DevSprite("b09_rocket"), Color.white);
                        img.raycastTarget = false; img.preserveAspect = true;
                        Place(img.rectTransform, o.x, o.y, _stoneSize * 0.8f, _stoneSize * 0.8f);
                        // Görsel 45° sağ-üst: sağ -45, sol 135, yukarı 45, aşağı -135.
                        img.rectTransform.localRotation = Quaternion.Euler(0, 0, h ? (s > 0 ? -45f : 135f) : (s > 0 ? 45f : -135f));
                        var dir = h ? new Vector2(s, 0) : new Vector2(0, s);
                        float dist = (cells + 1.5f) * Layout.Cell;
                        float dur = Mathf.Min(0.1f + (cells + 1) * 0.045f, 0.5f);
                        Go(TrailFx(img.rectTransform, o, o + dir * dist, dur));
                    }
                    break;
                }
                case SwSpecial.Bomb:
                {
                    Sfx?.Invoke("bomb-blast");
                    var ring = UiFactory.Image("Ring", _fx, UiArt.Circle, new Color(1f, 0.85f, 0.5f, 0.8f));
                    ring.raycastTarget = false;
                    Place(ring.rectTransform, o.x, o.y, Layout.Cell, Layout.Cell);
                    var rt = ring.rectTransform;
                    yield return Wait(0.12f);
                    yield return Tween(0.25f, t => { if (rt) { rt.localScale = Vector3.one * Mathf.Lerp(0.4f, 3.2f, EaseOut(t)); ring.color = new Color(1f, 0.85f, 0.5f, 0.8f * (1f - t)); } });
                    if (rt) UiFactory.Kill(rt.gameObject);
                    break;
                }
                case SwSpecial.Prism:
                {
                    Sfx?.Invoke("booster-recolor");
                    for (int i = 0; i < f.Area.Count; i++)
                    {
                        var q = RootPos(f.Area[i].R, f.Area[i].C);
                        var spark = UiFactory.Image("Spark", _fx, UiArt.Circle, new Color(0.9f, 0.95f, 1f, 0.9f));
                        spark.raycastTarget = false;
                        Place(spark.rectTransform, q.x, q.y, _stoneSize * 0.5f, _stoneSize * 0.5f);
                        Go(SparkFx(spark, 0.18f + i * 0.035f));
                    }
                    break;
                }
            }
        }

        private IEnumerator TrailFx(RectTransform rt, Vector2 from, Vector2 to, float dur)
        {
            yield return Tween(dur, t => { if (rt) rt.anchoredPosition = Vector2.Lerp(from, to, t); });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        private IEnumerator SparkFx(Image img, float delay)
        {
            var rt = img.rectTransform;
            rt.localScale = Vector3.zero;
            yield return Wait(delay);
            yield return Tween(0.2f, t => { if (rt) { rt.localScale = Vector3.one * Mathf.Lerp(0.3f, 1.4f, t); img.color = new Color(0.9f, 0.95f, 1f, 0.9f * (1f - t)); } });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        /// <summary>Tur sonunda görünümü motor tahtasıyla eşitler (yalnız farklı hücreleri yeniden kurar).</summary>
        private void SyncViews()
        {
            int fixedCount = 0;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    var cell = E.Cells[r, c];
                    string k = Key(cell);
                    var v = _views[r, c];
                    bool ok = k == null ? v == null : v != null && _keys[r, c] == k;
                    if (ok) { if (v) { v.anchoredPosition = Local(r, c); v.localScale = Vector3.one; v.localRotation = Quaternion.identity; } continue; }
                    fixedCount++;
                    if (v) UiFactory.Kill(v.gameObject);
                    _views[r, c] = k == null ? null : MakePiece(cell, r, c);
                    _keys[r, c] = k;
                }
            LastSyncFixes = fixedCount;
            if (fixedCount > 0) Debug.Log($"[SwipeA2] Tur sonu eşitleme: {fixedCount} hücre yeniden kuruldu.");
        }

        private IEnumerator PlayShuffle()
        {
            Toast(Loc.T("swipe.shuffle"));
            Sfx?.Invoke("booster-recolor");
            var all = new List<RectTransform>();
            foreach (var v in _views) if (v != null) all.Add(v);
            yield return Tween(0.18f, t => { foreach (var v in all) if (v) v.localScale = Vector3.one * (1f - t); });
            foreach (var v in all) if (v) UiFactory.Kill(v.gameObject);
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    var cell = E.Cells[r, c];
                    _views[r, c] = cell.IsEmpty ? null : MakePiece(cell, r, c);
                    _keys[r, c] = Key(cell);
                    if (_views[r, c]) _views[r, c].localScale = Vector3.zero;
                }
            yield return Tween(0.18f, t => { foreach (var v in _views) if (v) v.localScale = Vector3.one * EaseOut(t); });
        }

        private void Toast(string text)
        {
            if (_toast != null) UiFactory.Kill(_toast.gameObject);
            var L = Layout;
            var bg = UiFactory.Image("Toast", _root, UiArt.Box, new Color(0.18f, 0.08f, 0.3f, 0.92f), true);
            Place(bg.rectTransform, L.Grid.CenterX, L.Grid.CenterY, Mathf.Min(L.Grid.W * 0.8f, 640f), 96f);
            var t = UiFactory.Title("Text", bg.transform, text, 40, Color.white, InkPurple);
            UiFactory.Stretch(t.rectTransform);
            _toast = bg.rectTransform;
            Go(KillLater(_toast, 1.1f));
        }

        private IEnumerator KillLater(RectTransform rt, float s) { yield return Wait(s); if (rt) UiFactory.Kill(rt.gameObject); }

        // ---- bölüm sonu -----------------------------------------------------------------------------------------------

        /// <summary>Kazanma: yıldızlar ve Devam. Kaybetme: hamle bitti, Tekrar dene ve Bölümler. Ödül/kayıt A5'te.</summary>
        public void ShowEnd(bool win)
        {
            if (_endPanel != null) return;
            ClearHint();
            var L = Layout;
            _endPanel = UiFactory.Stretch(UiFactory.Rect("End", _root));
            var dim = UiFactory.Image("Dim", _endPanel, null, new Color(0.05f, 0.02f, 0.1f, 0.6f));
            UiFactory.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            float w = Mathf.Min(L.Column.W * 0.8f, 760f), h = w * (win ? 0.92f : 0.86f);
            var c = CardPanel(_endPanel, L.Column.CenterX, L.Safe.CenterY, w, h);
            var title = UiFactory.Title("Title", _endPanel, Loc.T(win ? "win.title" : "lose.moves.title"), Mathf.RoundToInt(w * 0.085f), PanelInk, Color.white);
            Place(title.rectTransform, c.CenterX, c.YMax - c.H * 0.13f, c.W, c.H * 0.2f);
            title.enableAutoSizing = true; title.fontSizeMax = Mathf.RoundToInt(w * 0.085f); title.fontSizeMin = 20;
            float bw = c.W * 0.62f, bh = bw * 125f / 235f * 0.62f;
            if (win)
            {
                int stars = E != null ? E.Stars : 3;
                float s = c.W * 0.22f;
                for (int i = 0; i < 3; i++)
                {
                    var st = UiFactory.Image("Star" + i, _endPanel, DevSprite(i < stars ? "b09_star_full" : "b09_star_empty"), Color.white);
                    st.preserveAspect = true;
                    float x = c.CenterX + (i - 1) * s * 1.1f, y = c.Y + c.H * 0.55f + (i == 1 ? s * 0.18f : 0f);
                    Place(st.rectTransform, x, y, i == 1 ? s * 1.15f : s, i == 1 ? s * 1.15f : s);
                    if (Application.isPlaying) { st.rectTransform.localScale = Vector3.zero; Go(StarIn(st.rectTransform, 0.25f + i * 0.15f, i < stars)); }
                }
                PanelButton(_endPanel, "Continue", Loc.T("btn.continue"), true, c.CenterX, c.Y + bh * 0.75f, bw, bh, () => WinContinue?.Invoke());
            }
            else
            {
                var body = UiFactory.Text("Body", _endPanel, Loc.T("lose.moves.body"), Mathf.RoundToInt(w * 0.05f), new Color(0.42f, 0.3f, 0.5f));
                Place(body.rectTransform, c.CenterX, c.Y + c.H * 0.62f, c.W * 0.9f, c.H * 0.16f);
                PanelButton(_endPanel, "Retry", Loc.T("btn.retry"), true, c.CenterX, c.Y + c.H * 0.36f, bw, bh, () => Retry?.Invoke());
                PanelButton(_endPanel, "Levels", Loc.T("btn.levels"), false, c.CenterX, c.Y + c.H * 0.36f - bh * 1.2f, bw, bh, () => ExitConfirmed?.Invoke());
            }
        }

        private IEnumerator StarIn(RectTransform rt, float delay, bool earned)
        {
            yield return Wait(delay);
            if (earned) Sfx?.Invoke("star-gain");
            yield return Tween(0.15f, t => { if (rt) rt.localScale = Vector3.one * (t < 0.7f ? Mathf.Lerp(0f, 1.2f, t / 0.7f) : Mathf.Lerp(1.2f, 1f, (t - 0.7f) / 0.3f)); });
        }

        /// <summary>Son tur sonunda görünüm ile motor arasında düzeltilen hücre sayısı (0 beklenir).</summary>
        public int LastSyncFixes { get; private set; }

        public SwEngine EngineForTest => E;

        /// <summary>PlayMode testi: hamleyi gerçek animasyonlarla oynatır ve tur bitene dek bekler.</summary>
        public IEnumerator PlayForTest(SwPos a, SwPos b)
        {
            yield return a == b ? PlayTap(a) : PlaySwap(a, b);
            while (_anims > 0 || _flights > 0) yield return null;
        }

        // ---- ekran yakalama -------------------------------------------------------------------------------------------

        /// <summary>Yakalama: hamleyi animasyonsuz uygular ve ekranı yeniden kurar.</summary>
        public SwTurn ApplyForCapture(SwPos a, SwPos b)
        {
            var t = a == b ? E.Tap(a) : E.Swap(a, b);
            _data.Moves = E.MovesLeft;
            Rebuild();
            return t;
        }
    }
}
