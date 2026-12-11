using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using KatKat.View;
using Text = TMPro.TextMeshProUGUI;

namespace KatKat.UI
{
    /// <summary>
    /// Master V2 A5 haritaya dönüş sunumu (07_REWARDS, 06_ANIMATION): yıldızlar mevcut düğüm koordinatına uçar, altın mevcut
    /// cüzdan rozetine sayılarak eklenir; sonraki yolun bulutu haritanın kendi açılış animasyonuyla kalkar. Sunum ödeme yapmaz
    /// (ödeme kazanımda kayda yazılmıştır). En fazla 2,5 sn, dokununca atlanır; azaltılmış harekette kısa fade.
    /// </summary>
    public sealed partial class MenuView
    {
        private RectTransform _swReward;

        public bool SwipeRewardPlaying => _swReward != null;

        public void PlaySwipeReward(int index, int stars, int starsBefore, int gold, bool firstWin, int walletAfter, bool reducedMotion, Action done)
        {
            if (_page == null) { done?.Invoke(); return; }
            if (_swReward != null) UiFactory.Kill(_swReward.gameObject);
            _swReward = UiFactory.Stretch(UiFactory.Rect("SwipeReward", _page));
            var hit = UiFactory.Image("Skip", _swReward, null, new Color(0f, 0f, 0f, 0f));
            UiFactory.Stretch(hit.rectTransform);
            hit.raycastTarget = true;
            bool skipped = false;
            var btn = hit.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => skipped = true);
            StartCoroutine(SwipeRewardRoutine(index, stars, starsBefore, gold, walletAfter, reducedMotion, () => skipped, done));
        }

        private Vector2 SwRoot(Vector3 world)
        {
            var l = (Vector2)_swReward.InverseTransformPoint(world);
            return l;
        }

        private Vector3 NodeWorld(int index)
        {
            if (_map != null && _map.Nodes != null && _map.Nodes.TryGetValue(index, out var go) && go != null)
            {
                var holder = (RectTransform)go.transform;
                foreach (RectTransform ch in holder)
                    if (ch.name.StartsWith("Node") || ch.name.StartsWith("Btn") || ch.name.StartsWith("Level")) return ch.TransformPoint(ch.rect.center);
                if (holder.childCount > 0) { var c = (RectTransform)holder.GetChild(holder.childCount - 1); return c.TransformPoint(c.rect.center); }
            }
            if (_map != null && _map.LayerNodes != null) { var p = NodePos(index); return _map.LayerNodes.TransformPoint(new Vector3(p.x, p.y, 0f)); }
            return _page.TransformPoint(_page.rect.center);
        }

