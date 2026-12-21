using System;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>Home Tide kartları (maket 06 "Aile kavuştu!", 07 "Bir akıntı daha!") ve duraklatma.</summary>
    public sealed partial class TideStage
    {
        private RectTransform _openSheet;
        private Action _continueForTest;

        private int EarnedStars()
        {
            int left = _lv.Moves - _st.Next;
            return 1 + (left >= 4 ? 1 : 0) + (left >= 8 ? 1 : 0);
        }

        private void Finish(TideResult res)
        {
            _over = true;
            RefreshRail(false);
            ShowAim();
            if (res.Win)
            {
                int stars = EarnedStars();
                Won?.Invoke(_lv.Id, stars);
                Sound?.Invoke("win-jingle", 0f, 1f);
                float wash = WashAway();
                After(wash + 0.15f, () => WinCard(stars));
            }
            else
            {
                Sound?.Invoke("lose-jingle", 0f, 0.9f);
                foreach (var p in _pups) if (!p.Gone) p.Looking = true;
                SetBanner("lose", Loc.T("tide.lose.title", "Bir akıntı daha!"));
                After(0.6f, LoseCard);
            }
        }

        /// <summary>Zafer: su yükselir, kalan taşları alıp götürür (maket 06 öncesi).</summary>
        private float WashAway()
        {
            var band = GlassArt.Box("Tide", _fx, GlassArt.Hex(0xBFF8FF, 0.0f), 0f);
            band.raycastTarget = false;
            var rt = band.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0f);
            float bottom = BT + H * P + 0.2f * P;
            rt.anchoredPosition = new Vector2(540f, -bottom);
            rt.sizeDelta = new Vector2(W * P + 20f, 0f);
            T(0f, 0.7f, p => { if (rt) { rt.sizeDelta = new Vector2(W * P + 20f, (H * P + 0.2f * P) * GlassArt.ES(p)); band.color = GlassArt.Hex(0xBFF8FF, 0.32f * Mathf.Sin(p * Mathf.PI)); } }, () => Kill(band));
            float last = 0f;
            for (int i = 0; i < N; i++)
            {
                if (_sv[i] == null) continue;
                int c = i;
                char k = _st.Board[i];
                float d = 0.08f + 0.6f * (TideRules.Y(i) + 0.5f) / H;
                last = Mathf.Max(last, d);
                After(d, () => { Shatter(c, k); Foam(CellPos(c), 1, 0.8f); });
            }
            Sound?.Invoke("water-splash", 0f, 1f);
            return Mathf.Max(0.45f, last + 0.3f);
        }

        public void LoseForTest() { _over = true; LoseCard(); }
        public void ContinueForTest() => _continueForTest?.Invoke();
        public void OpenPauseForTest() => OpenPause();

        private RectTransform Card(float cy, float h, out RectTransform stage)
        {
            CloseCard();
            var sheet = UiFactory.Stretch(UiFactory.Rect("Card", _sheet));
            _openSheet = sheet;
            var scrim = UiFactory.Image("Scrim", sheet, null, GlassArt.Hex(0x0B3544, 0f));
            UiFactory.Stretch(scrim.rectTransform);
            scrim.raycastTarget = true;
            T(0f, 0.25f, p => scrim.color = GlassArt.Hex(0x0B3544, 0.42f * p));
            var safe = UiFactory.Stretch(UiFactory.Rect("Safe", sheet));
            safe.gameObject.AddComponent<SafeAreaFitter>();
            stage = UiFactory.Rect("Stage", safe);
            stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
            stage.pivot = new Vector2(0.5f, 0.5f);
            stage.sizeDelta = new Vector2(1080f, Hc);
            var card = At("Card", stage, 540f, cy, 900f, h);
            var face = UiFactory.Image("Face", card, GlassArt.Sheet("Win_Sheet"), Color.white);
            face.type = Image.Type.Sliced; face.pixelsPerUnitMultiplier = 1f; face.raycastTarget = false;
            UiFactory.Stretch(face.rectTransform);
            var rim = GlassArt.Box("Gold", card, GlassArt.A(GlassArt.GoldDeep, 0.9f), 64f, 6f);
            rim.raycastTarget = false;
            UiFactory.Stretch(rim.rectTransform, 6f, 6f, 6f, 6f);
            var cg = stage.gameObject.AddComponent<CanvasGroup>();
            T(0f, 0.32f, p =>
            {
                cg.alpha = Mathf.Clamp01(p * 2f);
                float s = Mathf.LerpUnclamped(0.86f, 1f, GlassArt.EP(p));
                card.localScale = new Vector3(s, s, 1f);
            });
            return card;
        }

        private RectTransform CardButton(RectTransform stage, float cy, string label, bool primary, Action click)
        {
            var root = At("Btn", stage, 540f, cy, primary ? 620f : 420f, primary ? 140f : 110f);
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var vis = Mid(UiFactory.Rect("Visual", root), 0f, 0f, primary ? 600f : 400f, primary ? 124f : 92f);
            if (primary)
            {
                var f = UiFactory.Image("Face", vis, GlassArt.Sheet("Win_Continue"), Color.white);
                f.type = Image.Type.Sliced; f.pixelsPerUnitMultiplier = 1f; f.raycastTarget = false;
                UiFactory.Stretch(f.rectTransform);
                var g = GlassArt.Box("Gold", vis, GlassArt.A(GlassArt.GoldDeep, 0.95f), 62f, 5f);
                g.raycastTarget = false;
                UiFactory.Stretch(g.rectTransform, -3f, -3f, -3f, -3f);
                var l = GlassArt.Label("L", vis, label, 52, Color.white);
                UiFactory.Stretch(l.rectTransform, 0f, 0f, -4f, 4f);
            }
            else
            {
                UiFactory.Stretch(GlassArt.Box("Face", vis, GlassArt.Hex(0xFBF6EA), 46f).rectTransform);
                UiFactory.Stretch(GlassArt.Box("Edge", vis, GlassArt.Hex(0xC9BFA6), 46f, 3f).rectTransform);
                var l = GlassArt.Label("L", vis, label, 38, GlassArt.Hex(0x0F4655));
                UiFactory.Stretch(l.rectTransform);
            }
            foreach (var img in vis.GetComponentsInChildren<Graphic>()) img.raycastTarget = false;
            var press = root.gameObject.AddComponent<GlassPress>();
            press.Target = vis;
            press.Click = () => { Sound?.Invoke("ui-button", 0f, 1f); Haptic?.Invoke(0); click(); };
            return root;
        }

        private Text CardTitle(RectTransform stage, float cy, string text, int size = 74)
        {
            var t = GlassArt.Label("Title", stage, text, size, GlassArt.Hex(0x0F4655));
            Put(t.rectTransform, 540f, cy, 820f, 100f);
            t.enableAutoSizing = true; t.fontSizeMin = 44; t.fontSizeMax = size;
            return t;
        }

        /// <summary>Maket 06: başlık, üç yıldız, kıyı penceresinde kucaklaşan aile, "Devam et".</summary>
        private void WinCard(int stars)
        {
            float cy = Hc * 0.47f;
            var card = Card(cy, 1340f, out var stage);
            float top = cy - 670f;
            CardTitle(stage, top + 110f, Loc.T("tide.win.title", "Aile kavuştu!"));
            // Kıyı penceresi.
            var win = At("Window", stage, 540f, top + 640f, 800f, 760f);
            win.gameObject.AddComponent<RectMask2D>();
            var sky = GlassArt.Pic("Sky", win, S("World/Sky"), Color.white); sky.raycastTarget = false; sky.preserveAspect = false;
            Mid(sky.rectTransform, 0f, 180f, 1000f, 500f);
            var coast = GlassArt.Pic("Coast", win, S("World/Coast"), Color.white); coast.raycastTarget = false;
            Mid(coast.rectTransform, 0f, 60f, 1000f, 333f);
            var deep = GlassArt.Pic("Deep", win, S("World/Deep"), Color.white); deep.raycastTarget = false; deep.preserveAspect = false;
            Mid(deep.rectTransform, 0f, -330f, 1000f, 700f);
            var surf = GlassArt.Pic("Surface", win, S("World/Surface"), Color.white); surf.raycastTarget = false;
            Mid(surf.rectTransform, 0f, -40f, 1000f, 333f);
            var fam = GlassArt.Pic("Family", win, S("Otters/Family"), Color.white); fam.raycastTarget = false;
            Mid(fam.rectTransform, 0f, -110f, 720f, 594f);
            var famRt = fam.rectTransform;
            float t0 = _now;
            T(0f, 30f, p => { if (famRt) famRt.anchoredPosition = new Vector2(0f, -110f + Mathf.Sin((_now - t0) * 1.6f) * 6f); }, null, "card");
            var frame = GlassArt.Box("Frame", win, GlassArt.A(Color.white, 0.9f), 40f, 6f);
            frame.raycastTarget = false;
            UiFactory.Stretch(frame.rectTransform);
            // Yıldızlar pencerenin üstünde, haleli.
            float[] sx = { 330f, 540f, 750f };
            float[] sy = { top + 300f, top + 270f, top + 300f };
            for (int k = 0; k < 3; k++)
            {
                bool on = k < stars;
                var halo = Pic("Halo" + k, stage, GlassArt.Sheet("Win_Halo"), sx[k], sy[k], 300f, 300f, GlassArt.A(Color.white, 0f));
                var star = Pic("Star" + k, stage, GlassArt.Sheet(on ? "Star_Filled" : "Star_Empty"), sx[k], sy[k], k == 1 ? 190f : 160f, k == 1 ? 190f : 160f);
                var srt = star.rectTransform;
                srt.localScale = Vector3.zero;
                int kk = k;
                T(0.35f + k * 0.18f, 0.34f, p =>
                {
                    float s = Mathf.LerpUnclamped(0f, 1f, GlassArt.EP(p));
                    srt.localScale = new Vector3(s, s, 1f);
                    if (on) halo.color = GlassArt.A(Color.white, 0.8f * p);
                }, () => { if (on) { Sound?.Invoke("star-gain", kk * 2f, 0.9f); for (int n = 0; n < 5; n++) Sparkle(new Vector2(sx[kk] + (R01() - 0.5f) * 160f, -sy[kk] + (R01() - 0.5f) * 120f)); } });
            }
            Action go = () => { CloseCard(); Exit?.Invoke(); };
            _continueForTest = go;
            CardButton(stage, top + 1190f, Loc.T("tide.win.continue", "Devam et"), true, go);
        }

        /// <summary>Maket 07: "Bir akıntı daha!", kabarcıkta el sallayan yavru, "Tekrar dene" ve "Ana sayfa".</summary>
        private void LoseCard()
        {
            float cy = Hc * 0.46f;
            Card(cy, 980f, out var stage);
            float top = cy - 490f;
            CardTitle(stage, top + 110f, Loc.T("tide.lose.title", "Bir akıntı daha!"));
            var pup = Pic("Pup", stage, S("Otters/PupReach"), 540f, top + 400f, 440f, 440f);
            var prt = pup.rectTransform;
            float t0 = _now;
            T(0f, 30f, p => { if (prt) prt.anchoredPosition = new Vector2(540f, -(top + 400f) + Mathf.Sin((_now - t0) * 2f) * 10f); }, null, "card");
            Action retry = () => { CloseCard(); Restart(); };
            _continueForTest = retry;
            CardButton(stage, top + 720f, Loc.T("tide.retry", "Tekrar dene"), true, retry);
            CardButton(stage, top + 870f, Loc.T("tide.home", "Ana sayfa"), false, () => { CloseCard(); Exit?.Invoke(); });
        }

        private void OpenPause()
        {
            if (_openSheet != null || _over || _busy) return;
            float cy = Hc * 0.46f;
            Card(cy, 760f, out var stage);
            float top = cy - 380f;
            CardTitle(stage, top + 100f, Loc.T("glass.paused", "Duraklatıldı"), 64);
            var sub = GlassArt.Label("Sub", stage, Title(_lv.Id), 40, GlassArt.Hex(0x426578));
            sub.fontStyle = FontStyles.Normal;
            Put(sub.rectTransform, 540f, top + 180f, 760f, 60f);
            CardButton(stage, top + 330f, Loc.T("tide.resume", "Devam et"), true, CloseCard);
            CardButton(stage, top + 480f, Loc.T("tide.restart", "Baştan başla"), false, () => { CloseCard(); Restart(); });
            CardButton(stage, top + 620f, Loc.T("tide.home", "Ana sayfa"), false, () => { CloseCard(); Exit?.Invoke(); });
        }

        private void CloseCard()
        {
            KillTweens("card");
            if (_openSheet != null) Kill(_openSheet.gameObject);
            _openSheet = null;
            _continueForTest = null;
        }
    }
}
