using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Özel taş efektleri (2026-12-12, kullanıcı: "büyük gruplarda özel nesne gelişi animasyonlu olsun; roket, bomba ve
    /// bütün özel güçler animasyonlu; yıldırım belirgin; roketin alevi izi olsun; çok hızlı olmasın"). Normal taş kırılışı
    /// ve düşüş hızlı kalır; özel taş zamanlaması SpK ile uzar (darbe sırası görselle eşli).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        // ---- büyük grup → özel taş -------------------------------------------------------------------------------------

        /// <summary>Doğan her özel taş için aynı renkli bitişik eşleşme kırılışları → doğum hücresi (yerel konum).</summary>
        private Dictionary<SwPos, Vector2> MergeTargets(SwWave w)
        {
            var map = new Dictionary<SwPos, Vector2>();
            if (w.Born.Count == 0 || ReducedMotion) return map;
            var matched = new Dictionary<SwPos, char>();
            foreach (var c in w.Clears) if (c.Fire < 0) matched[c.P] = c.Color;
            foreach (var b in w.Born)
            {
                var target = Local(b.P.R, b.P.C);
                var q = new Queue<SwPos>();
                q.Enqueue(b.P);
                var seen = new HashSet<SwPos> { b.P };
                while (q.Count > 0)
                {
                    var p = q.Dequeue();
                    if (p != b.P) map[p] = target;
                    foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    {
                        var n = new SwPos(p.R + dr, p.C + dc);
                        if (seen.Contains(n) || !matched.TryGetValue(n, out var col) || col != b.Color || map.ContainsKey(n)) continue;
                        seen.Add(n); q.Enqueue(n);
                    }
                }
            }
            return map;
        }

        /// <summary>Grup taşı doğum hücresine kayar (300 ms, hızlanarak), ışık izi bırakır; hedefse oradan hedefe uçar.</summary>
        private IEnumerator MergeFx(RectTransform v, SwClear c, Vector2 target)
        {
            if (v == null) yield break;
            var tileT = v.Find("Tile");
            if (tileT != null) { var ti = tileT.GetComponent<Image>(); tileT.SetParent(_fx, true); Go(FadeKill(ti, 0.12f)); }
            var from = v.anchoredPosition;
            v.SetAsLastSibling();
            float last = 0f;
            yield return Tween(0.3f, t =>
            {
                if (!v) return;
                float k = t * t;
                v.anchoredPosition = Vector2.Lerp(from, target, k);
                v.localScale = Vector3.one * Mathf.Lerp(1.05f, 0.55f, k);
                if (t - last > 0.06f && _fx != null)
                {
                    last = t;
                    var root = (Vector2)_fx.InverseTransformPoint(v.position);
                    Puff(root, new Color(1f, 0.95f, 0.7f, 0.75f), _stoneSize * 0.45f, 0.28f, Vector2.zero);
                }
            });
            if (!v) yield break;
            if (c.Goal >= 0 && c.Goal < _goalIcons.Length && _goalIcons[c.Goal] != null)
            {
                ToFx(v);
                yield return Fly(v, c.Goal, 0.5f);
                yield break;
            }
            yield return Tween(0.08f, t => { if (v) SetAlpha(v, 1f - t); });
            if (v) UiFactory.Kill(v.gameObject);
        }

        /// <summary>Özel taş doğuşu: beyaz parlama, genişleyen altın halka, 10 kıvılcım yıldız gibi saçılır.</summary>
        private void SpecialBornBurst(Vector2 at)
        {
            if (_fx == null) return;
            var flash = UiFactory.Image("BornFlash", _fx, UiArt.Circle, new Color(1f, 1f, 0.9f, 0.95f));
            flash.raycastTarget = false;
            Place(flash.rectTransform, at.x, at.y, _stoneSize * 1.2f, _stoneSize * 1.2f);
            Go(FlashFx(flash, 0.3f));
            Go(RingFx(at, new Color(1f, 0.85f, 0.35f, 0.95f), _stoneSize * 0.6f, 2.6f, 0.45f, 0.12f));
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * Mathf.PI * 2f;
                Puff(at, new Color(1f, 0.92f, 0.55f, 0.95f), _stoneSize * 0.22f, 0.45f, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * _stoneSize * 1.3f);
            }
        }

        /// <summary>Halka: çember sprite'ı ölçeklenir ve söner (kalınlık: iç boş halka yerine iki katman).</summary>
        private IEnumerator RingFx(Vector2 at, Color col, float size, float grow, float dur, float delay = 0f)
        {
            if (_fx == null) yield break;
            if (delay > 0f) yield return Wait(delay);
            var outer = UiFactory.Image("Ring", _fx, UiArt.Ring, col);
            var glow = UiFactory.Image("RingGlow", _fx, UiArt.Circle, new Color(col.r, col.g, col.b, col.a * 0.25f));
            outer.raycastTarget = glow.raycastTarget = false;
            Place(outer.rectTransform, at.x, at.y, size, size);
            Place(glow.rectTransform, at.x, at.y, size, size);
            var ro = outer.rectTransform; var rg = glow.rectTransform;
            yield return Tween(dur, t =>
            {
                if (!ro) return;
                float s = Mathf.Lerp(1f, grow, EaseOut(t));
                ro.localScale = Vector3.one * s;
                rg.localScale = Vector3.one * s * 0.92f;
                outer.color = new Color(col.r, col.g, col.b, col.a * (1f - t * t));
                glow.color = new Color(col.r, col.g, col.b, col.a * 0.25f * (1f - t));
            });
            if (ro) UiFactory.Kill(ro.gameObject);
            if (rg) UiFactory.Kill(rg.gameObject);
        }

        // ---- bomba --------------------------------------------------------------------------------------------------------

        // ---- yıldırım -----------------------------------------------------------------------------------------------------

        private IEnumerator OrbFx(Image orb)
        {
            var rt = orb.rectTransform;
            yield return Tween(SpK * 0.45f, t =>
            {
                if (!rt) return;
                float flick = 0.75f + 0.25f * Mathf.Sin(t * 70f);
                rt.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.4f, EaseOut(Mathf.Min(1f, t * 2f))) * flick;
                orb.color = new Color(0.6f, 0.85f, 1f, 0.9f * (1f - t));
            });
            if (rt) UiFactory.Kill(rt.gameObject);
        }

        private IEnumerator ScreenFlash(Color col, float dur, float delay)
        {
            if (_root == null) yield break;
            if (delay > 0f) yield return Wait(delay);
            var img = UiFactory.Image("ScreenFlash", _fx != null ? _fx : _root, null, col);
            img.raycastTarget = false;
            UiFactory.Stretch(img.rectTransform, -4000f, -4000f, -4000f, -4000f);
            yield return Tween(dur, t => { if (img) img.color = new Color(col.r, col.g, col.b, col.a * (1f - t)); });
            if (img) UiFactory.Kill(img.gameObject);
        }

        // ---- prizma ve girdap --------------------------------------------------------------------------------------------

        /// <summary>Prizma: gökkuşağı halkaları sırayla açılır, merkez döner ve parlar.</summary>
        private IEnumerator PrismBurst(Vector2 o)
        {
            for (int i = 0; i < 4; i++)
            {
                var col = Color.HSVToRGB(i * 0.22f % 1f, 0.55f, 1f);
                Go(RingFx(o, new Color(col.r, col.g, col.b, 1f), Layout.Cell * 0.7f, 4f, SpK * 0.35f));
                yield return Wait(SpK * 0.06f);
            }
        }

        /// <summary>Girdap: etrafında dönerek merkeze çekilen kıvılcımlar.</summary>
        private IEnumerator VortexSwirl(Vector2 o)
        {
            if (_fx == null || ReducedMotion) yield break;
            var dots = new List<(Image img, float a, float r)>();
            for (int i = 0; i < 12; i++)
            {
                var img = UiFactory.Image("Swirl", _fx, UiArt.Circle, new Color(0.75f, 0.55f, 1f, 0.9f));
                img.raycastTarget = false;
                Place(img.rectTransform, o.x, o.y, _stoneSize * 0.22f, _stoneSize * 0.22f);
                dots.Add((img, i / 12f * Mathf.PI * 2f, Layout.Cell * (1.6f + 0.4f * (i % 3))));
            }
            yield return Tween(SpK * 0.45f, t =>
            {
                foreach (var (img, a, r) in dots)
                {
                    if (!img) continue;
                    float ang = a + t * 7f, rad = r * (1f - t);
                    img.rectTransform.anchoredPosition = o + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                    img.color = new Color(0.75f, 0.55f, 1f, 0.9f * (t < 0.8f ? 1f : (1f - t) / 0.2f));
                }
            });
            foreach (var (img, _, _) in dots) if (img) UiFactory.Kill(img.gameObject);
        }

        // ---- avcı (pervaneli) -------------------------------------------------------------------------------------------

        private static Sprite _hunterBody, _hunterProp;

        /// <summary>
        /// Avcı uçağı: gövde ve pervane ayrı (görselin üst 42 px'i pervane). Pervane yatay ölçekle döner gibi çırpar
        /// (kullanıcı 2026-12-12: "pervanesi çalışsın, uçarak gitsin, yan dönmesin").
        /// </summary>
        private RectTransform HunterDrone(Vector2 at, float size)
        {
            var full = A3("hunter");
            var root = UiFactory.Rect("Hunter", _fx);
            Place(root, at.x, at.y, size, size);
            if (full == null) return root;
            if (_hunterBody == null)
            {
                var tr = full.textureRect;
                float k = tr.height / 155f, cut = 42f * k;
                _hunterBody = Sprite.Create(full.texture, new Rect(tr.x, tr.y, tr.width, tr.height - cut), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                _hunterProp = Sprite.Create(full.texture, new Rect(tr.x, tr.y + tr.height - cut, tr.width, cut), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }
            float w = size, h = size * 155f / 179f, cutH = h * 42f / 155f;
            var body = UiFactory.Image("Body", root, _hunterBody, Color.white);
            body.raycastTarget = false;
            Place(body.rectTransform, size * 0.5f, size * 0.5f - cutH * 0.5f, w, h - cutH);
            var prop = UiFactory.Image("Prop", root, _hunterProp, Color.white);
            prop.raycastTarget = false;
            Place(prop.rectTransform, size * 0.5f, size * 0.5f + (h - cutH) * 0.5f, w, cutH);
            var blur = UiFactory.Image("PropBlur", root, UiArt.Circle, new Color(0.7f, 0.95f, 1f, 0.35f));
            blur.raycastTarget = false;
            Place(blur.rectTransform, size * 0.5f, size * 0.5f + (h - cutH) * 0.5f, w * 1.05f, cutH * 0.55f);
            Go(PropSpin(prop.rectTransform, blur));
            return root;
        }

        private IEnumerator PropSpin(RectTransform prop, Image blur)
        {
            float t = 0f;
            while (prop)
            {
                t += Time.deltaTime;
                float c = Mathf.Cos(t * 55f);
                prop.localScale = new Vector3(Mathf.Lerp(0.15f, 1f, Mathf.Abs(c)), 1f, 1f);
                if (blur) blur.color = new Color(0.7f, 0.95f, 1f, 0.25f + 0.2f * (1f - Mathf.Abs(c)));
                yield return null;
            }
        }
    }
}
