using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-23 Tasarım V3.2 G "Donmadan Kurtar" (L361 ilk): hamle sınırı yok, ortak süre. Kalan oran 0,75 / 0,50 / 0,25 / 0 eşiklerinde
    /// bekleyen canlılara Frost01–04 (280 ms çapraz geçiş). Süre yalnız oyuncu karar verebilirken işler (çözülme, zincir, kilit,
    /// kurtarma animasyonları ve duraklatmada durur). Açılışta 5 sn ön izleme; ilk basış ya da süre bitince sayaç başlar.
    /// </summary>
    public sealed partial class TapeStage
    {
        private float _timeLeft, _preview;
        private bool _timerOn, _frozenOut, _frostTipShown;
        private int _frostStage;
        private Image[] _frostA = new Image[0], _frostB = new Image[0];
        private float[] _shiverOff = new float[0];
        private Text _movesLbl;

        private bool _lastHaptic;

        private void FreezeReset()
        {
            _lastHaptic = false;
            _timeLeft = _lv.Freeze ? _lv.TimeLimit : 0f;
            _preview = 5f;
            _timerOn = false; _frozenOut = false; _frostTipShown = false;
            _frostStage = 0;
            _frostA = new Image[_lv.Animals.Count]; _frostB = new Image[_lv.Animals.Count];
            _shiverOff = new float[_lv.Animals.Count];
        }

        private static int FrostStageOf(float ratio) => ratio > 0.75f ? 0 : ratio > 0.5f ? 1 : ratio > 0.25f ? 2 : ratio > 0f ? 3 : 4;

        private static string Clock(float sec)
        {
            int s = Mathf.CeilToInt(Mathf.Max(0f, sec));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        /// <summary>Hamle yuvası donma bölümünde süreyi gösterir: oran >0,5 mürekkep, >0,25 turuncu, sonra mercan; son 10 sn nabız.</summary>
        private void FreezeHud()
        {
            if (!_movesText) return;
            if (_movesLbl) Loc.Set(_movesLbl, Loc.Auto(A31 ? "SÜRE" : "Süre"));
            float r = _timeLeft / Mathf.Max(1f, _lv.TimeLimit);
            _movesText.text = Clock(_timeLeft);
            _movesText.color = _timeLeft <= 0f ? GlassArt.Hex(0x9E2A22) : r > 0.5f ? (A31 ? GlassArt.Hex(0xFFF0CF) : Ink) : r > 0.25f ? GlassArt.Hex(0xC76A19) : GlassArt.Hex(0xCE493E);
            // F39.3: 10–6 sn 1,06/1000 ms; 5–3 sn 1,10/900 ms; 2–1 sn 1,12/750 ms; 0'da sabit.
            float amp = _timeLeft > 5f ? 0.06f : _timeLeft > 2f ? 0.10f : 0.12f, per = _timeLeft > 5f ? 1f : _timeLeft > 2f ? 0.9f : 0.75f;
            float ph = (_now % per) / per;
            _movesText.rectTransform.localScale = Vector3.one * (_timerOn && _timeLeft > 0f && _timeLeft <= 10f ? 1f + amp * Mathf.Sin(ph * Mathf.PI) : 1f);
            if (_timerOn && _timeLeft > 0f && _timeLeft <= 3f && !_lastHaptic) { _lastHaptic = true; Haptic?.Invoke(0); }
        }

        private bool FreezeCounting()
        {
            if (_frozenOut || _busy || SheetOpenForTest || TapeRules.Won(_lv, _st)) return false;
            return true;
        }

        private void FreezeTick(float dt)
        {
            if (!_lv.Freeze) return;
            if (!_timerOn)
            {
                // Öğretici kapandıktan sonra 5 sn ön izleme; ilk geçerli basış (sürükleme / mekanik / çözülme) sayacı hemen başlatır.
                if (_drag != null || _mech != null || _busy || _st.Used > 0) _timerOn = true;
                else if (!SheetOpenForTest) { _preview -= dt; if (_preview <= 0f) _timerOn = true; }
            }
            else if (FreezeCounting())
            {
                _timeLeft = Mathf.Max(0f, _timeLeft - dt);
                if (_timeLeft <= 0f) FreezeOut();
            }
            int stg = FrostStageOf(_timeLeft / Mathf.Max(1f, _lv.TimeLimit));
            if (_frozenOut) stg = 4;
            if (stg != _frostStage)
            {
                int was = _frostStage;
                _frostStage = stg;
                if (stg > was) FrostStageFx(stg);
            }
            FrostSync();
            FreezeHud();
        }

        /// <summary>Bekleyen her canlı için iki katman (eski/yeni) buz görseli; kurtulunca kırılır.</summary>
        private void FrostSync()
        {
            for (int a = 0; a < _lv.Animals.Count; a++)
            {
                bool wait = !_st.Rescued[a];
                if (!wait)
                {
                    if (_frostA[a] && _frostA[a].color.a > 0.01f) FrostBreak(a);
                    ColdTint(a, 0);
                    continue;
                }
                if (_frostStage == 0 && !_frostA[a]) continue;
                if (!_frostA[a])
                {
                    _frostA[a] = MakeFrost(a); _frostB[a] = MakeFrost(a);
                    SetFrost(_frostA[a], _frostStage, 1f); SetFrost(_frostB[a], 0, 0f);
                }
                // Titreme (V3.2 G3): Frost02 ±1,5 px / 220 ms her 4,5 sn; Frost03 ±2,5 px / 280 ms her 2,8 sn; başlangıç hücreye göre dağılır.
                float amp = 0f, dur = 0f, per = 1f;
                if (_frostStage == 2) { amp = 1.5f; dur = 0.22f; per = 4.5f; }
                else if (_frostStage == 3) { amp = 2.5f; dur = 0.28f; per = 2.8f; }
                float off = 0f;
                if (amp > 0f)
                {
                    var c = _lv.Animals[a];
                    float ph = (_now + (c.x * 7 + c.y * 3) * 0.37f) % per;
                    if (ph < dur) off = amp * Mathf.Sin(ph / dur * Mathf.PI * 4f);
                }
                ColdTint(a, _frostStage);
                var cr = _peek != null && a < _peek.Length ? _peek[a] : null;
                if (cr != null && cr.Root) cr.Root.anchoredPosition += new Vector2(off - _shiverOff[a], 0f);
                _shiverOff[a] = off;
                var cc = FrostPos(a);
                foreach (var im in new[] { _frostA[a], _frostB[a] })
                    if (im) im.rectTransform.anchoredPosition = new Vector2(cc.x + off, -cc.y);
            }
        }

        private Vector2 FrostPos(int a) => CellC(_lv.Animals[a]) + new Vector2(0f, -8f);

        private Image MakeFrost(int a)
        {
            var c = FrostPos(a);
            var im = Art("Frost_" + a, _over, "V32/Frost/Frost01");
            Put(im.rectTransform, c.x, c.y, 160f, 120f);
            im.raycastTarget = false;
            return im;
        }

        // V3.2 F39.2: aşama ölçek/alfa ve canlıya soğuk renk karışımı.
        private static readonly float[] FrostScale = { 1f, 1.06f, 1.06f, 1.08f, 1.04f };
        private static readonly float[] FrostAlpha = { 0f, 0.95f, 1f, 1f, 1f };
        private static readonly int[] ColdHex = { 0xFFFFFF, 0xB9F3FF, 0xA8E7FF, 0x9CDFFF, 0xA8E4F6 };
        private static readonly float[] ColdAmt = { 0f, 0.05f, 0.12f, 0.22f, 0.32f };

        private static void SetFrost(Image im, int stage, float alpha)
        {
            if (!im) return;
            int k = Mathf.Clamp(stage, 0, 4);
            var sp = stage <= 0 ? null : TapeArt.S("V32/Frost/Frost0" + Mathf.Clamp(stage, 1, 4));
            if (sp) im.sprite = sp;
            im.color = new Color(1f, 1f, 1f, stage <= 0 ? 0f : alpha * FrostAlpha[k]);
            im.rectTransform.localScale = Vector3.one * FrostScale[k];
        }

        private void ColdTint(int a, int stage)
        {
            var cr = _peek != null && a < _peek.Length ? _peek[a] : null;
            if (cr == null) return;
            int k = Mathf.Clamp(stage, 0, 4);
            cr.ColdRgb = GlassArt.Hex(ColdHex[k]);
            cr.ColdAmt = _st.Rescued[a] ? 0f : ColdAmt[k];
        }

        /// <summary>Aşama geçişi: 280 ms çapraz geçiş + kristal parıltıları ve ses (700/850/950/1100 ms).</summary>
        private void FrostStageFx(int stg)
        {
            int crystals = stg == 1 ? 4 : stg == 2 ? 6 : stg == 3 ? 8 : 10;
            float dur = stg == 1 ? 0.7f : stg == 2 ? 0.85f : stg == 3 ? 0.95f : 1.1f;
            if (stg == 1) Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.1f, 2f), 0.35f);
            else if (stg == 2) Sound?.Invoke("crystal-chime", 12f * Mathf.Log(0.8f, 2f), 0.4f);
            else if (stg == 3) Sound?.Invoke("stone-swap", 12f * Mathf.Log(0.7f, 2f), 0.4f);
            else Haptic?.Invoke(1);
            if (stg == 1 && _lv.Id == 361 && !_frostTipShown) { _frostTipShown = true; TutorialSay("Buz ilerliyor. Bantları çözmeye devam et!"); }
            for (int a = 0; a < _lv.Animals.Count; a++)
            {
                if (_st.Rescued[a]) continue;
                if (!_frostA[a]) { _frostA[a] = MakeFrost(a); _frostB[a] = MakeFrost(a); SetFrost(_frostA[a], 0, 0f); }
                var oldI = _frostA[a]; var newI = _frostB[a];
                SetFrost(newI, stg, 0f);
                if (newI) newI.transform.SetAsLastSibling();
                T(0f, 0.28f, p => { if (newI) newI.color = new Color(1f, 1f, 1f, p); if (oldI) oldI.color = new Color(1f, 1f, 1f, Mathf.Min(oldI.color.a, 1f - p)); });
                _frostA[a] = newI; _frostB[a] = oldI;
                var cpos = FrostPos(a);
                float d0 = 0.04f * a;
                After(d0, () => Burst(cpos, "FX/glint", crystals, 12f, 70f, dur * 0.7f, new Color(0.78f, 0.93f, 1f, 1f), true));
                if (stg >= 3)
                {
                    var glow = Art("FrostGlow", _fx, "FX/aqua");
                    var gr = Put(glow.rectTransform, cpos.x, cpos.y, 190f, 190f);
                    T(d0, dur, p => { if (glow) glow.color = new Color(0.7f, 0.9f, 1f, 0.35f * Mathf.Sin(p * Mathf.PI)); }, () => { if (glow) Kill(glow.gameObject); });
                }
                var cr = _peek != null && a < _peek.Length ? _peek[a] : null;
                if (cr != null) { if (stg == 3) cr.Hold("furrow", "worry"); else if (stg == 4) cr.Hold("normal", "calm"); }
            }
        }

        /// <summary>Donmadan kurtarma: 650 ms, 6–12 kırıntı, yükselen chime; buz saçılarak söner.</summary>
        private void FrostBreak(int a)
        {
            var im = _frostA[a]; var im2 = _frostB[a];
            _frostA[a] = null; _frostB[a] = null;
            var c = FrostPos(a);
            int n = 6 + 2 * Mathf.Clamp(_frostStage, 0, 3);
            Burst(c, "FX/glint", n, 10f, 110f, 0.65f, new Color(0.82f, 0.95f, 1f, 1f), true);
            Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.25f, 2f), 0.4f);
            foreach (var x in new[] { im, im2 })
            {
                var xi = x;
                if (!xi) continue;
                float a0 = xi.color.a;
                T(0f, 0.65f, p => { if (!xi) return; xi.color = new Color(1f, 1f, 1f, a0 * (1f - p)); xi.rectTransform.localScale = Vector3.one * (1f + 0.15f * p); }, () => { if (xi) Kill(xi.gameObject); });
            }
        }

        /// <summary>Süre doldu (G5): sürükleme iptal, kalan canlılar 1100 ms'de tam donar, 300 ms karartma, panel (geri alma yok).</summary>
        private void FreezeOut()
        {
            if (_frozenOut) return;
            LogEnd("sure");
            _ended = true;
            Lost?.Invoke(_index);
            _frozenOut = true;
            if (_drag != null) EndDragCancel();
            _mech = null;
            _busy = true;
            if (_peek != null) foreach (var pc in _peek) pc?.Hold("normal", "calm");
            After(0.3f, () => Sound?.Invoke("lose-jingle", 0f, 0.6f));
            After(1.35f, ShowFrozen);
        }

        private void EndDragCancel()
        {
            var h = _drag;
            _drag = null;
            _pressed = -1;
            if (h == null) return;
            h.Cancelled = true;
        }

        private void ShowFrozen()
        {
            if (UseSatinPopups) { SatinFrozen(); return; }
            var card = ResultPanel(700f);
            int who = 0;
            for (int a = 0; a < _st.Rescued.Length; a++) if (!_st.Rescued[a]) { who = a; break; }
            var cr = PanelCritter(card, Kind(who), 862f, 200f, 958f);
            cr.Hold("raised", "worry");
            cr.Breath = 2.4f;
            var fr = Art("Frost", card, "V32/Frost/Frost04");
            Put(fr.rectTransform, 540f, 845f, 264f, 210f);
            var title = GlassArt.Label("Title", card, "Süre doldu!", 66, GlassArt.Hex(0x004556));
            Put(title.rectTransform, 540f, 1005f, 780f, 90f);
            var sub = GlassArt.Label("Sub", card, "Dostların buz tuttu. Haydi, tekrar deneyelim!", 34, GlassArt.Hex(0x004556));
            sub.font = UiTypography.Body;
            Put(sub.rectTransform, 540f, 1078f, 780f, 52f);
            // F40.1: Tekrar dene turkuaz ana buton (120 px), Bölümlere dön krem (108 px), arada 24 px.
            DialogButton(card, "Dialog/Undo", "Tekrar dene", 1240f, 120f, GlassArt.Hex(0xFFFFFF), () => Go(_index));
            DialogButton(card, "Dialog/Levels", "Bölümlere dön", 1378f, 108f, GlassArt.Hex(0x004556), () => Leave());
        }

        /// <summary>Test: süreyi ileri sarar (yakalama aracı donma aşamalarını görüntüler).</summary>
        public void FreezeSkipForTest(float sec) { _timerOn = true; _timeLeft = Mathf.Max(0f, _timeLeft - sec); }
    }
}
