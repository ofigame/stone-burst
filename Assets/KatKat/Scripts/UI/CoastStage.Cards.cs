using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>Kıyı Hazineleri kartları: zafer (aile + yıldızlar), kayıp (yeniden dene), duraklatma.</summary>
    public sealed partial class CoastStage
    {
        private RectTransform _openSheet;
        private Action _continueForTest;

        public void ContinueForTest() => _continueForTest?.Invoke();
        public void OpenPauseForTest() => OpenPause();
        public void LoseForTest() { _over = true; LoseCard(); }
        public void WinForTest() { _over = true; WinCard(3); }

        private RectTransform Card(float cy, float h, out RectTransform stage)
        {
            CloseCard();
            var sheet = UiFactory.Stretch(UiFactory.Rect("Card", _sheet));
            _openSheet = sheet;
            var scrim = UiFactory.Image("Scrim", sheet, null, GlassArt.Hex(0x0B3544, 0f));
            UiFactory.Stretch(scrim.rectTransform);
            scrim.raycastTarget = true;
            T(0f, 0.25f, p => scrim.color = GlassArt.Hex(0x0B3544, 0.5f * p));
            var safe = UiFactory.Stretch(UiFactory.Rect("Safe", sheet));
            safe.gameObject.AddComponent<SafeAreaFitter>();
            stage = UiFactory.Rect("Stage", safe);
            stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
            stage.pivot = new Vector2(0.5f, 0.5f);
            stage.sizeDelta = new Vector2(DW, DH);
            stage.localScale = _col.localScale;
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

        private void WinCard(int stars)
        {
            float cy = DH * 0.47f;
            Card(cy, 1180f, out var stage);
            float top = cy - 590f;
            CardTitle(stage, top + 110f, Loc.T("coast.win.title", "Harika!"));
            var sub = GlassArt.Label("Sub", stage, Loc.F("coast.title", _lv.Number, _lv.Name), 40, GlassArt.Hex(0x426578));
            sub.fontStyle = FontStyles.Normal;
            Put(sub.rectTransform, 540f, top + 180f, 760f, 56f);
            // Aile: anne ve kurtarılan yavrular.
            var mom = Pic("Mom", stage, "HUD/Mother", 540f, top + 600f, 380f, 377f);
            var momRt = mom.rectTransform;
            float t0 = _now;
            T(0f, 30f, p => { if (momRt) momRt.anchoredPosition = new Vector2(540f, -(top + 600f) + Mathf.Sin((_now - t0) * 1.6f) * 6f); }, null, "card");
            int pups = Mathf.Max(1, _lv.Pups.Length);
            for (int k = 0; k < pups; k++)
            {
                float x = 540f + (k - (pups - 1) / 2f) * 230f + (pups == 1 ? 170f : 0f);
                var pup = Pic("Pup" + k, stage, "HUD/Pup", x, top + 800f, 200f, 200f);
                var prt = pup.rectTransform;
                float ph = k * 0.7f;
                T(0f, 30f, p => { if (prt) prt.anchoredPosition = new Vector2(x, -(top + 800f) + Mathf.Sin((_now - t0) * 2.1f + ph) * 8f); }, null, "card");
            }
            float[] sx = { 330f, 540f, 750f };
            float[] sy = { top + 330f, top + 300f, top + 330f };
            for (int k = 0; k < 3; k++)
            {
                bool on = k < stars;
                var star = Pic("Star" + k, stage, on ? "HUD/Star_Full" : "HUD/Star_Empty", sx[k], sy[k], k == 1 ? 180f : 150f, k == 1 ? 180f : 150f);
                var srt = star.rectTransform;
                srt.localScale = Vector3.zero;
                int kk = k;
                T(0.35f + k * 0.18f, 0.34f, p =>
                {
                    float s = Mathf.LerpUnclamped(0f, 1f, GlassArt.EP(p));
                    srt.localScale = new Vector3(s, s, 1f);
                }, () => { if (on) { Sound?.Invoke("star-gain", kk * 2f, 0.9f); for (int n = 0; n < 4; n++) Sparkle(new Vector2(sx[kk] + (R01() - 0.5f) * 160f, -sy[kk] + (R01() - 0.5f) * 120f), 70f, n * 0.05f); } });
            }
            bool hasNext = _index < Levels.Count;
            Action next = () =>
            {
                CloseCard();
                if (hasNext) { _index++; _lv = Levels[_index - 1]; Load(); }
                else Exit?.Invoke();
            };
            _continueForTest = next;
            CardButton(stage, top + 1000f, hasNext ? Loc.T("coast.next", "Sonraki bölüm") : Loc.T("tide.win.continue", "Devam et"), true, next);
            CardButton(stage, top + 1120f, Loc.T("tide.home", "Ana sayfa"), false, () => { CloseCard(); Exit?.Invoke(); });
        }

        private void LoseCard()
        {
            float cy = DH * 0.46f;
            Card(cy, 980f, out var stage);
            float top = cy - 490f;
            CardTitle(stage, top + 110f, Loc.T("coast.lose.title", "Hamleler bitti"));
            // Kalan görevler.
            int n = 0;
            foreach (var g in _lv.Goals) if (_st.GoalLeft(g.Kind) > 0) n++;
            int k = 0;
            foreach (var g in _lv.Goals)
            {
                int left = _st.GoalLeft(g.Kind);
                if (left <= 0) continue;
                float x = 540f + (k++ - (n - 1) / 2f) * 200f;
                Pic("G" + k, stage, GoalArt(g.Kind), x, top + 300f, 130f, 130f);
                var t = GlassArt.Label("N", stage, left.ToString(), 50, GlassArt.Hex(0x0F4655));
                Put(t.rectTransform, x, top + 400f, 160f, 60f);
            }
            var pup = Pic("Pup", stage, "HUD/Pup", 540f, top + 560f, 200f, 200f);
            var prt = pup.rectTransform;
            float t0 = _now;
            T(0f, 30f, p => { if (prt) prt.anchoredPosition = new Vector2(540f, -(top + 560f) + Mathf.Sin((_now - t0) * 2f) * 10f); }, null, "card");
            Action retry = () => { CloseCard(); Restart(); };
            _continueForTest = retry;
            CardButton(stage, top + 760f, Loc.T("tide.retry", "Tekrar dene"), true, retry);
            CardButton(stage, top + 900f, Loc.T("tide.home", "Ana sayfa"), false, () => { CloseCard(); Exit?.Invoke(); });
        }

        private void OpenPause()
        {
            if (_openSheet != null || _over || _busy) return;
            float cy = DH * 0.46f;
            Card(cy, 760f, out var stage);
            float top = cy - 380f;
            CardTitle(stage, top + 100f, Loc.T("glass.paused", "Duraklatıldı"), 64);
            var sub = GlassArt.Label("Sub", stage, Loc.F("coast.title", _lv.Number, _lv.Name), 40, GlassArt.Hex(0x426578));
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
