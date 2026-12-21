using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Text = TMPro.TextMeshProUGUI;
using KatKat.Levels;
using StoneBurst.GlassAtlas.P0;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-21 Cam Atlas P0.1 (ChatGPT; kullanıcı "Evet uygula"): Renk Şeridi tepside, dolum taşlarının inişi, güvenli dönüş.
    /// <para>Şerit: tepsinin sağında (L01–06 ortada) büyük altın halkalı "şimdiki renk" taşı ve "×3" rozeti, ardından sıradaki dört renk
    /// soluk, en sağda kalan kutu sayısı. Bir kutu dolunca şimdiki taş büyüyüp söner, sıra sola kayar. Hücre üstü HUD yalnız konum
    /// hedeflerini sayar; şerit yalnız tepside.</para>
    /// <para>Güvenli dönüş: kalan birim ≤ kalan hamle olan son oynanabilir an saklanır (ilk an dahil, kazanılmış an asla). Kalan hamle
    /// kalan birimden azsa Duraklat'ta "Güvenli noktaya dön" çıkar; hamle bitince kayıp kartında Geri al yuvası bu düğme olur. Ücretsizdir,
    /// ekonomiye girmez; olağan Geri al da kalır.</para>
    /// </summary>
    public sealed partial class GlassStage
    {
        private GlassFeed.Outcome _lastFeed;
        private AtlasSupply.Result? _repairTip;
        private GlassState _safe;
        private bool _ribbonMissShown;

        private RectTransform _ribbon;
        private Image _ribbonRing, _ribbonNow;
        private readonly Image[] _ribbonNext = new Image[4];
        private Text _ribbonTitle, _ribbonLeft, _ribbonBadge, _ribbonDone;
        private int _ribbonSlotShown = -1;

        private bool RibbonOn => GlassFeed.Uses(_lv);

        private void EnsureRibbon()
        {
            if (_ribbon) return;
            var tray = _trayNormal.parent;
            _ribbon = UiFactory.Rect("Ribbon", tray);
            _ribbon.anchorMin = _ribbon.anchorMax = new Vector2(0f, 1f);
            _ribbon.pivot = new Vector2(0f, 1f);
            _ribbon.sizeDelta = new Vector2(560f, 170f);
            _ribbonTitle = GlassArt.Label("Title", _ribbon, Loc.T("sb.ribbon.title"), 28, GlassArt.A(GlassArt.Ivory, 0.8f), TextAnchor.MiddleLeft);
            Place(_ribbonTitle.rectTransform, 80f, 18f, 160f, 36f);
            _ribbonRing = GlassArt.Box("Ring", _ribbon, GlassArt.A(GlassArt.Gold, 0.95f), 62f, 7f);
            _ribbonRing.raycastTarget = false;
            Place(_ribbonRing.rectTransform, 70f, 100f, 124f, 124f);
            _ribbonNow = GlassArt.Pic("Now", _ribbon, null, Color.white);
            _ribbonNow.raycastTarget = false;
            Place(_ribbonNow.rectTransform, 70f, 100f, 100f, 100f);
            var badge = GlassArt.Box("Badge", _ribbon, GlassArt.DeepTeal, 22f);
            badge.raycastTarget = false;
            Place(badge.rectTransform, 118f, 146f, 62f, 40f);
            _ribbonBadge = GlassArt.Label("BadgeText", badge.transform, "×3", 26, GlassArt.Gold);
            UiFactory.Stretch(_ribbonBadge.rectTransform);
            for (int k = 0; k < _ribbonNext.Length; k++)
            {
                _ribbonNext[k] = GlassArt.Pic("Next" + k, _ribbon, null, Color.white);
                _ribbonNext[k].raycastTarget = false;
                Place(_ribbonNext[k].rectTransform, 176f + k * 72f, 104f, 62f, 62f);
            }
            _ribbonLeft = GlassArt.Label("Left", _ribbon, "", 52, GlassArt.Ivory);
            Place(_ribbonLeft.rectTransform, 500f, 100f, 110f, 70f);
            _ribbonDone = GlassArt.Label("Done", _ribbon, Loc.T("sb.ribbon.complete"), 40, GlassArt.Gold);
            Place(_ribbonDone.rectTransform, 280f, 100f, 520f, 80f);
        }

        /// <summary>Tepsi düzeni: şeritli bölümde talimat üst şeride, şerit alta; şeritsiz eski bölümde değişmez.</summary>
        private void LayoutRibbon()
        {
            if (!RibbonOn)
            {
                if (_ribbon) _ribbon.gameObject.SetActive(false);
                return;
            }
            EnsureRibbon();
            _ribbon.gameObject.SetActive(true);
            if (TrayOn)
            {
                _ribbon.anchoredPosition = new Vector2(418f, -112f);
                Place(_cueRight.rectTransform, 694f, 54f, 556f, 84f);
                _cueRight.enableAutoSizing = true; _cueRight.fontSizeMin = 22; _cueRight.fontSizeMax = 32;
            }
            else
            {
                _ribbon.anchoredPosition = new Vector2(224f, -112f);
                Place(_cue.rectTransform, 504f, 54f, 940f, 84f);
                _cue.enableAutoSizing = true; _cue.fontSizeMin = 24; _cue.fontSizeMax = 38;
            }
        }

        private void RefreshRibbon(bool animate)
        {
            if (!RibbonOn) { if (_ribbon) _ribbon.gameObject.SetActive(false); return; }
            LayoutRibbon();
            string rib = _lv.Ribbon;
            int slot = Mathf.Clamp(_st.Slot, 0, rib.Length);
            bool done = slot >= rib.Length;
            _ribbonDone.gameObject.SetActive(done);
            _ribbonRing.gameObject.SetActive(!done);
            _ribbonNow.gameObject.SetActive(!done);
            _ribbonBadge.transform.parent.gameObject.SetActive(!done);
            _ribbonLeft.gameObject.SetActive(!done);
            for (int k = 0; k < _ribbonNext.Length; k++)
            {
                int s = slot + 1 + k;
                bool on = !done && s < rib.Length;
                _ribbonNext[k].gameObject.SetActive(on);
                if (on)
                {
                    _ribbonNext[k].sprite = GlassArt.Stone(rib[s]);
                    _ribbonNext[k].color = Color.white;
                }
            }
            if (!done)
            {
                _ribbonNow.sprite = GlassArt.Stone(rib[slot]);
                _ribbonLeft.text = Loc.T("sb.hud.goal.value").Replace("{remaining}", (rib.Length - slot).ToString());
            }
            bool advanced = animate && _ribbonSlotShown >= 0 && slot > _ribbonSlotShown;
            _ribbonSlotShown = slot;
            if (!advanced) return;
            Sound?.Invoke("goal-tick", 0f, 0.9f);
            Pop(_ribbonNow.rectTransform, 1.25f, 0.22f);
            Pop(_ribbonRing.rectTransform, 1.18f, 0.22f);
            Pop(_ribbonLeft.rectTransform, 1.2f, 0.2f);
            var start = new Vector2[_ribbonNext.Length];
            for (int k = 0; k < _ribbonNext.Length; k++)
            {
                var rt = _ribbonNext[k].rectTransform;
                start[k] = rt.anchoredPosition;
                var from = start[k] + new Vector2(72f, 0f);
                var to = start[k];
                rt.anchoredPosition = from;
                T(0f, 0.2f, p => rt.anchoredPosition = Vector2.Lerp(from, to, GlassArt.EO(p)));
            }
        }

        /// <summary>Şerit simgesinin çevresi her zaman hafifçe atar; dikkat şimdiki renge çekilir.</summary>
        private void AmbientRibbon()
        {
            if (!_ribbonRing || !_ribbonRing.gameObject.activeInHierarchy) return;
            float k = 0.5f + 0.5f * Mathf.Sin(_now * 3f);
            _ribbonRing.color = GlassArt.A(GlassArt.Gold, 0.65f + 0.35f * k);
        }

        /// <summary>Dolum: yeni taşlar sütun başından süzülerek iner (satır sırasıyla 30 ms aralık), onarılan taş yerinde döner.</summary>
        private void AnimFeed(GlassFeed.Outcome feed, char want, Action done)
        {
            if (feed.RibbonCount > 0 && feed.RibbonCount < 3 && !_ribbonMissShown && want != '\0')
            {
                _ribbonMissShown = true;
                Tip("sb.hint.ribbonThree", 2.4f);
            }
            if (!feed.Fed || (feed.Supply.Fresh | feed.Supply.Changed) == 0) { done(); return; }
            ulong mask = feed.Supply.Fresh | feed.Supply.Changed;
            float last = 0f;
            for (int i = 0; i < N; i++)
            {
                if ((mask & (1UL << i)) == 0) continue;
                if (_sv[i] != null) { Kill(_sv[i].Rt); _sv[i] = null; }
                char c = _st.Board[i];
                if (c == '.') continue;
                var v = MakeStone(i, c, _st.Origin[i]);
                _sv[i] = v;
                SizeStone(i);
                var end = CellPos(i);
                bool fresh = (feed.Supply.Fresh & (1UL << i)) != 0;
                float delay = 0.03f * (GlassRules.Y(i) - 1) + 0.012f * (GlassRules.X(i) - 1);
                if (fresh)
                {
                    var start = end + new Vector2(0f, 0.9f * P);
                    v.Rt.anchoredPosition = start;
                    v.Body.localScale = Vector3.zero;
                    T(delay, 0.2f, p =>
                    {
                        v.Rt.anchoredPosition = Vector2.LerpUnclamped(start, end, GlassArt.EO(p));
                        float s = GlassArt.EO(Mathf.Clamp01(p * 1.4f));
                        v.Body.localScale = new Vector3(s, s, 1f);
                    }, () => Squash(v.Body, 0.94f));
                }
                else
                {
                    v.Body.localScale = Vector3.zero;
                    T(delay, 0.24f, p => { float s = GlassArt.EO(p); v.Body.localScale = new Vector3(s, s, 1f); v.Body.localRotation = Quaternion.Euler(0f, 0f, 180f * (1f - s)); });
                    Flash(end, GlassArt.Gold, 1.6f * P, 0.3f);
                }
                last = Mathf.Max(last, delay + 0.24f);
            }
            if (last > 0f) Sound?.Invoke("block-land", -4f, 0.5f);
            After(last, done);
        }

        private bool SafeAvailable => RibbonOn && _safe != null && !_over && GlassRules.Units(_st, _lv) > _st.MovesLeft;

        private void SafeReturn()
        {
            if (_safe == null) return;
            if (_anLossOpen) AnLoss("safe_return");
            _anLossOpen = false;
            if (_run != null) KatKat.Game.Telemetry.Board("aid_event", _run, ("aid", "safe_return"), ("stage", "used"), ("source", "free"), ("action_index", _run.ActionIndex));
            KillTweens();
            _undo.Push(_st);
            _st = _safe.Clone();
            _over = false; _busy = false; _targeting = false;
            HideToast();
            CloseCard();
            Rebuild();
            RefreshRibbon(false);
            Sound?.Invoke("ui-button", -2f, 0.8f);
        }
    }
}
