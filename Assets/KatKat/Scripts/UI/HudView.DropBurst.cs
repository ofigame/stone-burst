using System.Collections.Generic;
using KatKat.Core;
using KatKat.View;
using UnityEngine;
using UnityEngine.UI;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-13 Burst Flow göstergeleri (maket 01_dizme ve 02_kirma). Üst panel aşamaya göre değişir, boyu değişmez:
    /// dizmede görevler + sıradaki 2 blok + yerleşim ustalığı çubuğu (ödül işaretleri); kırmada görevler + hamle + dalga + yıldız
    /// çubuğu. Alt panelde iki roket yuvasının yanında ayraç ve takviye yuvası (maket x 168, 330 | 421 | 516).
    /// </summary>
    public sealed partial class HudView
    {
        public event System.Action ReinforcePressed;

        private RectTransform _satDizme, _satKirma, _satNextArea, _satMastTrack, _satMastFill, _satWaveGroup;
        private CanvasGroup _satDizmeCg, _satKirmaCg, _satBarCg, _satBoostCg;
        private Text _satMastText, _satWaveText;
        private Image[] _satMarkers;
        private float[] _satMarkerPop;
        private Image[] _satWaveDots;
        private int[] _satSteps = { 10, 20, 30 };
        private int _satMastPts;
        private float _satMastShown;
        private bool _satBurstOn, _satWavesOn;
        private float _satWaveT;
        private Button _satReinforce;
        private Image _satReinforceImg, _satReinforceIcon, _satReinforceBadge, _satSlotDivider;
        private Text _satReinforceCount;
        private float _satReinforcePop = 1f;
        private RectTransform _satMovesLabel, _satMovesBox;
        private readonly List<(Text t, float age)> _satFloaters = new List<(Text, float)>();

        private const float SatMastBarX = 357f, SatMastBarY = 258f, SatMastBarW = 530f, SatMastBarH = 34f;

        /// <summary>BuildSatinHead içinden: aşama kapları, sıradaki bloklar, ustalık çubuğu, dalga kutusu.</summary>
        private void BuildBurstHead(RectTransform head, RectTransform movesLabel, RectTransform movesBox)
        {
            _satMovesLabel = movesLabel;
            _satMovesBox = movesBox;
            _satDizme = UiFactory.Rect("SatDizme", head);
            UiFactory.Stretch(_satDizme);
            _satDizmeCg = _satDizme.gameObject.AddComponent<CanvasGroup>();
            _satDizmeCg.blocksRaycasts = false;
            _satKirma = UiFactory.Rect("SatKirma", head);
            UiFactory.Stretch(_satKirma);
            _satKirmaCg = _satKirma.gameObject.AddComponent<CanvasGroup>();
            _satKirmaCg.blocksRaycasts = false;
            movesLabel.SetParent(_satKirma, false);
            movesBox.SetParent(_satKirma, false);
            if (_dropBarImg != null) _satBarCg = CgOf(_dropBarImg.gameObject);

            // Sıradaki bloklar: başlık (515, 99), kutular merkez y 160.
            var nl = SatLabel("SatNextLabel", _satDizme, Loc.T("satin.next"), 40, Satin.Label);
            SatTop(nl.rectTransform, (515f - 343f) * Satin.K, 99f, 320f, 50f);
            _satNextArea = SatTop(UiFactory.Rect("SatNext", _satDizme), (515f - 343f) * Satin.K, 160f, 320f * Satin.K, 70f * Satin.K);

            // Yerleşim ustalığı: şimşek (52, 258), başlık (y 222, sola yaslı x 92), çubuk x 92–622 merkez y 258, ödül işaretleri altında.
            var ic = SatImage("SatMastIcon", _satDizme, "icon_mastery");
            ic.preserveAspect = true;
            SatTop(ic.rectTransform, (52f - 343f) * Satin.K, SatMastBarY, 44f * Satin.K, 56f * Satin.K);
            var ml = SatLabel("SatMastLabel", _satDizme, Loc.T("satin.mastery"), 32, Color.white);
            ml.alignment = TMPro.TextAlignmentOptions.Left;
            SatTop(ml.rectTransform, (92f + 170f - 343f) * Satin.K, 222f, 340f * Satin.K, 32f * Satin.K);
            var track = SatImage("SatMastTrack", _satDizme, "mastery_bar_track", true, 87f, SatMastBarH * Satin.K);
            _satMastTrack = SatTop(track.rectTransform, (SatMastBarX - 343f) * Satin.K, SatMastBarY, SatMastBarW * Satin.K, SatMastBarH * Satin.K);
            var fill = SatImage("Fill", _satMastTrack, "mastery_bar_fill", true, 60f, SatMastBarH * Satin.K * 0.62f);
            _satMastFill = fill.rectTransform;
            _satMastFill.anchorMin = new Vector2(0f, 0.5f);
            _satMastFill.anchorMax = new Vector2(0f, 0.5f);
            _satMastFill.pivot = new Vector2(0f, 0.5f);
            _satMastFill.anchoredPosition = new Vector2(SatMastBarH * Satin.K * 0.2f, 0f);
            _satMastText = SatLabel("Pts", _satMastTrack, "0 / 30", 30, Color.white);
            UiFactory.Stretch(_satMastText.rectTransform);
            _satMarkers = new Image[3];
            _satMarkerPop = new float[] { 1f, 1f, 1f };
            for (int i = 0; i < 3; i++)
            {
                var m = SatImage("SatMarker" + i, _satDizme, i == 1 ? "reward_marker_reinforce" : "reward_marker_rocket");
                m.preserveAspect = true;
                SatTop(m.rectTransform, 0f, 294f, 40f * Satin.K, 40f * Satin.K);
                _satMarkers[i] = m;
            }

            // Dalga (604): başlık y 99, kutu y 152 (108 × 41), noktalar y 195.
            _satWaveGroup = UiFactory.Rect("SatWave", _satKirma);
            UiFactory.Stretch(_satWaveGroup);
            var wl = SatLabel("SatWaveLabel", _satWaveGroup, Loc.T("satin.wave"), 40, Satin.Label);
            SatTop(wl.rectTransform, (604f - 343f) * Satin.K, 99f, 220f, 50f);
            var wb = SatImage("SatWaveBox", _satWaveGroup, "wave_box", true, 139f, 41f * Satin.K);
            SatTop(wb.rectTransform, (604f - 343f) * Satin.K, 152f, 108f * Satin.K, 41f * Satin.K);
            _satWaveText = SatLabel("N", wb.rectTransform, "0/2", 40, Color.white);
            UiFactory.Stretch(_satWaveText.rectTransform);
            _satWaveDots = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                var d = UiFactory.Image("Dot" + i, _satWaveGroup, Ui3.Rounded(20f, Color.white, Color.white, 0f, Color.white, 0f, default, 40), Color.white);
                d.raycastTarget = false;
                SatTop(d.rectTransform, ((590f + 28f * i) - 343f) * Satin.K, 195f, 18f * Satin.K, 18f * Satin.K);
                _satWaveDots[i] = d;
            }
            LayoutBurstMarkers();
            SetSatinWaves(0, 0);
            BurstPhaseHud(false);
        }

        /// <summary>Unity nesnelerinde ?? sahte null'ı görmez; açık denetim.</summary>
        private static CanvasGroup CgOf(GameObject go)
        {
            var cg = go.GetComponent<CanvasGroup>();
            if (cg == null) cg = go.AddComponent<CanvasGroup>();
            return cg;
        }

        /// <summary>Ödül işaretleri çubuk boyunca eşik oranında.</summary>
        private void LayoutBurstMarkers()
        {
            if (_satMarkers == null) return;
            int max = Mathf.Max(1, _satSteps[_satSteps.Length - 1]);
            float left = SatMastBarX - SatMastBarW * 0.5f + SatMastBarH * 0.2f, inner = SatMastBarW - SatMastBarH * 0.4f;
            for (int i = 0; i < _satMarkers.Length; i++)
            {
                var rt = _satMarkers[i].rectTransform;
                float x = left + inner * Mathf.Min(1f, _satSteps[Mathf.Min(i, _satSteps.Length - 1)] / (float)max);
                if (i == _satMarkers.Length - 1) x -= 14f; // son işaret çubuğun içinde kalsın
                rt.anchoredPosition = new Vector2((x - 343f) * Satin.K, rt.anchoredPosition.y);
                bool got = _satMastPts >= _satSteps[Mathf.Min(i, _satSteps.Length - 1)];
                _satMarkers[i].color = got ? Color.white : new Color(1f, 1f, 1f, 0.72f);
            }
        }

        private void BurstPhaseHud(bool breaking)
        {
            if (_satDizmeCg == null) return;
            bool dizme = _satBurstOn && !breaking;
            _satDizmeCg.alpha = dizme ? 1f : 0f;
            _satKirmaCg.alpha = dizme ? 0f : 1f;
            if (_satBarCg != null) _satBarCg.alpha = dizme ? 0f : 1f;
        }

        /// <summary>Bölüm başı: eşikler, puan sıfır; on false ise dizmede de eski (hamle + yıldız) görünüm.</summary>
        public void SetSatinMastery(int pts, int[] steps, bool on, bool wavesOn)
        {
            _satBurstOn = on && Satin.On;
            _satWavesOn = wavesOn;
            if (steps != null && steps.Length > 0) _satSteps = steps;
            _satMastPts = pts;
            _satMastShown = pts;
            foreach (var f in _satFloaters) if (f.t != null) Destroy(f.t.gameObject);
            _satFloaters.Clear();
            LayoutBurstMarkers();
            UpdateMastBar();
            BurstPhaseHud(_satBreak);
        }

        private void UpdateMastBar()
        {
            if (_satMastFill == null) return;
            int max = Mathf.Max(1, _satSteps[_satSteps.Length - 1]);
            float p = Mathf.Clamp01(_satMastShown / max);
            float inner = (SatMastBarW - SatMastBarH * 0.4f) * Satin.K;
            _satMastFill.sizeDelta = new Vector2(Mathf.Max(SatMastBarH * Satin.K * 0.6f, inner * p), SatMastBarH * Satin.K * 0.62f);
            _satMastFill.gameObject.SetActive(p > 0.001f);
            _satMastText.text = Mathf.Min(_satMastPts, max) + " / " + max;
        }

        /// <summary>Yerleşim puanı: "+n" çubuğa doğru yükselip söner, çubuk dolar.</summary>
        public void SatinMasteryGain(int n, int total)
        {
            _satMastPts = total;
            if (_satMastTrack == null) { _satMastShown = total; return; }
            var t = SatLabel("Gain", _satDizme, "+" + n, 46, new Color(1f, 0.93f, 0.55f));
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(160f, 60f);
            rt.anchoredPosition = _satMastTrack.anchoredPosition + new Vector2(0f, -10f);
            _satFloaters.Add((t, 0f));
            if (_satMastText != null) _satMastText.text = Mathf.Min(_satMastPts, _satSteps[_satSteps.Length - 1]) + " / " + _satSteps[_satSteps.Length - 1];
        }

        public void SatinMasteryReward(int step)
        {
            if (_satMarkerPop == null || step < 0 || step >= _satMarkerPop.Length) return;
            _satMarkerPop[step] = 0f;
            LayoutBurstMarkers();
        }

        public void SetSatinWaves(int wave, int total)
        {
            if (_satWaveGroup == null) return;
            bool on = total > 0;
            _satWaveGroup.gameObject.SetActive(on);
            float mx = (on ? 452f : 515f) - 343f;
            if (_platApplied) PlatformLayout(true); // platform prototipi: hamle kutusu bilgi şeridinin sağında kalır
            else if (_satMovesLabel != null) _satMovesLabel.anchoredPosition = new Vector2(mx * Satin.K, _satMovesLabel.anchoredPosition.y);
            if (!_platApplied && _satMovesBox != null) _satMovesBox.anchoredPosition = new Vector2(mx * Satin.K, _satMovesBox.anchoredPosition.y);
            if (!on) return;
            _satWaveText.text = wave + "/" + total;
            for (int i = 0; i < _satWaveDots.Length; i++)
                _satWaveDots[i].color = i < wave ? new Color32(0xF8, 0xCE, 0x59, 0xFF) : new Color32(0x9E, 0xBE, 0xC2, 0xFF);
        }

        /// <summary>Kehribar şerit "Yeni fırsat!" (ya da verilen yazı) 600 ms, sonra aşamanın şeridi.</summary>
        public void SatinWaveStrip(string text = null)
        {
            if (_satStripImg == null) return;
            _satStripImg.sprite = Satin.Sprite("phase_strip_amber");
            _satStripImg.pixelsPerUnitMultiplier = 120f / SatStripH;
            _satStripText.text = text ?? Loc.T("satin.phase.wave");
            _satStripPop = 0f;
            _satWaveT = 0.9f;
        }

        public void SetSatinReinforce(int count, bool pulse)
        {
            if (_satReinforceImg == null) { _satReinforceN = count; return; }
            _satReinforceN = count;
            bool has = count > 0;
            _satReinforceImg.sprite = Satin.Sprite(has ? "rocket_slot_empty" : "reinforce_slot_empty");
            _satReinforceIcon.gameObject.SetActive(has);
            _satReinforceBadge.gameObject.SetActive(has);
            _satReinforceCount.text = count.ToString();
            if (pulse) _satReinforcePop = 0f;
        }

        private int _satReinforceN;
        public int SatinReinforceShown => _satReinforceN;

        /// <summary>LayoutSatinTray içinden: takviye yuvası ve ayraç (_trayRoot'un içinde, roket yuvalarıyla aynı sırada).</summary>
        private void LayoutBurstSlot()
        {
            if (_trayRoot == null) return;
            if (_satReinforce == null)
            {
                _satReinforce = UiFactory.SpriteButton("SatReinforce", _trayRoot, Satin.Sprite("reinforce_slot_empty"), new Vector2(185f, 140f), () => ReinforcePressed?.Invoke());
                _satReinforceImg = (Image)_satReinforce.targetGraphic;
                _satReinforceImg.type = Image.Type.Sliced;
                _satReinforceImg.preserveAspect = false;
                _satReinforceIcon = SatImage("Icon", (RectTransform)_satReinforce.transform, "icon_reinforce");
                _satReinforceIcon.preserveAspect = true;
                var irt = _satReinforceIcon.rectTransform;
                irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
                irt.anchoredPosition = new Vector2(0f, 2f);
                _satReinforceBadge = SatImage("Badge", (RectTransform)_satReinforce.transform, "count_badge");
                _satReinforceBadge.preserveAspect = true;
                var brt = _satReinforceBadge.rectTransform;
                brt.anchorMin = brt.anchorMax = new Vector2(1f, 0f);
                brt.anchoredPosition = new Vector2(-14f, 16f);
                brt.sizeDelta = Vector2.one * 46f;
                _satReinforceCount = SatLabel("N", brt, "1", 30, Satin.Ink);
                _satReinforceCount.outlineWidth = 0f;
                UiFactory.Stretch(_satReinforceCount.rectTransform);
                _satSlotDivider = SatImage("SatSlotDivider", _trayRoot, "slot_divider");
                SetSatinReinforce(_satReinforceN, false);
            }
            bool on = _dropOn && _satWavesOn;
            _satReinforce.gameObject.SetActive(on);
            _satSlotDivider.gameObject.SetActive(on);
            if (!on) return;
            var rt = (RectTransform)_satReinforce.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2((516f - 343f) * Satin.K, 0f);
            rt.sizeDelta = new Vector2(185f, 140f * SatS);
            _satReinforceImg.pixelsPerUnitMultiplier = 64f / 34f;
            _satReinforceIcon.rectTransform.sizeDelta = new Vector2(120f, 104f) * SatS;
            var drt = _satSlotDivider.rectTransform;
            drt.anchorMin = drt.anchorMax = new Vector2(0.5f, 0.5f);
            drt.anchoredPosition = new Vector2((421f - 343f) * Satin.K, 0f);
            drt.sizeDelta = new Vector2(6f, 120f * SatS);
        }

        /// <summary>Sıradaki iki blok (dizmede); a null ise alan boşalır.</summary>
        public void SetSatinNext(DropBlocks.Piece a, DropBlocks.Piece b)
        {
            if (_satNextArea == null) return;
            for (int i = _satNextArea.childCount - 1; i >= 0; i--)
            {
                var old = _satNextArea.GetChild(i).gameObject;
                old.SetActive(false); // Destroy kare sonunda; aynı karede eski kutu çizilmesin
                Destroy(old);
            }
            var list = new List<DropBlocks.Piece>();
            if (a != null) list.Add(a);
            if (b != null) list.Add(b);
            if (list.Count == 0) return;
            float k = Satin.K, boxH = 70f * k, pad = 12f * k, gap = 14f * k, maxW = 320f * k;
            var sizes = new List<(int rows, int cols)>();
            float total = 0f;
            foreach (var p in list)
            {
                int rows = 0, cols = 0;
                for (int i = 0; i < p.Count; i++) { rows = Mathf.Max(rows, p.Dy(i) + 1); cols = Mathf.Max(cols, p.Dx(i) + 1); }
                sizes.Add((rows, cols));
            }
            float st = 34f * k;
            foreach (var s in sizes) st = Mathf.Min(st, (boxH - pad * 1.2f) / s.rows);
            for (int pass = 0; pass < 2; pass++)
            {
                total = gap * (list.Count - 1);
                foreach (var s in sizes) total += s.cols * st + pad * 2f;
                if (total <= maxW) break;
                st *= (maxW - gap * (list.Count - 1) - pad * 2f * list.Count) / (total - gap * (list.Count - 1) - pad * 2f * list.Count);
            }
            float x = -total * 0.5f;
            for (int j = 0; j < list.Count; j++)
            {
                var p = list[j];
                var (rows, cols) = sizes[j];
                float w = cols * st + pad * 2f;
                var box = SatImage("Box" + j, _satNextArea, "next_blocks_box", true, 155f, boxH);
                var brt = box.rectTransform;
                brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
                brt.sizeDelta = new Vector2(Mathf.Max(w, boxH), boxH);
                brt.anchoredPosition = new Vector2(x + w * 0.5f, 0f);
                if (j > 0) box.color = new Color(1f, 1f, 1f, 0.92f);
                for (int i = 0; i < p.Count; i++)
                {
                    var c = p.Colors[0][i];
                    var spr = p.IsMystery(i) ? MysteryArt.Sprite() : PremiumArt.Chip(c) ?? UiArt.Chip(c);
                    if (p.IsCrate(i)) spr = KatKat.Board3D.BoardRenderer3D.PreviewCrate() ?? spr;
                    var img = UiFactory.Image("S" + i, brt, spr, Color.white);
                    img.raycastTarget = false;
                    img.preserveAspect = true;
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2((p.Dx(i) - (cols - 1) * 0.5f) * st, ((rows - 1) * 0.5f - p.Dy(i)) * st);
                    rt.sizeDelta = Vector2.one * st * 0.96f;
                    if (p.IsIce(i) && !p.IsCrate(i))
                    {
                        var isp = KatKat.Board3D.BoardRenderer3D.PreviewIce();
                        if (isp != null)
                        {
                            var cap = UiFactory.Image("Ice", rt, isp, Color.white);
                            cap.raycastTarget = false;
                            UiFactory.Stretch(cap.rectTransform);
                        }
                    }
                }
                x += w + gap;
            }
        }

        /// <summary>TickSatin içinden.</summary>
        private void TickBurst(float dt)
        {
            if (_satDizmeCg == null) return;
            if (_satWaveT > 0f)
            {
                _satWaveT -= dt;
                if (_satWaveT <= 0f) SetSatinPhase(_satBreak, true);
            }
            if (_satBoostCg == null && _bottomBar != null) _satBoostCg = CgOf(_bottomBar.gameObject);
            if (_satBoostCg != null) _satBoostCg.alpha = _dropOn && _satBurstOn && !_satBreak ? 0.55f : 1f;
            if (Mathf.Abs(_satMastShown - _satMastPts) > 0.001f)
            {
                _satMastShown = Mathf.MoveTowards(_satMastShown, _satMastPts, dt * 18f);
                UpdateMastBar();
            }
            for (int i = _satFloaters.Count - 1; i >= 0; i--)
            {
                var (t, age) = _satFloaters[i];
                age += dt;
                if (t == null || age >= 0.9f) { if (t != null) Destroy(t.gameObject); _satFloaters.RemoveAt(i); continue; }
                _satFloaters[i] = (t, age);
                var rt = t.rectTransform;
                rt.anchoredPosition += new Vector2(0f, dt * 70f);
                float a = age < 0.15f ? age / 0.15f : 1f - Mathf.Clamp01((age - 0.5f) / 0.4f);
                t.alpha = a;
                rt.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(Mathf.Clamp01(age / 0.3f) * Mathf.PI));
            }
            if (_satMarkers != null)
                for (int i = 0; i < _satMarkers.Length; i++)
                {
                    if (_satMarkerPop[i] >= 1f) continue;
                    _satMarkerPop[i] = Mathf.Min(1f, _satMarkerPop[i] + dt / 0.5f);
                    _satMarkers[i].rectTransform.localScale = Vector3.one * SatS * (1f + 0.45f * Mathf.Sin(_satMarkerPop[i] * Mathf.PI));
                }
            if (_satReinforce != null && _satReinforcePop < 1f)
            {
                _satReinforcePop = Mathf.Min(1f, _satReinforcePop + dt / 0.5f);
                _satReinforce.transform.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(_satReinforcePop * Mathf.PI));
            }
        }
    }
}
