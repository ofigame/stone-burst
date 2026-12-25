using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// A3.1 §5 kristal kurtarma: kristal yalnız kurtarma anında belirir (0–180 ms), üç çatlak (180–550), kırılır (550 ms'den;
    /// 12 kırık parça 110–210 px, dönüş 70–220°), ardından mevcut sıçrama ve HUD uçuşu. Görseller R3 paketinden (A31/Crystal).
    /// </summary>
    public sealed partial class TapeStage
    {
        private void RescueNow(int a, int gen)
        {
            // Taşlı canlıda kristal ikinci kez oynamaz (stones_tr.md): taş kırılışı yerine geçer.
            if (!A31 || TapeRules.StoneOf(_lv, a) >= 0) { RescueBurst(a, gen); return; }
            var c = CellC(_lv.Animals[a]);
            var pk = _peek != null ? _peek[a] : null;
            if (pk != null) { if (pk.Root) Kill(pk.Root.gameObject); _peek[a] = null; }
            var grp = Put(UiFactory.Rect("Crystal", _fx), c.x, c.y, 1f, 1f);
            Image Layer(string name, string path)
            {
                var im = Art(name, grp, path);
                var rt = im.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(208f, 224f);
                im.raycastTarget = false;
                return im;
            }
            var back = Layer("Back", "A31/Crystal/crystal_0");
            var pet = new TapeCritter(grp, Kind(a), true, 104729 + a);
            pet.Root.anchoredPosition = new Vector2(0f, -6f);
            pet.Root.localScale = Vector3.one * (150f / 512f);
            var glass = new Image[4];
            for (int k = 0; k < 4; k++) { glass[k] = Layer("Glass" + k, "A31/Crystal/crystal_glass_" + k); glass[k].color = new Color(1f, 1f, 1f, k == 0 ? 1f : 0f); }
            grp.localScale = Vector3.one * 0.6f;
            back.color = new Color(1f, 1f, 1f, 0f);
            Sound?.Invoke("crystal-chime", -5f, 0.5f);
            // Belirme 0–180 ms.
            T(0f, 0.18f, p =>
            {
                if (!grp) return;
                grp.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, GlassArt.EO(p));
                back.color = new Color(1f, 1f, 1f, 0.85f * p);
                glass[0].color = new Color(1f, 1f, 1f, p);
                pet.Fade = 1f;
            });
            // Üç çatlak: her biri 90 ms çapraz geçiş, ölçek 1,025 tepkisi.
            for (int k = 1; k <= 3; k++)
            {
                int kk = k;
                float at = 0.18f + 0.12f * (k - 1);
                T(at, 0.09f, p =>
                {
                    if (!grp) return;
                    glass[kk].color = new Color(1f, 1f, 1f, p);
                    glass[kk - 1].color = new Color(1f, 1f, 1f, 1f - p);
                    grp.localScale = Vector3.one * (1f + 0.025f * Mathf.Sin(p * Mathf.PI));
                }, () => Sound?.Invoke("crystal-chime", 2f * kk, 0.35f));
            }
            // Kırılma 550 ms: cam 90 ms söner, 12 parça saçılır; canlı mevcut sıçrama/uçuşla çıkar.
            After(0.55f, () =>
            {
                Haptic?.Invoke(1);
                Sound?.Invoke("crystal-chime", 9f, 0.75f);
                if (grp)
                {
                    T(0f, 0.09f, p => { if (back) back.color = new Color(1f, 1f, 1f, 0.85f * (1f - p)); if (glass[3]) glass[3].color = new Color(1f, 1f, 1f, 1f - p); },
                        () => { if (grp) Kill(grp.gameObject); });
                }
                for (int k = 0; k < 12; k++)
                {
                    var sh = Art("Shard", _fx, "A31/Crystal/crystal_shard_" + (k % 6));
                    float ang = k * Mathf.PI * 2f / 12f + 0.3f * (k % 3);
                    float dist = 110f + 100f * ((k * 37) % 11) / 10f;
                    float rot = (70f + 150f * ((k * 53) % 7) / 6f) * (k % 2 == 0 ? 1f : -1f);
                    float sz = 48f + 10f * (k % 3);
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    var sr = Put(sh.rectTransform, c.x, c.y, sz, sz);
                    sh.raycastTarget = false;
                    T(0f, 0.54f, p =>
                    {
                        if (!sh) return;
                        float e = 1f - (1f - p) * (1f - p) * (1f - p);
                        var pos = c + new Vector2(dir.x, -dir.y) * dist * e + new Vector2(0f, 120f * p * p);
                        Put(sr, pos.x, pos.y, sz, sz);
                        sr.localRotation = Quaternion.Euler(0f, 0f, rot * e);
                        sh.color = new Color(1f, 1f, 1f, p < 0.6f ? 1f : (1f - p) / 0.4f);
                    }, () => { if (sh) Kill(sh.gameObject); });
                }
                if (gen == _flyGen) RescueBurst(a, gen);
            });
        }
    }
}
