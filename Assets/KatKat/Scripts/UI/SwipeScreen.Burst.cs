using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Kasa parçalanması (2026-12-12, kullanıcı: "kasa kırılma efekti yok, kasa parçalanmıyor"). Son vuruşta kasanın kendi
    /// görseli dört parçaya bölünür ve yay çizerek saçılır; parlama, toz ve hafif sarsıntı. Hedefe kasa değil hedef simgesi uçar.
    /// Paketin kırılma dizileri gelince parçalar dizinin üstüne eklenir.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private static readonly Dictionary<Sprite, Sprite[]> BurstQuarters = new Dictionary<Sprite, Sprite[]>();
        private bool _shaking;
        private static readonly Dictionary<string, Sprite> FxSprites = new Dictionary<string, Sprite>();

        /// <summary>FIX16 ortak efekt görseli (Resources/SwipeDraft/fx; yalnız geliştirme sürümü).</summary>
        private static Sprite FxSprite(string path)
        {
            if (!SwipeArt.TemporaryAllowed) return null;
            if (FxSprites.TryGetValue(path, out var s)) return s;
            s = Resources.Load<Sprite>("SwipeDraft/fx/" + path);
            if (s == null)
            {
                var tex = Resources.Load<Texture2D>("SwipeDraft/fx/" + path);
                if (tex != null) s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            if (s != null) SwipeArt.MarkDraft();
            return FxSprites[path] = s;
        }

        /// <summary>Kafes bloğunun yönü: dikey 1×2 → "cage/vertical/", yatay 2×1 → "cage/horizontal/", kare → null.</summary>
        private static string CageOrient(RectTransform rt)
        {
            var sz = rt.sizeDelta;
            if (sz.y > sz.x * 1.3f) return "cage/vertical/";
            if (sz.x > sz.y * 1.3f) return "cage/horizontal/";
            return null;
        }

        private static string FxKind(char m) => m == 's' ? "sand" : m == 'l' ? "lava" : "water";

        /// <summary>Tek seferlik kare dizisi (prefix + 00..n-1).</summary>
        private IEnumerator FxSeq(Transform parent, string prefix, int n, float frame, Vector2 at, float size)
        {
            var first = FxSprite(prefix + "00");
            if (first == null || parent == null) yield break;
            var img = UiFactory.Image(prefix, parent, first, Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, at.x, at.y, size, size);
            yield return Tween(n * frame, t => { if (img) img.sprite = FxSprite(prefix + Mathf.Min(n - 1, (int)(t * n)).ToString("00")); });
            if (img) UiFactory.Kill(img.gameObject);
        }

        private IEnumerator FxSeqOne(Sprite s, Vector2 at, float size, float dur)
        {
            if (_fx == null) yield break;
            var img = UiFactory.Image("Trail", _fx, s, Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, at.x, at.y, size, size);
            yield return Tween(dur, t => { if (img) img.color = new Color(1, 1, 1, 1f - t); });
            if (img) UiFactory.Kill(img.gameObject);
        }

        private static Sprite[] Quarters(Sprite s)
        {
            if (s == null) return null;
            if (BurstQuarters.TryGetValue(s, out var q)) return q;
            q = new Sprite[4];
            try
            {
                var r = s.textureRect;
                float hw = r.width * 0.5f, hh = r.height * 0.5f;
                for (int i = 0; i < 4; i++)
                    q[i] = Sprite.Create(s.texture, new Rect(r.x + (i % 2) * hw, r.y + (i / 2) * hh, hw, hh), new Vector2(0.5f, 0.5f), s.pixelsPerUnit);
            }
            catch { q = null; }
            return BurstQuarters[s] = q;
        }

        /// <summary>Görünen en büyük katman (kasa gövdesi).</summary>
        private static Image MainLayer(RectTransform v)
        {
            Image best = null; float area = 0f;
            foreach (var img in v.GetComponentsInChildren<Image>())
            {
                if (img.sprite == null || !img.enabled || img.color.a < 0.3f) continue;
                var sz = img.rectTransform.rect.size;
                float a = sz.x * sz.y;
                if (a > area + 0.5f) { area = a; best = img; }
            }
            return best;
        }

        private void CrateBurst(RectTransform v, Vector2 origin, Vector2 dir, bool metal)
        {
            if (_fx == null || v == null) return;
            var main = MainLayer(v);
            var q = main != null ? Quarters(main.sprite) : null;
            float size = _crateSize;
            if (q != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (q[i] == null) continue;
                    var img = UiFactory.Image("CratePart", _fx, q[i], main.color);
                    img.raycastTarget = false;
                    var off = new Vector2((i % 2) - 0.5f, (i / 2) - 0.5f) * size * 0.5f;
                    Place(img.rectTransform, origin.x + off.x, origin.y + off.y, size * 0.56f, size * 0.56f);
                    var vel = (off.normalized * 1.0f + dir * 0.35f) * size * Random.Range(2.6f, 3.6f) + new Vector2(0f, size * 2.2f);
                    Go(PartFx(img, origin + off, vel * 0.75f, Random.Range(-300f, 300f), size * 0.6f, 0.95f));
                }
            }
            // FIX16 kırılma dizisi (6 kare × 55 ms) + ahşapta toz (4 × 75 ms), metalde kıvılcım.
            Go(FxSeq(_fx, metal ? "steel/break_" : "wood/break_", 6, 0.055f, origin, size * 1.4f));
            if (!metal) Go(FxSeq(_fx, "wood/dust_", 4, 0.075f, origin, size * 1.3f));
            else { var sp = FxSprite("steel/spark"); if (sp != null) Go(FxSeqOne(sp, origin, size * 1.2f, 0.12f)); }
            // Parlama halkası.
            var flash = UiFactory.Image("CrateFlash", _fx, UiArt.Circle, metal ? new Color(1f, 0.92f, 0.7f, 0.9f) : new Color(1f, 0.95f, 0.8f, 0.85f));
            flash.raycastTarget = false;
            Place(flash.rectTransform, origin.x, origin.y, size, size);
            Go(FlashFx(flash, 0.22f));
            // Toz bulutu.
            var dust = metal ? new Color(0.75f, 0.78f, 0.85f, 0.6f) : new Color(0.86f, 0.72f, 0.52f, 0.65f);
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f + Random.Range(-0.3f, 0.3f);
                Puff(origin + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * size * 0.2f, dust, size * Random.Range(0.45f, 0.7f), Random.Range(0.45f, 0.6f),
                    new Vector2(Mathf.Cos(a), Mathf.Sin(a) + 0.4f) * size * 0.6f);
            }
            if (!_shaking) Go(ShakeFx(size * 0.05f, 0.16f));
        }

        private IEnumerator PartFx(Image img, Vector2 from, Vector2 vel, float spin, float size, float dur)
        {
            var rt = img.rectTransform;
            var col = img.color;
            float g = size * 11f;
            yield return Tween(dur, t =>
            {
                if (!rt) return;
                float s = t * dur;
                rt.anchoredPosition = from + vel * s + new Vector2(0f, -0.5f * g * s * s);
                rt.localRotation = Quaternion.Euler(0, 0, spin * s);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.8f, t);
                img.color = new Color(col.r, col.g, col.b, col.a * (t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f));
            });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        private IEnumerator FlashFx(Image img, float dur)
        {
            var rt = img.rectTransform; var col = img.color;
            yield return Tween(dur, t =>
            {
                if (!rt) return;
                rt.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.7f, EaseOut(t));
                img.color = new Color(col.r, col.g, col.b, col.a * (1f - t));
            });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        private IEnumerator ShakeFx(float amp, float dur)
        {
            if (_root == null) yield break;
            _shaking = true;
            var rt = _root; var basePos = rt.anchoredPosition;
            yield return Tween(dur, t => { if (rt) rt.anchoredPosition = basePos + new Vector2(Mathf.Sin(t * 70f), Mathf.Cos(t * 55f)) * amp * (1f - t); });
            if (rt) rt.anchoredPosition = basePos;
            _shaking = false;
        }

        /// <summary>
        /// Kasa hedefe uçmaz (kullanıcı 2026-12-12: "görev alanına uçmayacak, kasa parçalanacak; görev alanında kasa şişecek inip
        /// normal haline gelecek"): parçalar dağılırken hedef simgesi şişer (1,45×), sayı düşer, simge yerine oturur.
        /// </summary>
        private IEnumerator FlyGoalIcon(int goal, Vector2 origin)
        {
            _flights++;
            try
            {
                yield return Wait(0.3f);
                var icon = goal < _goalIcons.Length ? _goalIcons[goal] : null;
                if (goal < _shownGoals.Length)
                {
                    _shownGoals[goal] = Mathf.Max(E.Goals[goal].Remaining, _shownGoals[goal] - 1);
                    SetGoalCount(goal, _shownGoals[goal], false);
                    Sfx?.Invoke("goal-collect");
                }
                if (icon == null || ReducedMotion) yield break;
                var at = (Vector2)_fx.InverseTransformPoint(icon.position);
                var glow = UiFactory.Image("GoalGlow", _fx, UiArt.Circle, new Color(1f, 0.92f, 0.55f, 0.7f));
                glow.raycastTarget = false;
                float gs = Mathf.Max(icon.rect.width, icon.rect.height) * 1.3f;
                Place(glow.rectTransform, at.x, at.y, gs, gs);
                Go(FadeKill(glow, 0.4f));
                var baseScale = Vector3.one; // eşzamanlı kırılışlarda birikmesin
                yield return Tween(0.16f, t => { if (icon) icon.localScale = baseScale * Mathf.Lerp(1f, 1.45f, EaseOut(t)); });
                yield return Tween(0.24f, t => { if (icon) icon.localScale = baseScale * Mathf.Lerp(1.45f, 1f, t * t * (3f - 2f * t)); });
                if (icon) icon.localScale = baseScale;
            }
            finally { _flights--; }
        }
    }
}
