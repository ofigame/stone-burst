using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>Home Tide: kendi saatimizle hareketler, sürükle-bırak, nişan önizlemesi, bırakış ve dördüncü bırakışın çözümü.</summary>
    public sealed partial class TideStage
    {
        // ---- Saat ve ara geçişler -----------------------------------------------------------------------------------------------
        private sealed class Tw
        {
            public float Start, Dur;
            public Action<float> F;
            public Action Done;
            public string Tag;
        }

        private readonly List<Tw> _tw = new List<Tw>(), _twAdd = new List<Tw>();
        private float _now;
        private readonly System.Random _rng = new System.Random(20261221);

        private void T(float delay, float dur, Action<float> f, Action done = null, string tag = null) =>
            _twAdd.Add(new Tw { Start = _now + delay, Dur = Mathf.Max(0.0001f, dur), F = f, Done = done, Tag = tag });

        private void After(float delay, Action a) => T(delay, 0f, null, a);

        private void KillTweens(string tag = null)
        {
            if (tag == null) { _tw.Clear(); _twAdd.Clear(); return; }
            _tw.RemoveAll(t => t.Tag == tag);
            _twAdd.RemoveAll(t => t.Tag == tag);
        }

        private float R01() => (float)_rng.NextDouble();

        /// <summary>Sahne saati (Update çağırır; yakalama araçları kare kare ilerletebilir).</summary>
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
            Ambient(dt);
        }

        /// <summary>Yakalama/test: bütün hareketleri bitirir.</summary>
        public void FastForward()
        {
            for (int i = 0; i < 6000 && (_tw.Count > 0 || _twAdd.Count > 0); i++) Tick(1f / 30f);
        }

        // ---- Ortam: su, anne, yavrular, yük ışıkları -------------------------------------------------------------------------------
        private float _bubbleAt;

        private void Ambient(float dt)
        {
            float t = _now;
            if (_sky != null)
            {
                _sky.rectTransform.anchoredPosition = new Vector2(540f + Mathf.Sin(t * 0.07f) * 10f, _sky.rectTransform.anchoredPosition.y);
                _coast.rectTransform.anchoredPosition = new Vector2(540f + Mathf.Sin(t * 0.09f + 1f) * 5f, _coast.rectTransform.anchoredPosition.y);
                _surface.rectTransform.anchoredPosition = new Vector2(540f + Mathf.Sin(t * 0.45f) * 14f, -(WaterY - 177f + 196f) + Mathf.Sin(t * 0.9f) * 3f);
                _surface2.rectTransform.anchoredPosition = new Vector2(540f - Mathf.Sin(t * 0.38f + 2f) * 22f, -(WaterY - 170f + 196f) + Mathf.Sin(t * 0.8f + 1f) * 4f);
                _surface2.color = GlassArt.A(Color.white, 0.28f + 0.12f * Mathf.Sin(t * 0.6f));
                if (!_parentBusy)
                {
                    _parentRt.anchoredPosition = D2(540f, ParentY + Mathf.Sin(t * 1.4f) * 5f);
                    _parentRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.7f) * 1.4f);
                    for (int k = 0; k < 2; k++)
                        if (_paws[k]) { _paws[k].rectTransform.anchoredPosition = D2(540f + (k == 0 ? -92f : 92f) + Mathf.Sin(t * 1.1f + k) * 6f, WaterY + 36f + Mathf.Sin(t * 1.4f) * 4f); _paws[k].color = GlassArt.A(Color.white, 0.65f + 0.2f * Mathf.Sin(t * 1.7f + k * 2f)); }
                    // ParentIdle 1.5 s, ParentCall 0.3 s, ParentIdle 2.2 s (Timing_60Hz "Adult").
                    float c = Mathf.Repeat(t, 4f);
                    var want = S(c >= 1.5f && c < 1.8f ? "Otters/ParentCall" : "Otters/ParentIdle");
                    if (_parent.sprite != want) _parent.sprite = want;
                }
            }
            foreach (var p in _pups)
            {
                if (p.Gone || _rescuing == p) continue;
                float b = Mathf.Sin((t + p.Phase) * Mathf.PI * 2f / 2.8f) * 0.025f * P;
                p.Rt.anchoredPosition = D2(ColX(p.Col), PY + b);
                string want;
                if (p.Looking) want = Mathf.Repeat(t + p.Phase, 1.4f) < 0.2f ? "Otters/PupSide" : "Otters/PupLookUp";
                else
                {
                    // PupIdle 2.483 s, PupBlink 0.1 s, PupIdle 0.417 s (Timing_60Hz "IdlePocket").
                    float c = Mathf.Repeat(t + p.Phase, 3f);
                    want = c >= 2.483f && c < 2.583f ? "Otters/PupBlink" : "Otters/PupIdle";
                }
                var spr = S(want);
                if (p.Img.sprite != spr) p.Img.sprite = spr;
            }
            // Ceplerden ara sıra kabarcık yükselir.
            if (_pups.Count > 0 && _now >= _bubbleAt && _fx != null)
            {
                _bubbleAt = _now + 0.5f + R01() * 0.7f;
                var live = _pups.FindAll(q => !q.Gone);
                if (live.Count > 0)
                {
                    var q = live[_rng.Next(live.Count)];
                    Bubble(new Vector2(ColX(q.Col) + (R01() - 0.5f) * 0.9f * P, -(PY - 0.3f * P)), 0.9f * P, (0.08f + R01() * 0.08f) * P * 1.6f, 0.77f, _fx);
                }
            }
            AmbientCharge(t);
        }

        // ---- Dokunuş --------------------------------------------------------------------------------------------------------
        private bool _dragging, _flipped, _moved;
        private int _downCol;

        private bool CanAct => !_busy && !_over && _openSheet == null && _st.Next < _lv.Queue.Length;

        private Vector2 ToDesign(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_top, e.position, e.pressEventCamera, out var lp);
            // _top: üst ortaya bağlı, pivot (0.5, 1).
            return new Vector2(lp.x + 540f, -lp.y);
        }

        private static int ColAt(float x) => Mathf.Clamp(Mathf.FloorToInt((x - OX) / P), 0, W - 1);

        private void PointerDown(PointerEventData e)
        {
            if (!CanAct) return;
            var d = ToDesign(e);
            _dragging = true;
            _moved = false;
            _downCol = _handleCol;
            int c = ColAt(d.x);
            bool onHandle = Mathf.Abs(d.x - ColX(_handleCol)) < 110f && Mathf.Abs(d.y - RailY) < 70f;
            if (!onHandle) SetHandle(c);
            Sound?.Invoke("ui-stone-tap", 0f, 0.6f);
        }

        private void PointerDrag(PointerEventData e)
        {
            if (!_dragging || !CanAct) return;
            int c = ColAt(ToDesign(e).x);
            if (c != _handleCol) { _moved = true; SetHandle(c); Haptic?.Invoke(0); }
        }

        private void PointerUp(PointerEventData e)
        {
            if (!_dragging) return;
            _dragging = false;
            if (!CanAct) return;
            var d = ToDesign(e);
            bool onHandle = Mathf.Abs(d.x - ColX(_handleCol)) < 110f && Mathf.Abs(d.y - RailY) < 70f;
            // L03'ten: çifte dokunmak (sürüklemeden) ters çevirir.
            if (_lv.Flip && onHandle && !_moved && _downCol == _handleCol) { Flip(); return; }
            DropAt(_handleCol);
        }

        private void Flip()
        {
            _flipped = !_flipped;
            var h = _handle;
            Sound?.Invoke("stone-swap", 0f, 0.7f);
            T(0f, 0.15f, p => h.localRotation = Quaternion.Euler(0f, 0f, 180f * (1f - GlassArt.EO(p))), () => h.localRotation = Quaternion.identity);
            RefreshRail(false);
            ShowAim();
        }

        private void SetHandle(int c)
        {
            _handleCol = c;
            var h = _handle;
            float from = h.anchoredPosition.x, to = ColX(c);
            KillTweens("slide");
            T(0f, 0.09f, p => h.anchoredPosition = new Vector2(Mathf.Lerp(from, to, GlassArt.EO(p)), -RailY), null, "slide");
            ShowAim();
        }

        // ---- Nişan: iniş gölgesi, sütun yolu, akıntı önizlemesi -----------------------------------------------------------------------
        private RectTransform _lane;
        private Image _laneFill, _ghostLow, _ghostHigh;
        private readonly List<Image> _laneDash = new List<Image>(), _blocks = new List<Image>();

        private void BuildAim()
        {
            _lane = UiFactory.Rect("Lane", _cellLayer);
            _lane.anchorMin = _lane.anchorMax = new Vector2(0f, 1f);
            _lane.pivot = new Vector2(0.5f, 1f);
            _laneFill = GlassArt.Box("Fill", _lane, GlassArt.A(Color.white, 0.16f), 0.12f * P);
            _laneFill.raycastTarget = false;
            UiFactory.Stretch(_laneFill.rectTransform);
            _laneDash.Clear();
            for (int s = 0; s < 2; s++)
                for (int k = 0; k < 44; k++)
                {
                    var d = GlassArt.Box("Dash", _lane, GlassArt.A(Color.white, 0.7f), 1.5f);
                    d.raycastTarget = false;
                    d.rectTransform.anchorMin = d.rectTransform.anchorMax = new Vector2(s, 1f);
                    d.rectTransform.pivot = new Vector2(0.5f, 1f);
                    d.rectTransform.sizeDelta = new Vector2(3f, 16f);
                    d.rectTransform.anchoredPosition = new Vector2(0f, -k * 30f);
                    _laneDash.Add(d);
                }
            _ghostLow = GlassArt.Pic("GhostLow", _stoneLayer, GlassArt.Stone('C'), GlassArt.A(Color.white, 0.5f));
            _ghostHigh = GlassArt.Pic("GhostHigh", _stoneLayer, GlassArt.Stone('C'), GlassArt.A(Color.white, 0.5f));
            foreach (var g in new[] { _ghostLow, _ghostHigh })
            {
                g.raycastTarget = false;
                g.rectTransform.anchorMin = g.rectTransform.anchorMax = new Vector2(0f, 1f);
                g.rectTransform.sizeDelta = Vector2.one * 0.8f * P;
            }
            _lane.gameObject.SetActive(false);
        }

        private TideResult _aimRes;

        private void ShowAim()
        {
            if (_lane == null) return;
            foreach (var b in _blocks) Kill(b);
            _blocks.Clear();
            foreach (var p in _pups) p.Looking = false;
            bool show = CanAct && TideRules.CanDrop(_st, _handleCol);
            _lane.gameObject.SetActive(show);
            _ghostLow.enabled = _ghostHigh.enabled = show;
            _aimRes = null;
            if (!show) { UpdateBannerIdle(); return; }
            int c = _handleCol;
            int h = TideRules.Height(_st.Board, c);
            string pair = _lv.Queue[_st.Next];
            char low = _flipped ? pair[1] : pair[0], high = _flipped ? pair[0] : pair[1];
            _ghostLow.sprite = GlassArt.Stone(low);
            _ghostHigh.sprite = GlassArt.Stone(high);
            _ghostLow.rectTransform.anchoredPosition = CellPos(TideRules.At(c, h));
            _ghostHigh.rectTransform.anchoredPosition = CellPos(TideRules.At(c, h + 1));
            float top = RailY + 52f, bottom = RowY(h) + 0.5f * P;
            bool fourth = TideRules.IsFourth(_st);
            _aimRes = fourth ? TideRules.Preview(_st, _lv, c, _flipped) : null;
            bool rescue = _aimRes != null && _aimRes.Rescue;
            bool current = _aimRes != null && _aimRes.Linked;
            // Dördüncü bırakışta akıntı yolu yavruya dek uzanır.
            if (current) bottom = BT + H * P;
            _lane.sizeDelta = new Vector2(0.98f * P, bottom - top);
            _lane.anchoredPosition = D2(ColX(c), top);
            _laneFill.color = current ? GlassArt.Hex(0xBFF8FF, rescue ? 0.42f : 0.30f) : GlassArt.A(Color.white, 0.16f);
            for (int k = 0; k < _laneDash.Count; k++) _laneDash[k].enabled = k % 44 * 30f < bottom - top;
            if (fourth)
            {
                foreach (var p in _pups) if (!p.Gone && p.Col == c) p.Looking = true;
                // Sütun temizlenmeyecekse engeller işaretlenir.
                if (_aimRes != null && _st.Pup[c] && !_aimRes.Rescue)
                {
                    var after = _st.Clone();
                    TideRules.Drop(after, _lv, c, _flipped);
                    for (int y = 0; y < H; y++)
                    {
                        int i = TideRules.At(c, y);
                        if (after.Board[i] == '.') continue;
                        var m = GlassArt.Pic("Block", _linkLayer, GlassArt.Sheet("Aim_Blocked"), GlassArt.A(Color.white, 0.9f));
                        m.raycastTarget = false;
                        m.rectTransform.anchorMin = m.rectTransform.anchorMax = new Vector2(0f, 1f);
                        m.rectTransform.sizeDelta = Vector2.one * 0.5f * P;
                        m.rectTransform.anchoredPosition = CellPos(i) + new Vector2(0.28f * P, 0.28f * P);
                        _blocks.Add(m);
                    }
                }
            }
            UpdateBannerIdle();
        }

        private void UpdateBannerIdle()
        {
            if (_over || _busy || _st == null) return;
            if (_st.Next == 0 && _bannerKey == "intro") return;
            bool fourth = TideRules.IsFourth(_st);
            if (fourth)
            {
                if (_aimRes != null && _aimRes.Rescue) SetBanner("aim_ok", _aimRes.Linked ? Loc.T("tide.aim.current", "Akıntı yavruya ulaşacak!") : Loc.T("tide.aim.clear", "Yol açık, bırak!"));
                else SetBanner("aim", Loc.T("tide.aim", "Yavrunun üstüne bırak"));
                return;
            }
            if (_linked) SetBanner("ready", Loc.T("tide.ready", "Akıntı hazır!"));
            else if (_anyCharged) SetBanner("link", Loc.T("tide.link", "İki rengi birbirine değdir"));
            else SetBanner("build", Loc.T("tide.build", "Aynı renkten üç taş birleştir"));
        }

        // ---- Bırakış ----------------------------------------------------------------------------------------------------------------
        private TideResult _last;

        public bool DropForTest(int col) => DropAt(col);
        public void AimForTest(int col) { _handleCol = col; if (_handle) _handle.anchoredPosition = D2(ColX(col), RailY); ShowAim(); }

        private bool DropAt(int col)
        {
            if (!CanAct || !TideRules.CanDrop(_st, col))
            {
                if (CanAct) { Sound?.Invoke("ui-stone-tap", -5f, 0.6f); Shake(_handle, 6f, 0.18f); }
                return false;
            }
            var res = TideRules.Drop(_st, _lv, col, _flipped);
            if (res == null) return false;
            _last = res;
            _flipped = false;
            _busy = true;
            _lane.gameObject.SetActive(false);
            _ghostLow.enabled = _ghostHigh.enabled = false;
            foreach (var b in _blocks) Kill(b);
            _blocks.Clear();
            _handle.gameObject.SetActive(false);
            float land = AnimDrop(res);
            After(land, () =>
            {
                Sound?.Invoke("block-land", 0f, 0.9f);
                Haptic?.Invoke(0);
                RefreshCharge(true);
                if (res.Fourth) Fourth(res);
                else
                {
                    bool wasLinked = _linked;
                    int before = _chargedCount;
                    SyncCharge(true);
                    if (_linked && !wasLinked) { Sound?.Invoke("special-charge", 0f, 0.9f); Haptic?.Invoke(1); }
                    else if (_chargedCount > before) Sound?.Invoke("crystal-chime", 0f, 0.8f);
                    After(0.12f, EndTurn);
                }
            });
            RefreshHud();
            return true;
        }

        /// <summary>Çift raydan iniş hücrelerine düşer (yerçekimi hızlanması), konunca hafif ezilir.</summary>
        private float AnimDrop(TideResult res)
        {
            var low = MakeStone(res.A, res.Low);
            var high = MakeStone(res.B, res.High);
            _sv[res.A] = low;
            _sv[res.B] = high;
            float x = ColX(res.Col);
            var endLow = CellPos(res.A);
            var endHigh = CellPos(res.B);
            var startLow = new Vector2(x, -(RailY + 26f));
            var startHigh = new Vector2(x, -(RailY - 24f));
            float dist = endLow.y - startLow.y;
            float dur = Mathf.Clamp(0.10f + Mathf.Abs(dist) / 5200f, 0.12f, 0.3f);
            low.Rt.anchoredPosition = startLow;
            high.Rt.anchoredPosition = startHigh;
            low.Body.localScale = high.Body.localScale = Vector3.one * 0.62f;
            T(0f, dur, p =>
            {
                float e = p * p;
                low.Rt.anchoredPosition = Vector2.Lerp(startLow, endLow, e);
                high.Rt.anchoredPosition = Vector2.Lerp(startHigh, endHigh, e);
                float s = Mathf.Lerp(0.62f, 1f, Mathf.Min(1f, p * 2.2f));
                low.Body.localScale = high.Body.localScale = new Vector3(s, s, 1f);
            }, () =>
            {
                Squash(low.Body, 1f);
                Squash(high.Body, 0.7f);
                Foam(endLow + new Vector2(0f, -0.45f * P), 2, 0.5f);
            });
            return dur;
        }

        private void Squash(RectTransform body, float k)
        {
            T(0f, 0.16f, p =>
            {
                float a = Mathf.Sin(p * Mathf.PI) * 0.11f * k * (1f - p * 0.5f);
                body.localScale = new Vector3(1f + a, 1f - a, 1f);
            }, () => body.localScale = Vector3.one);
        }

        private void EndTurn()
        {
            _busy = false;
            if (_last != null && (_last.Win || _last.Lose)) { Finish(_last); return; }
            RefreshRail(true);
            RefreshHud();
            ShowAim();
        }

        // ---- Dördüncü bırakış: sıkışma → kırılış → akıntı → sıçrama → düşme → dalgalar → kurtarma -------------------------------------------
        private const float Tk = 1f / 60f;

        private void Fourth(TideResult res)
        {
            var groupCells = new List<int>();
            foreach (var g in res.Groups) groupCells.AddRange(g);
            if (res.Waves.Count == 0)
            {
                // Yüklü grup yok: çift kalır.
                SetBanner("weak", Loc.T("tide.weak", "Önce taşları birleştir"));
                After(0.3f, () => AfterResolve(res));
                return;
            }
            // 0–4 sıkış (0.94), 4–9 uzan (1.04), 9–13 bekle.
            foreach (int c in groupCells)
            {
                var v = _sv[c];
                if (v == null) continue;
                var body = v.Body;
                T(0f, 4 * Tk, p => body.localScale = Vector3.one * Mathf.Lerp(1f, 0.94f, GlassArt.EO(p)));
                T(4 * Tk, 5 * Tk, p => body.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.04f, GlassArt.EO(p)));
            }
            if (res.Linked)
            {
                // Bağlantı ışığı dikişten hedef sütuna koşar.
                int n = 0;
                foreach (var (a, b) in res.Seams)
                {
                    if (n++ >= 3) break;
                    var from = (CellPos(a) + CellPos(b)) * 0.5f;
                    var to = new Vector2(ColX(res.Col), from.y);
                    SparkRun(from, to, 4 * Tk, 9 * Tk);
                }
                Sound?.Invoke("special-charge", 3f, 0.9f);
            }
            After(13 * Tk, () => Burst(res, groupCells));
        }

        private void Burst(TideResult res, List<int> groupCells)
        {
            var w0 = res.Waves[0];
            ClearChargeFx();
            Haptic?.Invoke(1);
            Sound?.Invoke("bomb-blast", 0f, res.Linked ? 1f : 0.8f);
            Sound?.Invoke("stone-break", 0f, 1f);
            Punch(0.22f, res.Linked ? 1.018f : 1.01f);
            if (res.Linked) Shake(_top, 7f, 0.3f);
            // Grup merkezlerinde patlama halkası (Burst, 8 kare).
            foreach (var g in res.Groups)
            {
                Vector2 c = Vector2.zero;
                foreach (int i in g) c += CellPos(i);
                c /= g.Count;
                Flipbook("Water/Burst_", new[] { 2, 2, 2, 2, 2, 3, 3, 4 }, c, new Vector2(2.4f, 2.4f) * P, 0f, _fx);
                foreach (int i in g) Shatter(i, _st != null ? KindOf(w0, i) : 'B');
            }
            var col = new HashSet<int>(w0.Current);
            foreach (var (cell, was) in w0.Removed)
                if (!groupCells.Contains(cell) && !col.Contains(cell)) Shatter(cell, was);
            var colCrates = new List<(int cell, char was, char now)>();
            foreach (var cr in w0.Crates)
            {
                if (res.Linked && TideRules.X(cr.cell) == res.Col) colCrates.Add(cr);
                else CrateHit(cr.cell, cr.was, cr.now);
            }
            float settle = 0.32f;
            if (res.Linked)
            {
                settle = 0.62f;
                Current(res.Col, w0, colCrates);
                SetBanner("strong", Loc.T("tide.strong", "Güçlü akıntı!"));
            }
            else SetBanner("burst", Loc.T("tide.burst", "Gruplar kırıldı"));
            After(settle, () => Falls(w0, () => Cascade(res, 1)));
        }

        private static char KindOf(TideWave w, int cell)
        {
            foreach (var (c, was) in w.Removed) if (c == cell) return was;
            return 'B';
        }

        private void Cascade(TideResult res, int idx)
        {
            if (idx >= res.Waves.Count) { After(0.06f, () => AfterResolve(res)); return; }
            var w = res.Waves[idx];
            foreach (var (cell, _) in w.Removed)
            {
                var v = _sv[cell];
                if (v == null) continue;
                var body = v.Body;
                T(0f, 0.1f, p => body.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(p * Mathf.PI)));
            }
            After(0.11f, () =>
            {
                Sound?.Invoke("stone-break", idx * 1.5f, 0.9f);
                Haptic?.Invoke(0);
                Vector2 c = Vector2.zero;
                foreach (var (cell, was) in w.Removed) { c += CellPos(cell); Shatter(cell, was); }
                if (w.Removed.Count > 0) Flipbook("Water/Burst_", new[] { 2, 2, 2, 2, 2, 3, 3, 4 }, c / w.Removed.Count, Vector2.one * 1.8f * P, 0f, _fx);
                foreach (var cr in w.Crates) CrateHit(cr.cell, cr.was, cr.now);
                After(0.2f, () => Falls(w, () => Cascade(res, idx + 1)));
            });
        }

        /// <summary>Düşmeler (yerçekimi hızlanması, konunca ezilme).</summary>
        private void Falls(TideWave w, Action done)
        {
            if (w.Falls.Count == 0) { done(); return; }
            float longest = 0f;
            var moved = new List<(StoneView v, int to)>();
            foreach (var (from, to) in w.Falls)
            {
                var v = _sv[from];
                _sv[from] = null;
                if (v == null) continue;
                moved.Add((v, to));
            }
            foreach (var (v, to) in moved)
            {
                _sv[to] = v;
                var a = v.Rt.anchoredPosition;
                var b = CellPos(to);
                float dur = Mathf.Clamp(0.08f + Mathf.Abs(a.y - b.y) / 3200f, 0.1f, 0.3f);
                longest = Mathf.Max(longest, dur);
                var rt = v.Rt;
                var body = v.Body;
                T(0f, dur, p => rt.anchoredPosition = Vector2.Lerp(a, b, p * p), () => Squash(body, 0.7f));
            }
            After(longest + 0.05f, () => { Sound?.Invoke("block-land", -2f, 0.6f); done(); });
        }

        private void AfterResolve(TideResult res)
        {
            SyncCharge(false);
            if (res.Rescue)
            {
                Rescue(res);
                return;
            }
            if (res.Fourth && !res.Win && !res.Lose)
                SetBanner("miss", Loc.T("tide.miss", "Yavru hâlâ bekliyor"));
            RefreshCharge(true);
            After(0.25f, EndTurn);
        }

        // ---- Kurtarma (Rescue_beats settleGate) ---------------------------------------------------------------------------------
        private PupView _rescuing;
        private bool _parentBusy;
        private int _rescueShown;

        private void Rescue(TideResult res)
        {
            var pv = _pups.Find(p => p.Col == res.Col && !p.Gone);
            if (pv == null) { After(0.2f, EndTurn); return; }
            _rescuing = pv;
            pv.Looking = false;
            var start = new Vector2(ColX(pv.Col), -PY);
            var end = new Vector2(540f, -(WaterY - 40f));
            // Cep çözülür (0–6), yavru uzanır (0–4), yüzerek çıkar (2–32).
            var pocket = Pic("Pocket", _fly, S("Otters/Pocket"), start.x, -start.y, 1.4f * P, 1.4f * P);
            pv.Img.sprite = S("Otters/Bare_Reach");
            pv.Img.enabled = false;
            var pup = Pic("Swimmer", _fly, S("Otters/Bare_Reach"), start.x, -start.y, 1.75f * P, 1.75f * P * 416f / 320f);
            pup.preserveAspect = true;
            T(0f, 6 * Tk, p =>
            {
                pocket.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.3f, p);
                pocket.color = GlassArt.A(Color.white, 1f - p);
            }, () => Kill(pocket));
            Sound?.Invoke("water-drop", 4f, 1f);
            for (int k = 0; k < 6; k++) Bubble(start + new Vector2((R01() - 0.5f) * P, 0f), 0.9f * P, (0.08f + R01() * 0.08f) * 1.6f * P, 0.77f, _fx);
            // Su yolu yüzerken de hafifçe akar.
            var trail = CurrentStrip(res.Col, 0.6f);
            T(2 * Tk, 30 * Tk, p =>
            {
                float e = GlassArt.ES(p);
                float x = Mathf.Lerp(start.x, ColX(res.Col), e) + Mathf.Sin(p * Mathf.PI * 2f) * 0.12f * P;
                float y = Mathf.Lerp(start.y, -(BT - 40f), e);
                pup.rectTransform.anchoredPosition = new Vector2(x, y);
                int f = Mathf.Min(5, (int)(p * 6f));
                pup.sprite = S("Otters/Swim_0" + f);
                pup.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(p * Mathf.PI * 2f) * 6f);
                if (_rng.Next(4) == 0) Bubble(pup.rectTransform.anchoredPosition + new Vector2((R01() - 0.5f) * 0.6f * P, -0.4f * P), 0.9f * P, (0.06f + R01() * 0.08f) * 1.6f * P, 0.77f, _fx);
            });
            Sound?.Invoke("piece-fly", 0f, 0.8f);
            // Raydan su yüzüne, annenin kollarına.
            T(32 * Tk, 12 * Tk, p =>
            {
                var a = new Vector2(ColX(res.Col), -(BT - 40f));
                pup.rectTransform.anchoredPosition = Vector2.Lerp(a, end, GlassArt.EO(p));
                pup.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.85f, p);
            });
            _parentBusy = true;
            After(30 * Tk, () => { _parent.sprite = S("Otters/ParentCatch"); });
            Image hug = null;
            After(44 * Tk, () =>
            {
                Kill(pup);
                if (trail != null) T(0f, 0.25f, p => { if (trail.Cg) trail.Cg.alpha = 0.6f * (1f - p); }, () => KillCurrent(trail));
                // Kucaklaşma kabuğun önünde (kısa an): anne gizlenir, sarılma pozu öne çıkar.
                _parent.enabled = false;
                hug = Pic("Hug", _fly, S("Otters/CatchHug"), 540f, WaterY - 70f, 440f, 440f);
                var hrt = hug.rectTransform;
                T(0f, 0.3f, p => { if (hrt) { float s = Mathf.LerpUnclamped(0.7f, 1f, GlassArt.EP(p)); hrt.localScale = new Vector3(s, s, 1f); } });
                Flipbook("Water/Splash_", new[] { 2, 2, 2, 3, 3, 3, 4, 5 }, new Vector2(540f, -(WaterY + 30f)), new Vector2(420f, 420f), 0f, _fx, true);
                Foam(new Vector2(540f, -(WaterY + 40f)), 5, 1.2f);
                Sound?.Invoke("water-splash", 0f, 1f);
                Sound?.Invoke("goal-collect", 0f, 1f);
                Haptic?.Invoke(2);
                pv.Gone = true;
                pv.Rt.gameObject.SetActive(false);
                _rescuing = null;
                _rescueShown++;
                RefreshHud();
                PopCount();
                bool last = _st.PupsLeft == 0;
                string[] keys = { "tide.saved.1", "tide.saved.2", "tide.saved.3", "tide.saved.4", "tide.saved.5" };
                string[] fb = { "İlk yavru kurtuldu!", "İkinci yavru kurtuldu!", "Üçüncü yavru kurtuldu!", "Dördüncü yavru kurtuldu!", "Beşinci yavru kurtuldu!" };
                int k = Mathf.Clamp(_rescueShown - 1, 0, 4);
                SetBanner("saved" + _rescueShown, last ? Loc.T("tide.family", "Aile kavuştu!") : Loc.T(keys[k], fb[k]));
                if (last) Sound?.Invoke("star-gain", 0f, 1f);
            });
            After(80 * Tk, () =>
            {
                if (_st.PupsLeft == 0)
                {
                    // Son kurtarma: aile köpükten belirir.
                    Foam(new Vector2(540f, -(WaterY + 20f)), 6, 1.6f);
                    if (hug) Kill(hug);
                    var fam = Pic("Family", _fly, S("Otters/Family"), 540f, WaterY - 70f, 560f, 462f);
                    var frt = fam.rectTransform;
                    T(0f, 0.35f, p => { if (frt) { float s = Mathf.LerpUnclamped(0.6f, 1f, GlassArt.EP(p)); frt.localScale = new Vector3(s, s, 1f); } });
                    After(1.1f, () => { _parentBusy = false; EndTurn(); });
                    return;
                }
                if (hug) Kill(hug);
                _parent.enabled = true;
                _parent.sprite = S("Otters/ParentIdle");
                _parentRt.sizeDelta = new Vector2(ParentSize, ParentSize);
                _parentBusy = false;
                RefreshCharge(true);
                EndTurn();
            });
        }

        private void PopCount()
        {
            var rt = _countPill;
            T(0f, 0.36f, p => { float s = 1f + 0.22f * Mathf.Sin(p * Mathf.PI) * (1f - p * 0.3f); rt.localScale = new Vector3(s, s, 1f); }, () => rt.localScale = Vector3.one);
            var at = new Vector2(548f - 86f, -116f);
            for (int k = 0; k < 6; k++) Sparkle(at + new Vector2((R01() - 0.5f) * 140f, (R01() - 0.5f) * 60f));
        }
    }
}
