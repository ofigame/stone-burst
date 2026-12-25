using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// A3.1 araçları (A3_1_sartname_ozet.md §3): ısı tabancası (seçilen renkteki serbest bantları rulosuz eritir) ve ekstra (+3 hamle,
    /// donmada +20 sn). Stok 3, kalıcı, iade yok; 0 hamle; araçlar combo üretmez. Seçim: araç → uygun hedefler ışıldar → ilk dokunuş seçer
    /// ve etkilenecekleri gösterir → ikinci dokunuş onaylar; araç düğmesi ya da boş alan iptal eder.
    /// </summary>
    public sealed partial class TapeStage
    {
        private const string HeatKey = "tape_heat_stock", ExtraKey = "tape_extra_stock";
        public static int HeatStock { get => PlayerPrefs.GetInt(HeatKey, 3); set { PlayerPrefs.SetInt(HeatKey, Mathf.Max(0, value)); PlayerPrefs.Save(); } }
        public static int ExtraStock { get => PlayerPrefs.GetInt(ExtraKey, 3); set { PlayerPrefs.SetInt(ExtraKey, Mathf.Max(0, value)); PlayerPrefs.Save(); } }

        private bool _heatMode, _extraArmed, _extraUsedFreeze;
        private string _heatColor;
        private RectTransform _heatCatch;
        private float _extraArmAt;

        private bool HeatUsable => _lv != null && !_lv.Freeze && !(_lv.Id == 1 && !_tutorialDone) && HeatStock > 0 && !TapeRules.Over(_lv, _st);
        private bool ExtraUsable => _lv != null && ExtraStock > 0 && !TapeRules.Over(_lv, _st) && !(_lv.Id == 1 && !_tutorialDone)
            && (_lv.Freeze ? !_extraUsedFreeze && _timeLeft > 0f : TapeRules.CanExtra(_lv, _st));

        private void ResetTools()
        {
            _heatMode = false; _heatColor = null; _heatCatch = null; _extraArmed = false; _extraUsedFreeze = false;
        }

        private void RefreshTools()
        {
            void Face(RectTransform b, string pre, bool pressed, bool usable, int n)
            {
                if (!b) return;
                var face = b.Find("Vis/Face")?.GetComponent<Image>();
                var sp = TapeArt.S(pre + (pressed ? "pressed" : usable ? "normal" : "disabled"));
                if (face && sp) face.sprite = sp;
                var cnt = b.Find("Stock/N")?.GetComponent<Text>();
                if (cnt) cnt.text = n > 99 ? "99+" : n.ToString();
                var badge = b.Find("Stock")?.GetComponent<Image>();
                if (badge) badge.color = n > 0 ? Color.white : new Color(0.55f, 0.6f, 0.6f, 1f);
            }
            // E04: stok 0 ama kural uygunsa renkli kalır (dokununca satın alma).
            Face(_heatBtn, "A31/Tools/heat_", _heatMode, HeatUsable || HeatRule && SpendGold != null, HeatStock);
            Face(_extraBtn, "A31/Tools/extra_", _extraArmed, ExtraUsable || ExtraRule && SpendGold != null, ExtraStock);
        }

        private void Deny(RectTransform b)
        {
            Sound?.Invoke("tape-deny", 0f, 0.55f); Haptic?.Invoke(0);
            if (b) T(0f, 0.25f, p => { if (b) b.localRotation = Quaternion.Euler(0f, 0f, 8f * Mathf.Sin(p * Mathf.PI * 4f) * (1f - p)); }, () => { if (b) b.localRotation = Quaternion.identity; });
        }

        private void ToolSay(string msg)
        {
            if (!_cutTip)
            {
                if (_tutorial) { _tutAlpha = _tutorial.alpha; _tutorial.alpha = 0f; }
                _cutTip = Label("ToolTip", _col, msg, 40, GlassArt.Hex(0xFFFDF5), 540f, TutY, 940f, 56f);
                UiTypography.StyleTitle(_cutTip, Petrol);
                _cutTip.raycastTarget = false;
            }
            Loc.Set(_cutTip, Loc.Auto(msg));
            var rt = _cutTip.rectTransform;
            T(0f, 0.15f, p => { if (rt) rt.localScale = Vector3.one * Mathf.Lerp(1.06f, 1f, GlassArt.EO(p)); });
        }

        private void ClearSay()
        {
            if (_cutTip) Kill(_cutTip.gameObject);
            _cutTip = null;
            if (_tutorial) _tutorial.alpha = _tutAlpha;
        }

        /// <summary>Araç seçiminde uygun olmayan bantlar kararır (A3.1 §3 seçim akışı 1).</summary>
        private void ToolDim(int i, bool dim)
        {
            var v = _view != null && i < _view.Length ? _view[i] : null;
            if (v == null || !v.Body || !v.BodyImg) return;
            if (!v.Dim)
            {
                if (!dim) return;
                v.Dim = UiFactory.Image("ToolDim", v.Body, v.BodyImg.sprite, new Color(0.02f, 0.12f, 0.16f, 0f));
                v.Dim.type = v.BodyImg.type;
                v.Dim.raycastTarget = false;
                UiFactory.Stretch(v.Dim.rectTransform);
                v.Dim.transform.SetAsLastSibling();
            }
            float a = dim ? 0.5f : 0f;
            if (Mathf.Abs(v.Dim.color.a - a) > 0.001f) v.Dim.color = new Color(0.02f, 0.12f, 0.16f, a);
        }

        // ---- Isı tabancası -----------------------------------------------------------------------------------------------------------
        private void ToggleHeat()
        {
            if (_heatMode) { ExitHeat(); return; }
            if (_cutMode) ExitCut();
            DisarmExtra();
            if (!HeatUsable && TryOfferBuy("heat")) return; // stok 0: SB Gold ile satın al
            if (_busy || SheetOpenForTest || !HeatUsable) { Deny(_heatBtn); return; }
            CloseSheet();
            KillHand();
            _heatMode = true;
            _heatColor = null;
            var c = UiFactory.Image("HeatCatch", _hit.parent, null, new Color(0f, 0f, 0f, 0f));
            c.raycastTarget = true;
            _heatCatch = UiFactory.Stretch(c.rectTransform);
            _heatCatch.SetSiblingIndex(_hit.GetSiblingIndex());
            c.gameObject.AddComponent<GlassPointer>().Down = _ => ExitHeat();
            ToolModeOn(_heatBtn, HeatCol);
            ToolSay("Isı tabancası seçili: eritmek istediğin renge dokun");
            RefreshTools();
        }

        private void ExitHeat()
        {
            if (!_heatMode) return;
            _heatMode = false;
            ToolModeOff();
            _heatColor = null;
            if (_heatCatch) Kill(_heatCatch.gameObject);
            _heatCatch = null;
            ClearSay();
            if (_view != null) for (int i = 0; i < _view.Length; i++) { if (_view[i] != null && _view[i].Flash) _view[i].Flash.color = new Color(1f, 1f, 1f, 0f); ToolDim(i, false); }
            RefreshTools();
        }

        private void HeatDown(PointerEventData e)
        {
            if (_busy || SheetOpenForTest || !CellAt(e, out var cell)) { ExitHeat(); return; }
            int t = TapeRules.Top(_lv, _st, cell);
            if (t < 0) { ExitHeat(); return; }
            HeatTap(t);
        }

        /// <summary>Isı modunda banda dokunuş (test ve dokunma ortak yolu).</summary>
        public bool HeatTap(int t)
        {
            if (!_heatMode || _busy) return false;
            if (!TapeRules.CanHeat(_lv, _st, t)) { CutDeny(t); return false; }
            string col = _lv.Tapes[t].Color;
            if (_heatColor != col)
            {
                _heatColor = col;
                Sound?.Invoke("ui-button", 0f, 0.8f);
                Haptic?.Invoke(0);
                int n = TapeRules.HeatTargets(_lv, _st, col).Count;
                ToolSay(n + " bant eriyecek: onaylamak için tekrar dokun");
                return false;
            }
            return HeatConfirm(col);
        }

        public bool HeatForTest(bool select, bool confirm)
        {
            if (!_heatMode) ToggleHeat();
            if (!_heatMode || !select) return false;
            int best = -1, bn = 0;
            for (int t = 0; t < _lv.Tapes.Count; t++)
            {
                if (!_st.Active[t] || !TapeRules.CanHeat(_lv, _st, t)) continue;
                int n = TapeRules.HeatTargets(_lv, _st, _lv.Tapes[t].Color).Count;
                if (n > bn) { bn = n; best = t; }
            }
            if (best < 0) return false;
            HeatTap(best);
            return confirm && HeatTap(best);
        }

        private bool HeatConfirm(string col)
        {
            if (HeatStock <= 0) return false;
            var before = _st.Clone();
            var turn = TapeRules.Heat(_lv, _st, col);
            if (turn == null) return false;
            ExitHeat();
            HeatStock--;
            _history.Push(before);
            LogAct("HEAT:" + col);
            _tutorialDone = true;
            if (_tutorial) _tutorial.alpha = 0f;
            Haptic?.Invoke(1);
            PlayMelt(turn, before);
            RefreshTools();
            return true;
        }

        private void HeatTick()
        {
            if (_view == null) return;
            float w = 0.5f + 0.5f * Mathf.Sin(_now * Mathf.PI * 2f / 1.2f);
            for (int i = 0; i < _view.Length; i++)
            {
                var v = _view[i];
                if (v == null || !v.Flash) continue;
                bool ok = _st.Active[i] && TapeRules.CanHeat(_lv, _st, i);
                bool sel = ok && _heatColor != null && _lv.Tapes[i].Color == _heatColor;
                v.Flash.color = new Color(1f, 1f, 1f, !ok ? 0f : sel ? 0.30f + 0.12f * w : _heatColor == null ? 0.06f + 0.10f * w : 0.03f);
                ToolDim(i, _st.Active[i] && (!ok || _heatColor != null && !sel));
            }
            Vector2? aim = null;
            if (_heatColor != null)
            {
                var targets = TapeRules.HeatTargets(_lv, _st, _heatColor);
                if (targets.Count > 0) { var s = Vector2.zero; foreach (int x in targets) s += TapeCenter(x); aim = s / targets.Count; }
            }
            ToolModeTick(aim, true, true);
        }

        /// <summary>
        /// Erime (timing.csv): tabanca 0–180 ms yaklaşır, ısı dalgası 180–400, erime 400–1000 (bantlar arası 35 ms, en çok 175),
        /// damlalar 820–1180 (bant başına 4–7), tabanca 1180–1300 geri döner. Rulo yok.
        /// </summary>
        private void PlayMelt(TapeTurn turn, TapeState before)
        {
            _busy = true;
            var cen = Vector2.zero;
            foreach (int t in turn.Peeled) cen += TapeCenter(t);
            cen /= Mathf.Max(1, turn.Peeled.Count);
            // Tabanca hedeflerin sağ üstünden süzülür, namluyu hedef merkezine çevirir; alev akışı her banda sırayla.
            var gp = new Vector2(Mathf.Min(cen.x + 230f, BX + _lv.Cols * P + 40f), Mathf.Max(cen.y - 260f, BY - 60f));
            var dv = cen - gp;
            float rotZ = Mathf.Atan2(-dv.y, dv.x) * Mathf.Rad2Deg - 180f;
            var gun = Art("HeatGun", _fx, "A31/Tools/gun");
            gun.raycastTarget = false;
            var gr = Put(gun.rectTransform, gp.x + 200f, gp.y - 200f, 230f, 176f);
            gr.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            gun.color = new Color(1f, 1f, 1f, 0f);
            // Namlu: görselde sol uç (−0,42 w, +0,12 h) → döndürülüp tuval eksenine (y aşağı) çevrilir.
            var off = Quaternion.Euler(0f, 0f, rotZ) * new Vector3(-0.42f * 230f, 0.12f * 176f, 0f);
            var nozzle = gp + new Vector2(off.x, -off.y);
            float total = 0.62f + 0.035f * Mathf.Min(turn.Peeled.Count - 1, 5) + 0.62f;
            T(0f, total + 0.15f, p =>
            {
                if (!gun) return;
                float ms = p * (total + 0.15f) * 1000f, endMs = total * 1000f;
                float k = ms < 180f ? GlassArt.EO(ms / 180f) : ms < endMs ? 1f : 1f - (ms - endMs) / 150f;
                bool firing = ms > 200f && ms < 200f + 450f + 35f * Mathf.Min(turn.Peeled.Count - 1, 5);
                var shake = firing ? new Vector2(3f * Mathf.Sin(ms * 0.9f), 3f * Mathf.Cos(ms * 1.3f)) : Vector2.zero;
                Put(gr, Mathf.Lerp(gp.x + 200f, gp.x, k) + shake.x, Mathf.Lerp(gp.y - 200f, gp.y, k) + shake.y, 230f, 176f);
                gun.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k));
            }, () => { if (gun) Kill(gun.gameObject); });
            After(0.2f, () => Sound?.Invoke("stone-swap", -8f, 0.55f));
            for (int k = 0; k < turn.Peeled.Count; k++)
            {
                int t = turn.Peeled[k];
                float a0 = 0.2f + 0.035f * Mathf.Min(k, 5);
                FlameStream(nozzle, TapeCenter(t), a0, 0.45f, k);
                ScorchTape(t, a0 + 0.08f);
            }
            var wave = Art("HeatWave", _fx, "A31/Tools/heat_wave");
            var wr = Put(wave.rectTransform, cen.x, cen.y, 300f, 300f);
            wave.color = new Color(1f, 1f, 1f, 0f);
            T(0.35f, 0.6f, p => { if (!wave) return; float s = Mathf.Lerp(200f, 520f, GlassArt.EO(p)); Put(wr, cen.x, cen.y, s, s); wave.color = new Color(1f, 0.8f, 0.6f, 0.6f * Mathf.Sin(p * Mathf.PI)); }, () => { if (wave) Kill(wave.gameObject); });
            var iceNow = before.Ice != null ? (int[])before.Ice.Clone() : null;
            var hpNow = _lv.Stones.Count > 0 ? (int[])before.StoneHp.Clone() : null;
            int seq = 0;
            float end = 0f;
            for (int k = 0; k < turn.Peeled.Count; k++)
            {
                int t = turn.Peeled[k];
                float d0 = 0.62f + 0.035f * Mathf.Min(k, 5);
                MeltTape(t, d0);
                end = Mathf.Max(end, d0 + 0.62f);
                if (iceNow != null && k < turn.Thawed.Count)
                    foreach (int ti in turn.Thawed[k]) { int tti = ti, ra = --iceNow[ti], sq = seq++; After(d0 + 0.3f, () => ThawFx(tti, ra, sq)); }
                if (k < turn.Unlocked.Count) foreach (int u in turn.Unlocked[k]) UnlockFx(u, d0 + 0.5f);
                StoneStep(turn, k, hpNow, d0 + 0.35f, new List<int>());
                foreach (int a in turn.Rescued[k]) { int aa = a; After(d0 + 0.55f, () => Rescue(aa)); }
            }
            After(end, () =>
            {
                RefreshLips();
                if (_lv.Locks.Count > 0) KeyLips(_st.Active, true);
                if (_lv.Spools.Count > 0) SpoolCaps(_st.Active, true);
            });
            After(Mathf.Max(end, 1.5f) + 0.1f, () =>
            {
                RefreshHud(true);
                if (turn.Won) Victory();
                else if (turn.Lost) LoseFlow();
                else _busy = false;
                RefreshTools();
            });
        }

        private void MeltTape(int t, float d0)
        {
            var v = _view[t];
            if (v == null || !v.Wrap) return;
            var d = _lv.Tapes[t];
            bool horiz = d.Dir.x != 0;
            var cg = v.Wrap.gameObject.GetComponent<CanvasGroup>();
            if (!cg) cg = v.Wrap.gameObject.AddComponent<CanvasGroup>();
            var glow = Art("HeatGlow", v.Wrap, "A31/Tools/heat_glow");
            var glr = glow.rectTransform;
            glr.anchorMin = glr.anchorMax = glr.pivot = new Vector2(0.5f, 0.5f);
            glr.sizeDelta = horiz ? new Vector2(v.L + 30f, 170f) : new Vector2(170f, v.L + 30f);
            glow.color = new Color(1f, 0.75f, 0.5f, 0f);
            var wrap = v.Wrap; var b0 = v.Base;
            T(d0, 0.6f, p =>
            {
                if (!wrap) return;
                float e = GlassArt.EI(p);
                cg.alpha = 1f - e;
                wrap.localScale = horiz ? new Vector3(1f - 0.04f * e, 1f - 0.35f * e, 1f) : new Vector3(1f - 0.35f * e, 1f - 0.04f * e, 1f);
                wrap.anchoredPosition = b0 + new Vector2(0f, -22f * e);
                if (glow) glow.color = new Color(1f, 0.75f, 0.5f, 0.6f * Mathf.Sin(Mathf.Min(1f, p * 1.4f) * Mathf.PI));
            }, () =>
            {
                HidePerf(t);
                if (wrap) Kill(wrap.gameObject);
                if (_view[t] == v) _view[t] = null;
            });
            // Kalıntı lekesi ve 4–7 damla.
            var c = TapeCenter(t);
            var res = Art("Residue", _fx, "A31/Melt/melt_residue_" + (1 + t % 4));
            var rr = Put(res.rectTransform, c.x, c.y + 10f, horiz ? v.L * 0.8f : 120f, horiz ? 110f : v.L * 0.8f);
            res.color = new Color(1f, 1f, 1f, 0f);
            T(d0 + 0.3f, 1.1f, p => { if (res) res.color = new Color(1f, 1f, 1f, 0.55f * (p < 0.25f ? p / 0.25f : 1f - (p - 0.25f) / 0.75f)); }, () => { if (rr) Kill(rr.gameObject); });
            int nd = 4 + (t * 7 + d.Len) % 4;
            for (int q = 0; q < nd; q++)
            {
                float f = (q + 0.5f) / nd - 0.5f;
                var p0 = c + (horiz ? new Vector2(f * v.L * 0.8f, 30f) : new Vector2(((q % 2) - 0.5f) * 60f, f * v.L * 0.8f));
                var dr = Art("Drop", _fx, "A31/Melt/melt_drop_highlight");
                var drt = Put(dr.rectTransform, p0.x, p0.y, 26f, 34f);
                dr.color = new Color(1f, 1f, 1f, 0f);
                float life = 0.36f + 0.04f * (q % 3);
                T(d0 + 0.42f + 0.03f * q, life, p =>
                {
                    if (!dr) return;
                    Put(drt, p0.x, p0.y + 220f * p * p, 26f, 34f);
                    dr.color = new Color(1f, 1f, 1f, p < 0.15f ? p / 0.15f : 1f - (p - 0.15f) / 0.85f);
                }, () => { if (drt) Kill(drt.gameObject); });
            }
        }

        // ---- Ekstra (+3 hamle / +20 sn) ----------------------------------------------------------------------------------------------
        private void DisarmExtra()
        {
            if (!_extraArmed) return;
            _extraArmed = false;
            ClearSay();
            RefreshTools();
        }

        private void ExtraTap()
        {
            if (_cutMode) ExitCut();
            if (_heatMode) ExitHeat();
            if (!ExtraUsable && TryOfferBuy("extra")) return;
            if (_busy || SheetOpenForTest || !ExtraUsable) { Deny(_extraBtn); return; }
            if (!_extraArmed || _now - _extraArmAt > 4f)
            {
                _extraArmed = true; _extraArmAt = _now;
                Sound?.Invoke("ui-button", 0f, 0.8f);
                ToolSay(_lv.Freeze ? "+20 saniye: onaylamak için tekrar dokun" : "+3 hamle: onaylamak için tekrar dokun");
                RefreshTools();
                return;
            }
            _extraArmed = false;
            ClearSay();
            if (_lv.Freeze) { _extraUsedFreeze = true; _timeLeft += 20f; }
            else if (!TapeRules.Extra(_lv, _st)) { Deny(_extraBtn); return; }
            ExtraStock--;
            LogAct("EXTRA");
            Haptic?.Invoke(1);
            Sound?.Invoke("star-gain", 0f, 0.8f);
            PlusFlight();
            RefreshTools();
        }

        public bool ExtraForTest() { ExtraTap(); ExtraTap(); return _lv.Freeze ? _extraUsedFreeze : _st.ExtraMoves > 0; }

        /// <summary>Artı işareti HUD'a yay çizerek uçar (140–620 ms), sayaç 620–860 ms nabız (toplam 1050 ms).</summary>
        private void PlusFlight()
        {
            if (!_extraBtn || !_movesBox) { RefreshMoves(true); return; }
            var layer = _movesBox.parent as RectTransform;
            Vector2 from = _extraBtn.anchoredPosition, to = _movesBox.anchoredPosition + new Vector2(0f, -10f);
            var pl = Art("Plus", layer, "A31/Tools/plus");
            var pr = pl.rectTransform;
            pr.anchorMin = pr.anchorMax = _extraBtn.anchorMin; pr.pivot = new Vector2(0.5f, 0.5f);
            pr.sizeDelta = new Vector2(120f, 120f);
            pr.anchoredPosition = from;
            T(0f, 0.14f, p => { if (pr) pr.localScale = Vector3.one * Mathf.Lerp(1f, 1.18f, p); });
            T(0.14f, 0.48f, p =>
            {
                if (!pr) return;
                float e = GlassArt.ES(p);
                var mid = (from + to) / 2f + new Vector2(-180f, 260f);
                pr.anchoredPosition = (1 - e) * (1 - e) * from + 2 * (1 - e) * e * mid + e * e * to;
                pr.localScale = Vector3.one * Mathf.Lerp(1.18f, 0.55f, e);
            }, () =>
            {
                if (pr) Kill(pr.gameObject);
                RefreshMoves(true);
                if (_lv.Freeze) FreezeHud();
                var mt = _movesText ? _movesText.rectTransform : null;
                if (mt) T(0f, 0.24f, p => { if (mt) mt.localScale = Vector3.one * (1f + 0.18f * Mathf.Sin(p * Mathf.PI)); }, () => { if (mt) mt.localScale = Vector3.one; });
            });
        }
    }
}
