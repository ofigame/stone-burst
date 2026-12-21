using System;
using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>Kıyı Hazineleri: saat, taş görünümleri, kaydırma, hamlenin dalga dalga canlandırılması.</summary>
    public sealed partial class CoastStage
    {
        // ---- Saat ---------------------------------------------------------------------------------------------------------------------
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

        public void Tick(float dt)
        {
            Fit();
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

        public bool BusyForTest => _busy;

        /// <summary>Yakalama: görev engeline en yakın geçerli takası oynar (ipucu seçimiyle aynı).</summary>
        public void PlayBestForTest()
        {
            if (_busy || _over) return;
            var moves = CoastRules.ValidMoves(_st);
            if (moves.Count == 0) return;
            var best = moves[0];
            int bestN = -1;
            foreach (var m in moves)
            {
                int n = 0;
                foreach (int c in new[] { m.a, m.b })
                {
                    int x = Cx(c);
                    foreach (int d in new[] { x > 0 ? c - 1 : -1, x < _st.W - 1 ? c + 1 : -1, c - _st.W, c + _st.W })
                        if (d >= 0 && d < _st.N && (_st.Blk[d] != '\0' || _st.Spec[d] != CoastRules.None)) n++;
                }
                if (_st.Spec[m.a] != CoastRules.None || _st.Spec[m.b] != CoastRules.None) n += 3;
                if (n > bestN) { bestN = n; best = m; }
            }
            TrySwap(best.a, best.b);
        }

        public void TapFirstPowerForTest()
        {
            for (int i = 0; i < _st.N; i++)
                if (_st.Spec[i] != CoastRules.None && _st.Movable(i)) { var t = CoastRules.Tap(_st, i); if (t != null) Play(t); return; }
        }

        /// <summary>Yakalama: görevi bire indirir (kurtarma anını hızlı göstermek için).</summary>
        public void ClearGoalForTest(string kind)
        {
            if (!_st.Goals.ContainsKey(kind)) return;
            int keep = 0;
            for (int i = 0; i < _st.N && _st.Goals[kind] > 1; i++)
            {
                if (_st.Blk[i] == '\0' || CoastRules.GoalName(_st.Blk[i]) != kind) continue;
                bool nearGem = false;
                int x = Cx(i);
                foreach (int d in new[] { x > 0 ? i - 1 : -1, x < _st.W - 1 ? i + 1 : -1, i - _st.W }) if (d >= 0 && _st.HasGem(d)) nearGem = true;
                if (nearGem && keep++ < 3) continue;
                _st.Blk[i] = '\0'; _st.BHp[i] = 0;
                _st.Goals[kind]--;
            }
            CoastRules.Settle(_st, new CoastWave());
            Reconcile();
        }

        // ---- Ortam ---------------------------------------------------------------------------------------------------------------------
        private float _idle;

        private void Ambient(float dt)
        {
            if (_mother != null && !_motherBusy)
            {
                _mother.rectTransform.anchoredPosition = D2(540f, MotherY + Mathf.Sin(_now * 1.3f) * 5f);
                _mother.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(_now * 0.7f) * 1.6f);
            }
            if (_pupRt != null && !_pupBusy)
            {
                _pupRt.anchoredPosition = D2(540f, PupY + Mathf.Sin(_now * 1.8f) * 8f);
                float s = 1f + Mathf.Sin(_now * 2.4f) * 0.015f;
                _pupRt.localScale = new Vector3(s, 2f - s, 1f);
            }
            if (_helperArmed >= 0 && _helperGlow[_helperArmed] != null)
                _helperGlow[_helperArmed].color = GlassArt.A(Color.white, 0.6f + 0.3f * Mathf.Sin(_now * 6f));
            if (!_busy && !_over && _openSheet == null)
            {
                _idle += dt;
                if (_idle > 5f && !_hinting) ShowHint();
            }
        }

        // ---- Taş görünümleri -------------------------------------------------------------------------------------------------------------
        private sealed class GemView
        {
            public RectTransform Rt;
            public Image Img;
            public int Cell, Spec, Color;
        }

        private readonly Dictionary<int, GemView> _gv = new Dictionary<int, GemView>();

        private float GemSize(int cell, int spec, int color)
        {
            if (cell >= 0 && _st.Moss[cell] > 0) return 0.74f * P;
            return spec != CoastRules.None || color == 3 ? 0.91f * P : 0.875f * P;
        }

        private GemView MakeGem(int id, int cell, int spec, int color)
        {
            var v = new GemView { Cell = cell, Spec = spec, Color = color };
            float sz = GemSize(cell, spec, color);
            v.Img = UiFactory.Image("G" + id, _gems, S(spec != CoastRules.None ? SpecArt(spec) : StoneArt(color)), Color.white);
            v.Img.raycastTarget = false;
            v.Img.preserveAspect = true;
            v.Rt = v.Img.rectTransform;
            v.Rt.anchorMin = v.Rt.anchorMax = new Vector2(0f, 1f);
            v.Rt.pivot = new Vector2(0.5f, 0.5f);
            v.Rt.sizeDelta = new Vector2(sz, sz);
            v.Rt.anchoredPosition = Pos(cell);
            _gv[id] = v;
            return v;
        }

        private void KillGem(int id)
        {
            if (_gv.TryGetValue(id, out var v)) { Kill(v.Rt.gameObject); _gv.Remove(id); }
        }

        private void SetGemArt(GemView v, int spec, int color)
        {
            v.Spec = spec; v.Color = color;
            v.Img.sprite = S(spec != CoastRules.None ? SpecArt(spec) : StoneArt(color));
            float sz = GemSize(v.Cell, spec, color);
            v.Rt.sizeDelta = new Vector2(sz, sz);
        }

        /// <summary>Bütün görünümleri durumdan baştan kurar (yükleme, karıştırma, tutarlılık).</summary>
        private void RebuildViews()
        {
            foreach (var v in _gv.Values) Kill(v.Rt.gameObject);
            _gv.Clear();
            KillChildren(_blocks);
            KillChildren(_floor);
            _blockViews.Clear();
            _floorViews.Clear();
            for (int i = 0; i < _st.N; i++)
            {
                if (!_st.Act[i]) continue;
                RefreshFloor(i);
                RefreshBlock(i);
                if (_st.HasGem(i) && !_st.Gate[i]) MakeGem(_st.Id[i], i, _st.Spec[i], _st.Col[i]);
            }
            RefreshInlets();
        }

        private void RefreshInlets()
        {
            foreach (var kv in _inlets) if (kv.Value) kv.Value.enabled = !_st.Gate[kv.Key] && _st.Blk[kv.Key] == '\0';
        }

        private void RefreshFloor(int i)
        {
            string art = _st.Gate[i] ? (_st.Blk[i] == '\0' ? "Mechanisms/Bridge_Closed" : null)
                : _st.Level.Floor != null && _st.Level.Floor[Cy(i)][Cx(i)] == 'R' ? "Mechanisms/Bridge_Open"
                : _st.Moss[i] > 0 ? "Obstacles/Moss_1" : null;
            _floorViews.TryGetValue(i, out var img);
            if (art == null) { if (img) Kill(img.gameObject); _floorViews.Remove(i); return; }
            if (!img) { img = Pic("F" + i, _floor, art, CellX(i), CellY(i), 0.977f * P, 0.977f * P); _floorViews[i] = img; }
            else img.sprite = S(art);
        }

        private void RefreshBlock(int i)
        {
            char k = _st.Blk[i] != '\0' ? _st.Blk[i] : _st.Lck[i];
            int hp = _st.Blk[i] != '\0' ? _st.BHp[i] : _st.LHp[i];
            _blockViews.TryGetValue(i, out var img);
            if (k == '\0') { if (img) Kill(img.gameObject); _blockViews.Remove(i); return; }
            // Buz taşın üstünde (kilit), diğerleri hücrenin kendisi.
            var layer = _st.Lck[i] != '\0' ? _locks : _blocks;
            if (!img) { img = Pic("B" + i, layer, BlockArt(k, hp), CellX(i), CellY(i), 0.977f * P, 0.977f * P); _blockViews[i] = img; }
            else img.sprite = S(BlockArt(k, hp));
        }

        /// <summary>Hamle sonunda görünümleri durumla eşler (kaçan bir şey kalmasın).</summary>
        private void Reconcile()
        {
            var alive = new HashSet<int>();
            for (int i = 0; i < _st.N; i++)
            {
                if (!_st.Act[i]) continue;
                RefreshFloor(i);
                RefreshBlock(i);
                if (!_st.HasGem(i) || _st.Gate[i]) continue;
                int id = _st.Id[i];
                alive.Add(id);
                if (!_gv.TryGetValue(id, out var v)) v = MakeGem(id, i, _st.Spec[i], _st.Col[i]);
                v.Cell = i;
                if (v.Spec != _st.Spec[i] || v.Color != _st.Col[i]) SetGemArt(v, _st.Spec[i], _st.Col[i]);
                float sz = GemSize(i, v.Spec, v.Color);
                v.Rt.sizeDelta = new Vector2(sz, sz);
                v.Rt.anchoredPosition = Pos(i);
                v.Rt.localScale = Vector3.one;
                v.Rt.localRotation = Quaternion.identity;
                v.Img.color = Color.white;
            }
            var dead = new List<int>();
            foreach (var kv in _gv) if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
            foreach (int id in dead) KillGem(id);
            RefreshInlets();
            foreach (var g in _lv.Goals) _shown[g.Kind] = _st.GoalLeft(g.Kind);
            RefreshHud();
        }

        // ---- Dokunma ---------------------------------------------------------------------------------------------------------------------
        private int _sel = -1;
        private Vector2 _downAt;
        private bool _dragged;
        private Image _selRing;

        private int CellAt(PointerEventData e, out Vector2 design)
        {
            design = Vector2.zero;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_col, e.position, e.pressEventCamera, out var local)) return -1;
            design = new Vector2(local.x + DW / 2f, DH / 2f - local.y);
            int x = Mathf.FloorToInt((design.x - BX) / P), y = Mathf.FloorToInt((design.y - BY) / P);
            if (x < 0 || y < 0 || x >= _st.W || y >= _st.H) return -1;
            return y * _st.W + x;
        }

        private void PointerDown(PointerEventData e)
        {
            if (_busy || _over || _openSheet != null) return;
            _idle = 0f;
            ClearHint();
            int c = CellAt(e, out _downAt);
            _dragged = false;
            if (c < 0) { Select(-1); return; }
            if (_helperArmed >= 0 && _helperArmed != 1) { UseHelper(c); return; }
            if (_sel >= 0 && _sel != c && CoastRules.Adjacent(_st, _sel, c)) { int a = _sel; Select(-1); TrySwap(a, c); _dragged = true; return; }
            if (_st.Movable(c)) { Select(c); Press(c); }
            else Select(-1);
        }

        private void PointerDrag(PointerEventData e)
        {
            if (_busy || _over || _sel < 0 || _dragged) return;
            CellAt(e, out var at);
            var d = at - _downAt;
            if (d.magnitude < 0.32f * P) return;
            int x = Cx(_sel), y = Cy(_sel);
            if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) x += d.x > 0 ? 1 : -1;
            else y += d.y > 0 ? 1 : -1;
            _dragged = true;
            int a = _sel;
            Select(-1);
            if (x < 0 || y < 0 || x >= _st.W || y >= _st.H) return;
            TrySwap(a, y * _st.W + x);
        }

        private void PointerUp(PointerEventData e)
        {
            if (_busy || _over || _dragged || _sel < 0) return;
            int c = CellAt(e, out _);
            // Özel güce dokunup bırakmak onu yerinde çalıştırır.
            if (c == _sel && _st.Spec[c] != CoastRules.None && _helperArmed < 0)
            {
                Select(-1);
                var turn = CoastRules.Tap(_st, c);
                if (turn != null) Play(turn);
            }
        }

        private void Select(int c)
        {
            _sel = c;
            if (_selRing) Kill(_selRing.gameObject);
            _selRing = null;
            if (c < 0) return;
            _selRing = Pic("Sel", _gems, "FX/Light", CellX(c), CellY(c), 1.25f * P, 1.25f * P, GlassArt.A(Color.white, 0.55f));
            _selRing.transform.SetAsFirstSibling();
        }

        private void Press(int c)
        {
            int id = _st.Id[c];
            if (!_gv.TryGetValue(id, out var v)) return;
            var rt = v.Rt;
            T(0f, 0.16f, p => { if (rt) { float s = 1f + 0.08f * Mathf.Sin(p * Mathf.PI); rt.localScale = new Vector3(s, s, 1f); } });
            Sound?.Invoke("ui-stone-tap", 0f, 0.6f);
        }

        private void TrySwap(int a, int b)
        {
            if (!CoastRules.CanSwap(_st, a, b)) { Nudge(a, b); return; }
            if (_helperArmed == 1)
            {
                var ft = CoastRules.FreeSwap(_st, a, b);
                if (ft == null) return;
                _helperLeft[1]--;
                _helperArmed = -1;
                RefreshHelpers();
                Play(ft);
                return;
            }
            int ia = _st.Id[a], ib = _st.Id[b];
            var turn = CoastRules.Swap(_st, a, b);
            if (turn == null) { BadSwap(a, b, ia, ib); return; }
            Play(turn);
        }

        private void Nudge(int a, int b)
        {
            int id = _st.Id[a];
            if (!_gv.TryGetValue(id, out var v)) return;
            var rt = v.Rt;
            var from = Pos(a);
            var dir = b >= 0 && b < _st.N ? (Pos(b) - from).normalized : Vector2.zero;
            T(0f, 0.18f, p => { if (rt) rt.anchoredPosition = from + dir * (0.12f * P * Mathf.Sin(p * Mathf.PI)); });
        }

        /// <summary>Geçersiz takas: iki taş yer değiştirip geri döner, hamle düşmez.</summary>
        private void BadSwap(int a, int b, int ia, int ib)
        {
            _busy = true;
            _gv.TryGetValue(ia, out var va);
            _gv.TryGetValue(ib, out var vb);
            Vector2 pa = Pos(a), pb = Pos(b);
            Sound?.Invoke("stone-swap", 0f, 0.6f);
            T(0f, 0.28f, p =>
            {
                float k = p < 0.5f ? GlassArt.ES(p * 2f) : GlassArt.ES((1f - p) * 2f);
                if (va != null && va.Rt) va.Rt.anchoredPosition = Vector2.Lerp(pa, pb, k);
                if (vb != null && vb.Rt) vb.Rt.anchoredPosition = Vector2.Lerp(pb, pa, k);
            }, () => { _busy = false; Haptic?.Invoke(0); });
        }

        // ---- Yardımcı güçler -----------------------------------------------------------------------------------------------------------
        private void ArmHelper(int k)
        {
            if (_busy || _over || _openSheet != null) return;
            Sound?.Invoke("ui-button", 0f, 1f);
            Haptic?.Invoke(0);
            if (_helperLeft[k] <= 0) return;
            _helperArmed = _helperArmed == k ? -1 : k;
            Select(-1);
            RefreshHelpers();
        }

        private void UseHelper(int c)
        {
            int k = _helperArmed;
            int spec = k == 0 ? 0 : k == 2 ? (CoastRules.WaveH) : CoastRules.Whirl;
            var turn = CoastRules.Boost(_st, c, spec);
            if (turn == null) return;
            _helperLeft[k]--;
            _helperArmed = -1;
            RefreshHelpers();
            Play(turn);
        }

        // ---- İpucu -----------------------------------------------------------------------------------------------------------------------
        private RectTransform _hint;
        private bool _hinting;

        private void ShowHint()
        {
            var moves = CoastRules.ValidMoves(_st);
            if (moves.Count == 0) return;
            // Görev engeline komşu olan hamle önce.
            var best = moves[0];
            int bestN = -1;
            foreach (var m in moves)
            {
                int n = 0;
                foreach (int c in new[] { m.a, m.b })
                {
                    int x = Cx(c);
                    foreach (int d in new[] { x > 0 ? c - 1 : -1, x < _st.W - 1 ? c + 1 : -1, c - _st.W, c + _st.W })
                        if (d >= 0 && d < _st.N && _st.Blk[d] != '\0') n++;
                }
                if (n > bestN) { bestN = n; best = m; }
            }
            _hinting = true;
            foreach (int c in new[] { best.a, best.b })
            {
                if (!_gv.TryGetValue(_st.Id[c], out var v)) continue;
                var rt = v.Rt;
                var dir = (Pos(c == best.a ? best.b : best.a) - Pos(c)).normalized;
                var home = Pos(c);
                T(0f, 30f, p =>
                {
                    if (!rt) return;
                    float w = Mathf.Repeat(_now, 1.2f);
                    float k = w < 0.5f ? Mathf.Sin(w / 0.5f * Mathf.PI) : 0f;
                    rt.anchoredPosition = home + dir * (0.08f * P * k);
                    float s = 1f + 0.06f * k;
                    rt.localScale = new Vector3(s, s, 1f);
                }, null, "hint");
            }
        }

        private void ClearHint()
        {
            if (!_hinting) return;
            _hinting = false;
            KillTweens("hint");
            foreach (var kv in _gv)
            {
                if (kv.Value.Rt == null) continue;
                kv.Value.Rt.anchoredPosition = Pos(kv.Value.Cell);
                kv.Value.Rt.localScale = Vector3.one;
            }
        }

        // ---- Hamlenin canlandırılması ---------------------------------------------------------------------------------------------------
        private const float SwapDur = 0.16f, ClearDur = 0.2f, CellFall = 0.105f, MaxFall = 0.36f, SpawnGap = 0.042f, Squash = 0.065f;

        private void Play(CoastTurn turn)
        {
            _busy = true;
            _idle = 0f;
            ClearHint();
            RefreshHud();
            float t = 0f;
            if (turn.Swapped && turn.B >= 0)
            {
                // Takas: iki taş yer değiştirir (görünüm kimlikleri ilk dalgadan önceki hücrelere göre).
                int a = turn.A, b = turn.B;
                GemView va = null, vb = null;
                foreach (var v in _gv.Values) { if (v.Cell == a) va = v; else if (v.Cell == b) vb = v; }
                Vector2 pa = Pos(a), pb = Pos(b);
                Sound?.Invoke("stone-swap", 0f, 0.8f);
                T(0f, SwapDur, p =>
                {
                    float k = GlassArt.ES(p);
                    if (va != null && va.Rt) va.Rt.anchoredPosition = Vector2.Lerp(pa, pb, k);
                    if (vb != null && vb.Rt) vb.Rt.anchoredPosition = Vector2.Lerp(pb, pa, k);
                });
                if (va != null) va.Cell = b;
                if (vb != null) vb.Cell = a;
                t += SwapDur;
            }
            foreach (var w in turn.Waves) t = PlayWave(w, t);
            if (turn.Shuffled)
            {
                After(t, () => Shuffle());
                t += 0.7f;
            }
            After(t + 0.02f, () =>
            {
                Reconcile();
                _busy = false;
                if (turn.Win) Finish(true);
                else if (turn.Lose) Finish(false);
            });
        }

        private float PlayWave(CoastWave w, float t0)
        {
            float t = t0;
            bool blasts = w.Fired.Count > 0;
            // 1) Kırılış: eşleşen taşlar hafifçe yükselip kırılır; güçler çalışır.
            After(t, () => ClearPhase(w));
            float clear = ClearDur + (blasts ? 0.22f : 0f);
            foreach (var b in w.Fired) if (b.Spec == CoastRules.Tide || b.Combo == "buyuk_gelgit" || b.Combo == "dalga_surusu") clear = Mathf.Max(clear, 0.6f);
            t += clear;
            // 2) Düşüş ve eşzamanlı dolum.
            float fallDur = FallPhaseDuration(w);
            After(t, () => FallPhase(w));
            t += fallDur;
            // 3) Köprü ve kurtarma.
            if (w.Gates.Count > 0) { After(t, () => OpenBridge(w)); t += 0.35f; }
            foreach (int p in w.Pups) { int pp = p; After(t, () => Rescue(pp)); t += 1.25f; }
            return t;
        }

        private float FallPhaseDuration(CoastWave w)
        {
            float d = 0f;
            foreach (var f in w.Falls)
            {
                int order = 0;
                foreach (var s in w.Spawns) if (s.id == f.id) order = s.order;
                int cells = f.path.Length - 1 + (order > 0 ? order : 0);
                d = Mathf.Max(d, (order > 0 ? (order - 1) * SpawnGap : 0f) + Mathf.Clamp(cells * CellFall, CellFall, MaxFall));
            }
            foreach (var s in w.Spawns) d = Mathf.Max(d, (s.order - 1) * SpawnGap + Mathf.Clamp(s.order * CellFall, CellFall, MaxFall));
            return w.Falls.Count == 0 && w.Spawns.Count == 0 ? 0.04f : d + Squash;
        }

        private void ClearPhase(CoastWave w)
        {
            int broken = 0;
            foreach (var r in w.Removed)
            {
                if (!_gv.TryGetValue(r.Id, out var v)) continue;
                _gv.Remove(r.Id);
                var rt = v.Rt;
                var img = v.Img;
                int color = v.Color, spec = v.Spec;
                var at = rt.anchoredPosition;
                broken++;
                if (spec != CoastRules.None && r.Spec != CoastRules.None)
                {
                    // Tetiklenen güç: parlayıp söner.
                    T(0f, 0.18f, p => { if (rt) { float s = 1f + 0.35f * p; rt.localScale = new Vector3(s, s, 1f); img.color = GlassArt.A(Color.white, 1f - p); } }, () => Kill(rt.gameObject));
                    continue;
                }
                // Kırılış: taş önce hafif yükselir, sonra parçalanır.
                rt.SetAsLastSibling();
                T(0f, ClearDur, p =>
                {
                    if (!rt) return;
                    float s = p < 0.45f ? 1f + 0.12f * GlassArt.EO(p / 0.45f) : Mathf.Lerp(1.12f, 0.2f, (p - 0.45f) / 0.55f);
                    rt.localScale = new Vector3(s, s, 1f);
                    rt.anchoredPosition = at + new Vector2(0f, 0.06f * P * Mathf.Sin(Mathf.Min(1f, p / 0.45f) * Mathf.PI * 0.5f));
                    if (p > 0.45f) img.color = GlassArt.A(Color.white, 1f - (p - 0.45f) / 0.55f);
                }, () => Kill(rt.gameObject));
                int c2 = color;
                After(ClearDur * 0.45f, () => Shards(at, c2, r.Matched ? 4 : 3, r.Matched ? 2 : 1));
            }
            if (broken > 0)
            {
                Sound?.Invoke("stone-break", Mathf.Min(6f, w.Chain * 1.5f), Mathf.Min(1f, 0.55f + broken * 0.04f));
                Haptic?.Invoke(w.Chain >= 2 || broken >= 6 ? 1 : 0);
            }
            foreach (var b in w.Fired) Blast(b);
            foreach (var h in w.Hits) HitFx(h);
            foreach (var c in w.Created) After(ClearDur * 0.6f, () => CreatePower(c.cell, c.id, c.spec, c.color));
            if (w.Created.Count > 0 || w.Chain >= 2) MotherCheer(w.Created.Count > 0 ? 1.12f : 1.06f);
            GoalFlights(w);
        }

        private void CreatePower(int cell, int id, int spec, int color)
        {
            // Gelgit kombinasyonları mevcut taşı güce çevirir; diğerleri yeni taş.
            if (_gv.TryGetValue(id, out var v)) SetGemArt(v, spec, color);
            else v = MakeGem(id, cell, spec, color);
            var rt = v.Rt;
            Flash(Pos(cell), Color.white, 1.6f * P, 0.3f);
            T(0f, 0.3f, p => { if (rt) { float s = Mathf.LerpUnclamped(0.3f, 1f, GlassArt.EP(p)); rt.localScale = new Vector3(s, s, 1f); } });
            Sound?.Invoke("special-charge", 0f, 0.8f);
        }

        private void FallPhase(CoastWave w)
        {
            var spawnOrder = new Dictionary<int, (int cell, int color, int order)>();
            foreach (var s in w.Spawns)
            {
                spawnOrder[s.id] = (s.cell, s.color, s.order);
                if (!_gv.ContainsKey(s.id))
                {
                    var v = MakeGem(s.id, s.cell, CoastRules.None, s.color);
                    v.Img.color = GlassArt.A(Color.white, 0f);
                    v.Rt.anchoredPosition = Pos(s.cell) + new Vector2(0f, s.order * P);
                }
            }
            var moved = new HashSet<int>();
            foreach (var f in w.Falls)
            {
                moved.Add(f.id);
                if (!_gv.TryGetValue(f.id, out var v)) continue;
                int end = f.path[f.path.Length - 1];
                bool spawned = spawnOrder.TryGetValue(f.id, out var so);
                Animate(v, end, spawned ? so.order : 0, f.path.Length - 1);
            }
            foreach (var kv in spawnOrder)
            {
                if (moved.Contains(kv.Key) || !_gv.TryGetValue(kv.Key, out var v)) continue;
                Animate(v, kv.Value.cell, kv.Value.order, 0);
            }
            if (w.Falls.Count > 0 || w.Spawns.Count > 0) Sound?.Invoke("block-land", 0f, 0.35f);
        }

        /// <summary>Taşı hedef hücreye düşürür: hücre başına 105 ms (en çok 360 ms), girişten doğan taşlar 42 ms arayla, iniş 65 ms basılma.</summary>
        private void Animate(GemView v, int end, int order, int pathCells)
        {
            var rt = v.Rt;
            var img = v.Img;
            var from = rt.anchoredPosition;
            var to = Pos(end);
            v.Cell = end;
            float cells = Mathf.Max(1f, (from.y - to.y) / P);
            float delay = order > 0 ? (order - 1) * SpawnGap : 0f;
            float dur = Mathf.Clamp(cells * CellFall, CellFall, MaxFall);
            float sz = GemSize(end, v.Spec, v.Color);
            bool spawned = order > 0;
            T(delay, dur, p =>
            {
                if (!rt) return;
                float k = GlassArt.EI(p);
                rt.anchoredPosition = Vector2.LerpUnclamped(from, to, k);
                if (spawned) img.color = GlassArt.A(Color.white, Mathf.Clamp01(p * 3f));
            }, () =>
            {
                if (!rt) return;
                rt.sizeDelta = new Vector2(sz, sz);
                T(0f, Squash, q => { if (rt) { float s = Mathf.Sin(q * Mathf.PI) * 0.08f; rt.localScale = new Vector3(1f + s, 1f - s, 1f); } }, () => { if (rt) rt.localScale = Vector3.one; });
            });
        }

        private void Shuffle()
        {
            Sound?.Invoke("water-splash", 0f, 0.7f);
            foreach (var v in _gv.Values)
            {
                var rt = v.Rt;
                T(0f, 0.3f, p => { if (rt) { float s = 1f - 0.6f * p; rt.localScale = new Vector3(s, s, 1f); } });
            }
            After(0.32f, () =>
            {
                RebuildViews();
                foreach (var v in _gv.Values)
                {
                    var rt = v.Rt;
                    rt.localScale = Vector3.zero;
                    T(R01() * 0.12f, 0.3f, p => { if (rt) { float s = Mathf.LerpUnclamped(0f, 1f, GlassArt.EP(p)); rt.localScale = new Vector3(s, s, 1f); } });
                }
            });
        }
    }
}
