using System.Collections;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Güçlendiriciler (D4; kullanıcı 2026-12-13: "bunların bir işlevi yok, işlevsel yapalım"). Yuvaya dokun → seçilir (parlar,
    /// yükselir, kısa yönerge); tahtada hedefe dokun → simge hedefe uçar, etki oynar. Hamle harcamaz; adet düşer.
    /// Tekrar dokunmak seçimi kaldırır. Swap: iki bitişik taşa sırayla dokun ya da kaydır.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private RectTransform[] _bstTile, _bstIcon;
        private TMPro.TMP_Text[] _bstCount;
        private SwBooster _armed = SwBooster.None;
        private SwPos? _swapFirst;
        private Image _armGlow, _swapMark;
        private TMPro.TMP_Text _armText;
        private Coroutine _armRoutine;

        private static readonly string[] BoosterHelp =
        {
            "Kırmak için bir hücreye dokun",
            "Bombayı bırakmak için bir taşa dokun",
            "Bir renk seç: o renkteki bütün taşlar kırılır",
            "Yer değiştirecek iki taşı seç",
        };

        private void BoosterReset()
        {
            int n = SwipeLayout.BoosterSlots;
            _bstTile = new RectTransform[n]; _bstIcon = new RectTransform[n]; _bstCount = new TMPro.TMP_Text[n];
            _armed = SwBooster.None; _swapFirst = null; _armGlow = null; _swapMark = null; _armText = null; _armRoutine = null;
        }

        private int BoosterLeft(int i) => _data.Boosters != null && i < _data.Boosters.Length ? _data.Boosters[i] : 0;

        private void BoosterPressed(int i)
        {
            if (E == null || _busy || E.Result != SwResult.Playing || _pause != null || _goalCard != null) return;
            ClearHint();
            if (_armed == (SwBooster)i) { Disarm(); return; }
            if (BoosterLeft(i) <= 0) { if (_bstTile[i]) Go(ShakeX(_bstTile[i])); HapticLevel(2); return; }
            Disarm();
            _armed = (SwBooster)i;
            var tile = _bstTile[i];
            if (tile == null) return;
            var glow = UiFactory.Image("BoosterGlow", _root, UiArt.Circle, new Color(1f, 0.9f, 0.45f, 0.6f));
            glow.raycastTarget = false;
            glow.rectTransform.SetSiblingIndex(tile.GetSiblingIndex());
            var tp = tile.anchoredPosition;
            Place(glow.rectTransform, tp.x, tp.y, tile.rect.width * 1.45f, tile.rect.width * 1.45f);
            _armGlow = glow;
            var txt = UiFactory.Title("BoosterHelp", _root, BoosterHelp[i], Mathf.RoundToInt(Layout.Cell * 0.32f), Color.white, new Color(0.25f, 0.1f, 0.4f));
            txt.alignment = TMPro.TextAlignmentOptions.Center; txt.raycastTarget = false;
            Place(txt.rectTransform, Layout.Column.CenterX, tp.y + tile.rect.height * 0.85f, Layout.Column.W * 0.95f, Layout.Cell * 0.6f);
            _armText = txt;
            _armRoutine = StartCoroutine(ArmPulse(i));
        }

        private IEnumerator ArmPulse(int i)
        {
            var tile = _bstTile[i]; var icon = _bstIcon[i];
            for (float t = 0f; _armed == (SwBooster)i; t += Time.deltaTime)
            {
                float k = Mathf.Sin(t * 6f);
                if (tile) tile.localScale = Vector3.one * (1.12f + 0.04f * k);
                if (icon && icon != tile) icon.localRotation = Quaternion.Euler(0, 0, 10f * k);
                if (_armGlow) _armGlow.color = new Color(1f, 0.9f, 0.45f, 0.45f + 0.25f * k);
                if (_swapMark) _swapMark.rectTransform.localScale = Vector3.one * (1.05f + 0.06f * k);
                yield return null;
            }
        }

        private void Disarm()
        {
            if (_armed != SwBooster.None)
            {
                int i = (int)_armed;
                if (_bstTile[i]) _bstTile[i].localScale = Vector3.one;
                if (_bstIcon[i]) { _bstIcon[i].localScale = Vector3.one; _bstIcon[i].localRotation = Quaternion.identity; }
            }
            _armed = SwBooster.None;
            if (_armRoutine != null) StopCoroutine(_armRoutine);
            _armRoutine = null;
            if (_armGlow) UiFactory.Kill(_armGlow.gameObject);
            if (_armText) UiFactory.Kill(_armText.gameObject);
            SwapUnmark();
        }

        private void SwapPick(SwPos p)
        {
            if (!E.InBounds(p) || !E.At(p).HasStone || !E.At(p).Movable) { HapticLevel(2); return; }
            SwapUnmark();
            _swapFirst = p;
            var at = RootPos(p.R, p.C);
            _swapMark = UiFactory.Image("SwapMark", _fx, UiArt.Ring, new Color(0.45f, 0.95f, 1f, 1f));
            _swapMark.raycastTarget = false;
            Place(_swapMark.rectTransform, at.x, at.y, Layout.Cell * 1.1f, Layout.Cell * 1.1f);
        }

        private void SwapUnmark()
        {
            _swapFirst = null;
            if (_swapMark) UiFactory.Kill(_swapMark.gameObject);
            _swapMark = null;
        }

        private IEnumerator ShakeX(RectTransform rt)
        {
            var p0 = rt.anchoredPosition;
            yield return Tween(0.25f, t => { if (rt) rt.anchoredPosition = p0 + new Vector2(Mathf.Sin(t * 50f) * 8f * (1f - t), 0f); });
            if (rt) rt.anchoredPosition = p0;
        }

        /// <summary>Güçlendirici turu: geçersizse titreşim ve seçim sürer; geçerliyse simge hedefe uçar, adet düşer, tur oynar.</summary>
        private IEnumerator PlayBooster(SwBooster kind, SwPos a, SwPos b)
        {
            _busy = true;
            var t = E.UseBooster(kind, a, b);
            int i = (int)kind;
            if (!t.Valid)
            {
                HapticLevel(2);
                if (_views[a.R, a.C]) Go(ShakeX(_views[a.R, a.C]));
                if (kind == SwBooster.Swap) SwapUnmark();
                _busy = false; _idle = 0f;
                yield break;
            }
            _data.Boosters[i] = Mathf.Max(0, _data.Boosters[i] - 1);
            if (_bstCount[i]) _bstCount[i].text = _data.Boosters[i].ToString();
            var from = _bstTile[i] ? (Vector2)_fx.InverseTransformPoint(_bstTile[i].position) : RootPos(a.R, a.C);
            var iconSprite = kind == SwBooster.Hammer ? DevSprite("icon_hammer") : kind == SwBooster.Bomb ? A3("bomb") : kind == SwBooster.Prism ? A3("prism") : null;
            Disarm();
            Sfx?.Invoke("ui-tap");
            if (kind == SwBooster.Swap)
            {
                var va = _views[a.R, a.C]; var vb = _views[b.R, b.C];
                Vector2 pa = Local(a.R, a.C), pb = Local(b.R, b.C);
                Sfx?.Invoke("stone-swap");
                // Swap: iki taş havalanır, birbirinin üstünden kavisle geçer.
                yield return Tween(0.3f, x =>
                {
                    float k = EaseOut(x), lift = Mathf.Sin(x * Mathf.PI) * Layout.Cell * 0.35f;
                    var n = new Vector2(-(pb - pa).y, (pb - pa).x).normalized;
                    if (va) { va.anchoredPosition = Vector2.Lerp(pa, pb, k) + n * lift; va.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(x * Mathf.PI)); }
                    if (vb) { vb.anchoredPosition = Vector2.Lerp(pb, pa, k) - n * lift; vb.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(x * Mathf.PI)); }
                });
                if (va) va.localScale = Vector3.one;
                if (vb) vb.localScale = Vector3.one;
                _views[a.R, a.C] = vb; _views[b.R, b.C] = va;
                (_shown[a.R, a.C], _shown[b.R, b.C]) = (_shown[b.R, b.C], _shown[a.R, a.C]);
            }
            else yield return BoosterStrike(kind, iconSprite, from, RootPos(a.R, a.C));
            yield return PlayTurn(t);
        }

        /// <summary>Simge yuvadan hedefe kavisle uçar; çekiç savrulup vurur, bomba düşüp sekip parlar, prizma döner ve ışır.</summary>
        private IEnumerator BoosterStrike(SwBooster kind, Sprite sprite, Vector2 from, Vector2 to)
        {
            if (ReducedMotion || sprite == null) yield break;
            var img = UiFactory.Image("BoosterFly", _fx, sprite, Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            var rt = img.rectTransform;
            float s = Layout.Cell * 1.1f;
            Place(rt, from.x, from.y, s, s);
            var ctrl = new Vector2((from.x + to.x) * 0.5f, Mathf.Max(from.y, to.y) + Layout.Cell * 1.5f);
            var above = to + new Vector2(Layout.Cell * 0.35f, Layout.Cell * 0.45f);
            yield return Tween(0.38f, x =>
            {
                if (!rt) return;
                float k = x * x * (3f - 2f * x);
                rt.anchoredPosition = (1 - k) * (1 - k) * from + 2 * (1 - k) * k * ctrl + k * k * above;
                rt.localScale = Vector3.one * Mathf.Lerp(0.8f, 1.2f, k);
                if (kind == SwBooster.Prism) rt.localRotation = Quaternion.Euler(0, 0, 360f * k);
            });
            if (!rt) yield break;
            switch (kind)
            {
                case SwBooster.Hammer:
                    // Kaldır (geri), savur, vur.
                    yield return Tween(0.14f, x => { if (rt) rt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(0f, 35f, EaseOut(x))); });
                    yield return Tween(0.09f, x => { if (rt) { rt.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(35f, -55f, x * x)); rt.anchoredPosition = Vector2.Lerp(above, to + new Vector2(Layout.Cell * 0.25f, Layout.Cell * 0.15f), x); } });
                    Sfx?.Invoke("crate-break");
                    HapticLevel(2);
                    Go(RingFx(to, new Color(1f, 0.95f, 0.75f, 1f), Layout.Cell * 0.6f, 2.4f, 0.3f));
                    for (int k = 0; k < 8; k++) { float ang = k / 8f * Mathf.PI * 2f; Puff(to, new Color(1f, 0.92f, 0.6f, 0.95f), _stoneSize * 0.22f, 0.3f, new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Layout.Cell * 0.9f); }
                    if (!_shaking) Go(ShakeFx(Layout.Cell * 0.06f, 0.15f));
                    break;
                case SwBooster.Bomb:
                    yield return Tween(0.12f, x => { if (rt) { rt.anchoredPosition = Vector2.Lerp(above, to, x * x); rt.localScale = Vector3.one * Mathf.Lerp(1.2f, 0.9f, x); } });
                    yield return Tween(0.1f, x => { if (rt) rt.localScale = Vector3.one * (0.9f + 0.25f * Mathf.Sin(x * Mathf.PI * 3f)); });
                    break;
                case SwBooster.Prism:
                    Go(RingFx(to, new Color(0.8f, 0.7f, 1f, 1f), Layout.Cell * 0.6f, 3f, 0.35f));
                    yield return Tween(0.15f, x => { if (rt) { rt.anchoredPosition = Vector2.Lerp(above, to, x); rt.localRotation = Quaternion.Euler(0, 0, 360f * x); } });
                    break;
            }
            if (rt) Go(FadeKill(img, 0.18f));
        }

        /// <summary>PlayMode videosu: yuvaya dokun (seçim görünür), kısa bekle, hedefe uygula.</summary>
        public IEnumerator BoosterForTest(SwBooster kind, SwPos a, SwPos b)
        {
            BoosterPressed((int)kind);
            for (float t = 0f; t < 0.7f; t += Time.deltaTime) yield return null;
            if (kind == SwBooster.Swap) { SwapPick(a); for (float t = 0f; t < 0.4f; t += Time.deltaTime) yield return null; }
            yield return PlayBooster(kind, a, b);
            while (_anims > 0 || _flights > 0) yield return null;
        }
    }
}