        private IEnumerator SwipeRewardRoutine(int index, int stars, int starsBefore, int gold, int walletAfter, bool reduced, Func<bool> skip, Action done)
        {
            var size = _swReward.rect.size;
            var center = Vector2.zero;
            // Hedef: haritanın kendi SB Gold kapsülü (üst çubuk); sayaç ödeme öncesinden sonrasına sayar. Kapsül yoksa sağ üstte
            // geçici rozet.
            int from = Mathf.Max(0, walletAfter - gold);
            _ingotLabels.RemoveAll(l => l == null);
            Text label = null;
            for (int i = _ingotLabels.Count - 1; i >= 0 && label == null; i--) if (_ingotLabels[i].gameObject.activeInHierarchy) label = _ingotLabels[i];
            RectTransform walletIcon;
            if (label != null)
            {
                var cap = label.transform.parent as RectTransform;
                var icT = cap != null ? cap.Find("Ingot") as RectTransform : null;
                walletIcon = icT != null ? icT : label.rectTransform;
            }
            else
            {
                var badge = UiFactory.Image("Wallet", _swReward, UiFactory.Art("ui/pill", "pill") ?? UiArt.Circle, new Color(0.18f, 0.1f, 0.3f, 0.85f));
                badge.raycastTarget = false;
                var br = badge.rectTransform;
                br.anchorMin = br.anchorMax = new Vector2(1f, 1f); br.pivot = new Vector2(1f, 1f);
                br.sizeDelta = new Vector2(260f, 84f); br.anchoredPosition = new Vector2(-28f, -200f);
                var ic = UiFactory.Image("Ingot", br, ShopArt("ingot"), Color.white);
                ic.preserveAspect = true; ic.raycastTarget = false;
                var ir = ic.rectTransform; ir.anchorMin = ir.anchorMax = new Vector2(0f, 0.5f); ir.sizeDelta = new Vector2(70f, 70f); ir.anchoredPosition = new Vector2(48f, 0f);
                label = UiFactory.Text("Amount", br, "", 44, Color.white, TextAnchor.MiddleRight);
                var tr = label.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(90f, 0f); tr.offsetMax = new Vector2(-22f, 0f);
                walletIcon = ir;
            }
            var tx = label;
            tx.text = from.ToString();
            var group = _swReward.gameObject.AddComponent<CanvasGroup>();

            float t0 = Time.unscaledTime;
            float Elapsed() => Time.unscaledTime - t0;
            bool Over() => skip() || Elapsed() > 2.5f;
            yield return null; // harita düğümleri bu karede kurulur

            var node = SwRoot(NodeWorld(index));
            var wallet = SwRoot(walletIcon.TransformPoint(walletIcon.rect.center));

            if (reduced)
            {
                tx.text = walletAfter.ToString();
                for (float t = 0; t < 0.6f && !skip(); t += Time.unscaledDeltaTime) yield return null;
            }
            else
            {
                // 1) Yıldızlar: kazanılan yıldızlar ekran ortasından düğüme kavisle (150 ms aralık, 650 ms uçuş), düğümde nabız.
                int n = Mathf.Clamp(stars, 1, 3);
                var starSprite = PremiumArt.V4("icons/star") ?? ProceduralArt.StarSprite;
                for (int i = 0; i < n && !Over(); i++)
                {
                    var s = UiFactory.Image("Star", _swReward, starSprite, i < starsBefore ? new Color(1f, 1f, 1f, 0.55f) : Color.white);
                    s.raycastTarget = false; s.preserveAspect = true;
                    var rt = s.rectTransform; rt.sizeDelta = new Vector2(120f, 120f);
                    StartCoroutine(SwFly(rt, center + new Vector2((i - 1) * 140f, 0f), node, 0.65f, 0.15f * i, 260f, Over));
                }
                for (float t = 0; t < 0.15f * (n - 1) + 0.7f && !Over(); t += Time.unscaledDeltaTime) yield return null;
                // 2) Altın: düğümden cüzdana en çok 8 görsel külçe; sayaç birim birim (kalan toplu).
                if (gold > 0 && !Over())
                {
                    int coins = Mathf.Min(8, Mathf.Max(1, gold / 10));
                    for (int i = 0; i < coins; i++)
                    {
                        var c = UiFactory.Image("Coin", _swReward, ShopArt("ingot"), Color.white);
                        c.raycastTarget = false; c.preserveAspect = true;
                        c.rectTransform.sizeDelta = new Vector2(64f, 64f);
                        StartCoroutine(SwFly(c.rectTransform, node, wallet, 0.55f, 0.06f * i, 180f, Over));
                    }
                    float dur = 0.06f * (coins - 1) + 0.55f;
                    for (float t = 0; t < dur && !Over(); t += Time.unscaledDeltaTime)
                    {
                        tx.text = Mathf.RoundToInt(Mathf.Lerp(from, walletAfter, Mathf.Clamp01((t - 0.45f) / Mathf.Max(0.1f, dur - 0.45f)))).ToString();
                        yield return null;
                    }
                }
            }
            if (tx) tx.text = walletAfter.ToString();
            for (float t = 0; t < 0.35f && !skip(); t += Time.unscaledDeltaTime) yield return null;
            for (float t = 0; t < 0.2f; t += Time.unscaledDeltaTime) { if (group) group.alpha = 1f - t / 0.2f; yield return null; }
            if (tx) tx.text = walletAfter.ToString();
            if (_swReward != null) UiFactory.Kill(_swReward.gameObject);
            _swReward = null;
            done?.Invoke();
        }

        private IEnumerator SwFly(RectTransform rt, Vector2 from, Vector2 to, float dur, float delay, float arc, Func<bool> stop)
        {
            rt.anchoredPosition = from;
            rt.localScale = Vector3.zero;
            for (float t = 0; t < delay && !stop(); t += Time.unscaledDeltaTime) yield return null;
            var ctrl = (from + to) * 0.5f + new Vector2(0f, arc);
            for (float t = 0; t < dur && !stop(); t += Time.unscaledDeltaTime)
            {
                if (!rt) yield break;
                float u = t / dur, e = 1f - (1f - u) * (1f - u);
                var a = Vector2.Lerp(from, ctrl, e); var b = Vector2.Lerp(ctrl, to, e);
                rt.anchoredPosition = Vector2.Lerp(a, b, e);
                rt.localScale = Vector3.one * (u < 0.2f ? u / 0.2f : Mathf.Lerp(1f, 0.6f, (u - 0.2f) / 0.8f));
                yield return null;
            }
            if (rt) UiFactory.Kill(rt.gameObject);
        }
    }
}
