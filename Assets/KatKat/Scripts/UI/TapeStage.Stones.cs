using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// A3.1 taş kırma çizimi (stones_tr.md §Çizim): 150×150 kutu; sıra body, (canlı), rim, crack, crack_light. Her darbede çatlak
    /// katmanı yenisiyle değişir (110 ms 1→0,96→1, ışık 240 ms). Kırılma t=110 ms: 10 parça burst.csv yönlerinde 85–180 px, 540 ms
    /// OutCubic, dönüş 45–185°, son 220 ms söner; flash 160 ms, ring 90→260, halo, dust 360 ms.
    /// </summary>
    public sealed partial class TapeStage
    {
        private sealed class StoneView
        {
            public RectTransform Back, Front;
            public Image Body, Rim, Crack, Light;
            public bool Pet;
        }

        private StoneView[] _stone = new StoneView[0];

        private static readonly Vector2[] BurstO = { new Vector2(45, 65), new Vector2(140, 40), new Vector2(236, 60), new Vector2(70, 158), new Vector2(164, 130), new Vector2(268, 119), new Vector2(246, 228), new Vector2(119, 255), new Vector2(38, 236), new Vector2(178, 199) };
        private static readonly Vector2[] BurstD = { new Vector2(-0.777f, -0.629f), new Vector2(-0.091f, -0.996f), new Vector2(0.691f, -0.723f), new Vector2(-0.995f, 0.100f), new Vector2(0.573f, -0.819f), new Vector2(0.967f, -0.254f), new Vector2(0.776f, 0.631f), new Vector2(-0.283f, 0.959f), new Vector2(-0.793f, 0.609f), new Vector2(0.496f, 0.868f) };

        private float StoneBox => P * 1.08f;

        private void BuildStones()
        {
            _stone = new StoneView[_lv.Stones.Count];
            for (int k = 0; k < _lv.Stones.Count; k++)
            {
                if (_st.StoneHp[k] <= 0) continue;
                var sn = _lv.Stones[k];
                var c = CellC(sn.Cell);
                var v = new StoneView { Pet = sn.Animal >= 0 };
                v.Back = Put(UiFactory.Rect("StoneBack" + k, _over), c.x, c.y, StoneBox, StoneBox);
                v.Back.SetAsFirstSibling();
                v.Body = Layer2(v.Back, "Body", "A31/Stones/" + sn.Kind + "_body");
                v.Front = Put(UiFactory.Rect("StoneFront" + k, _over), c.x, c.y, StoneBox, StoneBox);
                v.Front.SetAsLastSibling();
                v.Rim = Layer2(v.Front, "Rim", "A31/Stones/" + sn.Kind + "_rim");
                v.Crack = Layer2(v.Front, "Crack", null);
                v.Light = Layer2(v.Front, "Light", null);
                v.Light.color = new Color(1f, 1f, 1f, 0f);
                if (v.Pet) v.Body.color = new Color(1f, 1f, 1f, 0.92f);
                _stone[k] = v;
                SetCrack(k, sn.Hp - _st.StoneHp[k]);
            }
        }

        private Image Layer2(RectTransform parent, string name, string path)
        {
            var im = path != null ? Art(name, parent, path) : UiFactory.Image(name, parent, null, new Color(1f, 1f, 1f, 0f));
            UiFactory.Stretch(im.rectTransform);
            im.raycastTarget = false;
            return im;
        }

        private void SetCrack(int k, int stage)
        {
            var v = _stone[k];
            if (v == null || !v.Crack) return;
            stage = Mathf.Clamp(stage, 0, 3);
            if (stage == 0) { v.Crack.color = new Color(1f, 1f, 1f, 0f); return; }
            var sp = TapeArt.S("A31/Stones/" + (v.Pet ? "crack_pet_0" : "crack_0") + stage);
            if (sp) v.Crack.sprite = sp;
            v.Crack.color = Color.white;
            var lp = TapeArt.S("A31/Burst/" + (v.Pet ? "crack_light_pet_0" : "crack_light_0") + stage);
            if (lp) v.Light.sprite = lp;
        }

        /// <summary>Taşa darbe: hp darbeden sonraki değer; 0 ise kırılır. Kurtarılabilen canlı kırılmadan 110 ms sonra çıkar.</summary>
        private void StoneHitFx(int k, int hp, float at)
        {
            After(at, () =>
            {
                if (k >= _stone.Length || _stone[k] == null) return;
                var v = _stone[k];
                var sn = _lv.Stones[k];
                int stage = hp <= 0 ? 3 : sn.Hp - hp;
                SetCrack(k, stage);
                Sound?.Invoke("ui-stone-tap", 0f, 0.9f + 0.05f * stage);
                var fr = v.Front; var bk = v.Back; var li = v.Light;
                T(0f, 0.11f, p => { float s = p < 0.5f ? Mathf.Lerp(1f, 0.96f, p * 2f) : Mathf.Lerp(0.96f, 1f, (p - 0.5f) * 2f); if (fr) fr.localScale = Vector3.one * s; if (bk) bk.localScale = Vector3.one * s; });
                T(0f, 0.24f, p => { if (li) li.color = new Color(1f, 1f, 1f, Mathf.Sin(p * Mathf.PI)); });
                if (hp <= 0) { Haptic?.Invoke(0); Sound?.Invoke("crystal-chime", 7f, 0.6f); After(0.11f, () => StoneBreak(k)); }
            });
        }

        private void StoneBreak(int k)
        {
            var v = _stone[k];
            if (v == null) return;
            _stone[k] = null;
            var sn = _lv.Stones[k];
            var c = CellC(sn.Cell);
            float sc = StoneBox / 150f;
            if (v.Back) Kill(v.Back.gameObject);
            if (v.Front) Kill(v.Front.gameObject);
            // Arka ışık 160 ms, halka 90→260, hale .60→0, toz 360 ms.
            var fl = Art("StoneFlash", _fx, "A31/Burst/stone_flash");
            var flr = Put(fl.rectTransform, c.x, c.y, 220f * sc, 220f * sc);
            T(0f, 0.16f, p => { if (fl) fl.color = new Color(1f, 1f, 1f, 1f - p); }, () => { if (flr) Kill(flr.gameObject); });
            var rg = Art("StoneRing", _fx, "A31/Burst/stone_ring");
            var rgr = Put(rg.rectTransform, c.x, c.y, 90f, 90f);
            T(0f, 0.42f, p => { if (!rg) return; float d = Mathf.Lerp(90f, 260f, GlassArt.EO(p)) * sc; Put(rgr, c.x, c.y, d, d); rg.color = new Color(1f, 1f, 1f, 1f - p); }, () => { if (rgr) Kill(rgr.gameObject); });
            var ha = Art("StoneHalo", _fx, "A31/Burst/stone_halo");
            var har = Put(ha.rectTransform, c.x, c.y, 240f * sc, 240f * sc);
            T(0f, 0.5f, p => { if (ha) ha.color = new Color(1f, 1f, 1f, 0.6f * (1f - p)); }, () => { if (har) Kill(har.gameObject); });
            var du = Art("StoneDust", _fx, "A31/Burst/stone_dust");
            var dur = Put(du.rectTransform, c.x, c.y + 20f, 200f * sc, 200f * sc);
            T(0f, 0.36f, p => { if (!du) return; Put(dur, c.x, c.y + 20f - 30f * p, (200f + 80f * p) * sc, (200f + 80f * p) * sc); du.color = new Color(1f, 1f, 1f, 0.8f * (1f - p)); }, () => { if (dur) Kill(dur.gameObject); });
            for (int i = 0; i < 10; i++)
            {
                // Parça kendi merkezinde döner: boş üst (origin/300−0,5)×150 konumunda, çocuk bunun negatifi.
                var o = new Vector2((BurstO[i].x / 300f - 0.5f) * 150f * sc, (0.5f - BurstO[i].y / 300f) * 150f * sc);
                var par = Put(UiFactory.Rect("Piece" + i, _fx), c.x + o.x, c.y - o.y, 1f, 1f);
                var pc = Art("P", par, "A31/Burst/" + sn.Kind + "_piece_" + i);
                var pr = pc.rectTransform;
                pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
                pr.sizeDelta = new Vector2(150f * sc, 150f * sc);
                pr.anchoredPosition = -o;
                pc.raycastTarget = false;
                float dist = (85f + 95f * ((i * 37 + k * 11) % 10) / 9f) * sc;
                float rot = (45f + 140f * ((i * 53 + k * 7) % 9) / 8f) * (i % 2 == 0 ? 1f : -1f);
                var dir = new Vector2(BurstD[i].x, BurstD[i].y);
                var p0 = new Vector2(c.x + o.x, c.y - o.y);
                T(0f, 0.54f, p =>
                {
                    if (!par) return;
                    float e = 1f - (1f - p) * (1f - p) * (1f - p);
                    var pos = p0 + dir * dist * e;
                    par.anchoredPosition = new Vector2(pos.x, -pos.y);
                    par.localRotation = Quaternion.Euler(0f, 0f, rot * e);
                    float tail = (p * 540f - 320f) / 220f;
                    pc.color = new Color(1f, 1f, 1f, tail > 0f ? 1f - tail : 1f);
                }, () => { if (par) Kill(par.gameObject); });
            }
        }

        /// <summary>PlayTurn/erime adımında taş darbeleri: yerel HP izlenir; özel bant patlamasında tetiklenen özelin komşusu 0.</summary>
        private void StoneStep(TapeTurn turn, int k, int[] hpNow, float at, List<int> rescued)
        {
            if (turn.StoneHit == null || k >= turn.StoneHit.Count || hpNow == null) return;
            int t = turn.Peeled[k];
            bool special = turn.Blast && turn.Triggered.Contains(t);
            var td = _lv.Tapes[t];
            foreach (int s in turn.StoneHit[k])
            {
                hpNow[s] = special ? 0 : Mathf.Max(0, hpNow[s] - 1);
                StoneHitFx(s, hpNow[s], at);
                int a = _lv.Stones[s].Animal;
                // Örtü önce kalkmış, taş bu adımda kırıldı: canlı kırılmadan 110 ms sonra çıkar (bandın kendi tetikleyicisi yoksa).
                if (hpNow[s] <= 0 && a >= 0 && rescued.Contains(a) && !TapeRules.Covers(td, _lv.Animals[a])) { int aa = a; After(at + 0.11f, () => Rescue(aa)); }
            }
        }
    }
}
