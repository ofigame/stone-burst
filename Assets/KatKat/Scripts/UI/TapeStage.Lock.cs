using System.Collections.Generic;
using KatKat.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-23 Tasarım V3.1 M01 kilit–anahtar görünümü (yapımcı onayı: "chatgpt yazmış onaylıyorum al ve başla").
    /// Kilit + iki zincir parçası kilitli bandın Wrap'ında (üst katman bantlar örter); anahtar canlılar gibi tahta üstü katmanda,
    /// hücresinde aktif bant kalmayınca kurtulur. Açılış zaman çizelgesi şartname §6.1 (2,3 sn).
    /// </summary>
    public sealed partial class TapeStage
    {
        private sealed class LockView
        {
            public RectTransform Grp, Body, ChainA, ChainB, Key, Back, KeyGrp;
            public Image BodyImg, KeyImg, KeyLip, KeyHole, KeyShadow;
            public bool Contrast;
            public Vector2 KeyBase; public bool KeyFree;
            public Vector2 Axis; // bant ekseni (Unity yereli)
            public bool Opening;
            public bool IntroLit;
        }

        private LockView[] _lockView = new LockView[0];
        /// <summary>Kilit açılışı biten son an (zincir sonraki banda geçmeden bekler).</summary>
        private float _unlockUntil = -10f;

        private const float LockOpenSec = 2.3f;

        private static string LockArt(string style, string part) => "V31/Lock/" + (style == "silver" ? "Silver_" : "Gold_") + part;

        // V4.0 F46.1: ilk altın (L121) ve ilk gümüş (L161) kilitte anahtar ↔ kilit karşılıklı ışık; açılışta ve 2,5 sn etkileşimsizlikte.
        private const int GoldIntroLevel = 121, SilverIntroLevel = 161;
        private float _lockIntroT0 = -100f;

        private void BuildLocks()
        {
            _lockIntroT0 = -100f;
            foreach (var lvw in _lockView)
            {
                if (lvw == null) continue;
                if (lvw.Grp) Kill(lvw.Grp.gameObject);
                if (lvw.Key) Kill(lvw.Key.gameObject);
                if (lvw.Back) Kill(lvw.Back.gameObject);
                if (lvw.KeyGrp) Kill(lvw.KeyGrp.gameObject);
            }
            _lockView = new LockView[_lv.Locks.Count];
            for (int k = 0; k < _lv.Locks.Count; k++)
            {
                var lk = _lv.Locks[k];
                if (TapeRules.LockOpen(_lv, _st, k) || lk.Tape < 0 || !_st.Active[lk.Tape] || _view[lk.Tape] == null) continue;
                var v = _view[lk.Tape];
                var td = _lv.Tapes[lk.Tape];
                var lw = new LockView { Axis = new Vector2(td.Dir.x, td.Dir.y) };
                var mid = (CellC(td.Start) + CellC(td.End)) / 2f;
                var at = CellC(lk.At) - mid;
                bool horiz = td.Dir.x != 0;
                // V3.2 D1: zincir bandın kısa eksenine sarılır. Arka baklalar gövdenin altında (kenardan taşar), saten kuşgözleri
                // ±49 px, ön zincir enine, kilit ortada; çizim sırası arka bakla → gövde → kuşgözü → ön zincir → temas → kilit.
                float cross = horiz ? 90f : 0f;
                Vector2 Across(float d) => horiz ? new Vector2(0f, d) : new Vector2(d, 0f);
                var lp = new Vector2(at.x, -at.y);
                lw.Back = Local(UiFactory.Rect("LockBack_" + lk.Id, v.Wrap), lp.x, lp.y, 1f, 1f);
                lw.Back.SetSiblingIndex(Mathf.Max(0, v.Clip.GetSiblingIndex()));
                foreach (float sd in new[] { -1f, 1f })
                {
                    var b = Local(Art("ChainBack", lw.Back, "V32/ChainBack").rectTransform, 0f, 0f, 56f, 32f);
                    b.anchoredPosition = Across(sd * (BodyW / 2f - 23f)); // F36.1: bant kenarından en çok 5 px taşar
                    b.localRotation = Quaternion.Euler(0f, 0f, cross);
                }
                lw.Grp = Local(UiFactory.Rect("Lock_" + lk.Id, v.Wrap), lp.x, lp.y, 1f, 1f);
                foreach (float sd in new[] { -1f, 1f })
                {
                    var an = Local(Art("Anchor", lw.Grp, "V32/SatinAnchor").rectTransform, 0f, 0f, 48f, 28f);
                    an.anchoredPosition = Across(sd * 50f);
                    an.localRotation = Quaternion.Euler(0f, 0f, cross);
                }
                var csh = GlassArt.Shadow("ChainShadow", lw.Grp, GlassArt.A(GlassArt.Hex(0x01212B), 0.30f), 8f);
                lw.ChainB = Local(csh.rectTransform, 0f, -3f, 128f, 24f);
                lw.ChainB.localRotation = Quaternion.Euler(0f, 0f, cross);
                lw.ChainA = Local(Art("ChainFront", lw.Grp, "V32/ChainFront").rectTransform, 0f, 0f, 128f, 32f);
                lw.ChainA.localRotation = Quaternion.Euler(0f, 0f, cross);
                Local(Art("Contact", lw.Grp, "V32/Contact").rectTransform, 0f, -7f, 130f, 96f);
                var lsh = GlassArt.Shadow("LockShadow", lw.Grp, GlassArt.A(GlassArt.Hex(0x01212B), 0.38f), 12f);
                Local(lsh.rectTransform, 0f, -4f, 76f, 88f); // F36.1 kilit gölgesi Y +6, alfa .38
                lw.BodyImg = Art("Lock", lw.Grp, LockArt(lk.Style, "Closed"));
                lw.Body = Local(lw.BodyImg.rectTransform, 0f, 2f, 84f, 100f);
                // V3.2 C3: anahtar canlı gibi bant dudağının arkasında bekler; halka ve gövdenin üstü görünür.
                var kc = CellC(lk.Key);
                lw.KeyGrp = Put(UiFactory.Rect("KeyPocket_" + lk.Id, _over), kc.x, kc.y, 1f, 1f);
                lw.KeyHole = Art("Opening", lw.KeyGrp, "Peek/PeekOpeningShadow");
                var hr = lw.KeyHole.rectTransform;
                Local(hr, 0f, -14f, 116f, 63f); // F36.4: daha küçük ve açık cep
                hr.pivot = new Vector2(0.5f, 40f / 216f);
                // F43.1: sarı bant üstündeki altın anahtar için koyu dış gölge (#623712, Y+3, alfa .42).
                lw.KeyShadow = GlassArt.Shadow("KeyShadow", lw.KeyGrp, GlassArt.Hex(0x623712, 0f), 4f);
                var ksr = Local(lw.KeyShadow.rectTransform, -2f, -7f, 92f, 50f);
                ksr.localRotation = Quaternion.Euler(0f, 0f, 24f);
                lw.KeyImg = Art("Key_" + lk.Id, lw.KeyGrp, LockArt(lk.Style, "Key"));
                lw.Key = Local(lw.KeyImg.rectTransform, -2f, -4f, 98f, 55f);
                lw.Key.localRotation = Quaternion.Euler(0f, 0f, 24f);
                lw.KeyBase = lw.Key.anchoredPosition;
                lw.KeyLip = UiFactory.Image("Lip", lw.KeyGrp, null, Color.white);
                var lr = lw.KeyLip.rectTransform;
                Local(lr, 0f, -17f, 150f, 50f);
                lr.pivot = new Vector2(0.5f, 0.85f);
                _lockView[k] = lw;
            }
            KeyLips(_st.Active, false);
        }

        /// <summary>Anahtar cebinin dudağı: anahtarı örten en üst aktif bandın rengi; örtü kalmayınca dudak kalkar, anahtar parlar.</summary>
        private void KeyLips(bool[] active, bool fx)
        {
            for (int k = 0; k < _lockView.Length; k++)
            {
                var lw = _lockView[k];
                if (lw == null || !lw.KeyLip || lw.KeyFree) continue;
                var key = _lv.Locks[k].Key;
                int top = -1;
                for (int i = 0; i < _lv.Tapes.Count; i++)
                    if (active[i] && TapeRules.Covers(_lv.Tapes[i], key) && (top < 0 || _lv.Tapes[i].Layer > _lv.Tapes[top].Layer)) top = i;
                var sp = top < 0 ? null : TapeArt.S("Peek/" + _lv.Tapes[top].Color + "_PeekLip_" + (_lv.Tapes[top].Dir.x != 0 ? "H" : "V"));
                lw.KeyLip.sprite = sp; lw.KeyLip.enabled = sp != null;
                if (lw.KeyHole)
                {
                    lw.KeyHole.enabled = sp != null;
                    // F36.4: cep gölgesi taşıyıcı bant renginden %12 alır, alfa .64 — her renkte aynı koyu delik görünmez.
                    lw.Contrast = top >= 0 && _lv.Locks[k].Style != "silver" && _lv.Tapes[top].Color == "yellow";
                    if (top >= 0) lw.KeyHole.color = GlassArt.A(Color.Lerp(Color.white, TapeTint(_lv.Tapes[top].Color), 0.12f), lw.Contrast ? 0.74f : 0.64f);
                    if (lw.KeyShadow) lw.KeyShadow.color = GlassArt.Hex(0x623712, lw.Contrast ? 0.42f : 0f);
                }
                if (top >= 0) continue;
                lw.KeyFree = true;
                var kr = lw.Key;
                if (fx && kr)
                {
                    T(0f, 0.22f, p => { if (kr) kr.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(p * Mathf.PI)); });
                    Burst(CellC(key), "FX/glint", 4, 16f, 50f, 0.35f, new Color(1f, 0.9f, 0.55f, 1f), true);
                }
            }
        }

        private static Color TapeTint(string c) => c switch
        {
            "red" => GlassArt.Hex(0xE8606A), "yellow" => GlassArt.Hex(0xF2C14E), "mint" => GlassArt.Hex(0x39C6B0), "purple" => GlassArt.Hex(0x9B6FD6), _ => Color.white,
        };

        /// <summary>V3.2 C3: cepteki anahtar 2,6 sn'lik döngüde 3 px oynar.</summary>
        private void KeyIdle()
        {
            for (int k = 0; k < _lockView.Length; k++)
            {
                var lw = _lockView[k];
                if (lw == null || lw.Opening || !lw.Key || !lw.KeyGrp) continue;
                lw.Key.anchoredPosition = lw.KeyBase + new Vector2(0f, 3f * Mathf.Sin((_now + 0.9f * k) * Mathf.PI * 2f / 2.6f));
                // F43.1: sarı bantta 2,8 sn'de bir 480 ms metal ışık geçişi.
                float kg = 0f, lg = 0f;
                if (_lv.Id == GoldIntroLevel || _lv.Id == SilverIntroLevel)
                {
                    if (_lockIntroT0 < -50f) _lockIntroT0 = _now;
                    float t = _now - _lockIntroT0, st = -1f;
                    if (t >= 0.4f && t < 1.4f) st = 0.4f;
                    else if (t >= 2.9f && t < 3.9f && _lastActAt < _lockIntroT0 + 0.01f) st = 2.9f;
                    if (st >= 0f)
                    {
                        float ms = (t - st) * 1000f - 250f * k;   // gümüş çift 250 ms sonra
                        if (ms >= 0f && ms < 350f) kg = Mathf.Sin(ms / 350f * Mathf.PI);
                        if (ms >= 350f && ms < 650f) lg = Mathf.Sin((ms - 350f) / 300f * Mathf.PI);
                    }
                }
                if (kg > 0f || lg > 0f || lw.IntroLit)
                {
                    lw.IntroLit = kg > 0f || lg > 0f;
                    lw.Key.localScale = Vector3.one * (1f + 0.08f * kg);
                    if (lw.Body) lw.Body.localScale = Vector3.one * (1f + 0.08f * lg);
                    if (lw.BodyImg) lw.BodyImg.color = Color.Lerp(Color.white, GlassArt.Hex(0xFFF1B0), 0.28f * lg);
                }
                if (lw.KeyImg)
                {
                    float ph = (_now + 0.7f * k) % 2.8f;
                    float g = lw.Contrast && ph < 0.48f ? Mathf.Sin(ph / 0.48f * Mathf.PI) : 0f;
                    lw.KeyImg.color = Color.Lerp(Color.white, GlassArt.Hex(0xFFF6D0), Mathf.Max(g * 0.6f, kg * 0.28f));
                }
            }
        }

        /// <summary>Kilitli banda dokunuş: kilit sallanır, anahtar parlayıp zıplar (nereye bakılacağını gösterir).</summary>
        private void LockShake(int k)
        {
            if (k < 0 || k >= _lockView.Length || _lockView[k] == null) return;
            var lw = _lockView[k];
            if (_lv.Id == GoldIntroLevel) FlashTip("Altın anahtarı bul!", 1.8f);
            else if (_lv.Id == SilverIntroLevel) FlashTip(_lv.Locks[k].Style == "silver" ? "Gümüş anahtarı bul!" : "Altın anahtarı bul!", 1.8f);
            Sound?.Invoke("stone-swap", 12f * Mathf.Log(1.35f, 2f), 0.35f);
            T(0f, 0.36f, p =>
            {
                if (!lw.Body) return;
                float a = Mathf.Sin(p * Mathf.PI * 4f) * (1f - p) * 9f;
                lw.Body.localRotation = Quaternion.Euler(0f, 0f, a);
            }, () => { if (lw.Body) lw.Body.localRotation = Quaternion.identity; });
            if (lw.Key)
            {
                var k0 = lw.Key.anchoredPosition;
                T(0.12f, 0.42f, p =>
                {
                    if (!lw.Key) return;
                    lw.Key.anchoredPosition = k0 + new Vector2(0f, 16f * Mathf.Sin(p * Mathf.PI));
                    lw.Key.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(p * Mathf.PI));
                }, () => { if (lw.Key) { lw.Key.anchoredPosition = k0; lw.Key.localScale = Vector3.one; } });
                var kc = new Vector2(k0.x, -k0.y);
                StarPop(kc + new Vector2(0f, -20f), 30f, 0.2f, 0.25f);
            }
        }

        /// <summary>
        /// Şartname §6.1: anahtar cepten yükselir (0–180 ms), büyür (180–360), kavisli uçar (360–1010), kilide girer (1010–1210),
        /// 90° döner (1210–1510), kilit açılır (1510–1750), zincir ayrılır (1750–2050), kilit kaybolur ve bant esner (2050–2300).
        /// </summary>
        private void UnlockFx(int k, float delay)
        {
            if (k < 0 || k >= _lockView.Length || _lockView[k] == null) return;
            var lw = _lockView[k];
            if (lw.Opening) return;
            lw.Opening = true;
            var lk = _lv.Locks[k];
            if (_lv.Id == GoldIntroLevel)
            {
                After(delay, () => FlashTip("Kilit açılıyor!", 0f));
                After(delay + LockOpenSec, () => FlashTip("Şimdi bandı kaldır!", 1.8f));
            }
            _unlockUntil = Mathf.Max(_unlockUntil, Time.unscaledTime + delay + LockOpenSec);
            var from = CellC(lk.Key) + new Vector2(0f, -6f);
            var to = CellC(lk.At) + new Vector2(0f, -4f);
            var key = lw.Key;
            if (key) { key.SetParent(_fx, false); Put(key, from.x, from.y, 112f, 63f); key.localScale = Vector3.one; }
            if (lw.KeyGrp) { Kill(lw.KeyGrp.gameObject); lw.KeyGrp = null; }
            var glow = Art("KeyGlow", _fx, "FX/aqua");
            var gr = Put(glow.rectTransform, from.x, from.y, 115f, 115f);
            glow.color = new Color(1f, 0.86f, 0.42f, 0f);
            glow.transform.SetSiblingIndex(key ? key.GetSiblingIndex() : 0);
            var ctrl = (from + to) / 2f + new Vector2(0f, -Mathf.Clamp(170f + Mathf.Abs(to.y - from.y) * 0.1f, 140f, 210f));
            After(delay, () => Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.10f, 2f), 0.5f));
            After(delay + 0.18f, () => Sound?.Invoke("crystal-chime", 12f * Mathf.Log(1.25f, 2f), 0.35f));
            int trail = 0;
            T(delay, 1.21f, p =>
            {
                if (!key) return;
                float ms = p * 1210f;
                Vector2 pos; float sc, rot, ga;
                if (ms < 180f) { float e = GlassArt.EO(ms / 180f); pos = from + new Vector2(0f, -32f * e); sc = 1f; rot = 14f * (1f - e); ga = 0.3f * e; }
                else if (ms < 360f) { float u = (ms - 180f) / 180f; pos = from + new Vector2(0f, -32f); sc = u < 0.5f ? Mathf.Lerp(1f, 1.18f, u * 2f) : Mathf.Lerp(1.18f, 1.08f, (u - 0.5f) * 2f); rot = 0f; ga = 0.48f; }
                else if (ms < 1010f)
                {
                    float u = GlassArt.ES((ms - 360f) / 650f);
                    var a = from + new Vector2(0f, -32f);
                    pos = (1 - u) * (1 - u) * a + 2 * (1 - u) * u * ctrl + u * u * to;
                    sc = Mathf.Lerp(1.08f, 0.86f, u);
                    rot = 18f * Mathf.Sin(u * Mathf.PI * 2f);
                    ga = 0.48f;
                    int want = Mathf.FloorToInt(u * 12f);
                    while (trail < want && trail < 12) { trail++; StarPop(pos, 14f + 6f * (trail % 3), 0f, 0.2f); }
                }
                else { float u = GlassArt.EO((ms - 1010f) / 200f); pos = to + new Vector2(18f * (1f - u), 0f); sc = Mathf.Lerp(0.86f, 0.62f, u); rot = 0f; ga = 0.48f * (1f - u); }
                key.anchoredPosition = new Vector2(pos.x, -pos.y);
                key.localScale = Vector3.one * sc;
                key.localRotation = Quaternion.Euler(0f, 0f, rot);
                if (gr) { gr.anchoredPosition = key.anchoredPosition; glow.color = new Color(1f, 0.86f, 0.42f, ga); }
            }, () => { if (gr) Kill(gr.gameObject); });
            After(delay + 1.01f, () => Sound?.Invoke("stone-swap", 12f * Mathf.Log(1.24f, 2f), 0.45f));
            // 1210–1510 ms: anahtar 90° döner (metalik dönüş).
            T(delay + 1.21f, 0.3f, p =>
            {
                if (!key) return;
                key.localRotation = Quaternion.Euler(0f, 0f, -90f * GlassArt.ES(p));
            });
            After(delay + 1.22f, () => Sound?.Invoke("stone-swap", 12f * Mathf.Log(0.95f, 2f), 0.35f));
            // 1510–1750 ms: kilit halkası açılır, kilit 1 → 1,12 → 0,98, orta haptik.
            After(delay + 1.51f, () =>
            {
                if (key) Kill(key.gameObject);
                if (lw.BodyImg) lw.BodyImg.sprite = TapeArt.S(LockArt(lk.Style, "Open"));
                Haptic?.Invoke(1);
                Sound?.Invoke("star-gain", 12f * Mathf.Log(0.92f, 2f), 0.45f);
            });
            T(delay + 1.51f, 0.24f, p =>
            {
                if (!lw.Body) return;
                float s = p < 0.5f ? Mathf.Lerp(1f, 1.12f, p * 2f) : Mathf.Lerp(1.12f, 0.98f, (p - 0.5f) * 2f);
                lw.Body.localScale = Vector3.one * s;
                lw.Body.anchoredPosition = new Vector2(0f, 4f + 6f * GlassArt.EO(p));
            });
            // 1750–2050 ms: zincir uçları 70–110 px yana ayrılır, 12 altın parıltı, iki kısa metal sesi.
            After(delay + 1.75f, () =>
            {
                Sound?.Invoke("stone-swap", 12f * Mathf.Log(1.1f, 2f), 0.3f);
                Burst(to, "FX/glint", 12, 26f, 120f, 0.6f, new Color(1f, 0.85f, 0.4f, 1f), true);
            });
            After(delay + 1.87f, () => Sound?.Invoke("stone-swap", 12f * Mathf.Log(1.3f, 2f), 0.3f));
            Vector2 a0 = lw.ChainA ? lw.ChainA.anchoredPosition : Vector2.zero, b0 = lw.ChainB ? lw.ChainB.anchoredPosition : Vector2.zero;
            var backImgs = lw.Back ? lw.Back.GetComponentsInChildren<Image>() : new Image[0];
            T(delay + 1.75f, 0.3f, p =>
            {
                float e = GlassArt.EO(p);
                foreach (var bi in backImgs) if (bi) bi.color = new Color(1f, 1f, 1f, 1f - p);
                var side = lw.Axis.sqrMagnitude > 0f ? lw.Axis : Vector2.right;
                if (lw.ChainA) { lw.ChainA.anchoredPosition = a0 - side * (90f * e) + new Vector2(0f, -22f * e * e); lw.ChainA.GetComponent<Image>().color = new Color(1f, 1f, 1f, 1f - p); }
                if (lw.ChainB) { lw.ChainB.anchoredPosition = b0 + side * (90f * e) + new Vector2(0f, -22f * e * e); lw.ChainB.GetComponent<Image>().color = new Color(1f, 1f, 1f, 1f - p); }
            });
            // 2050–2300 ms: kilit kaybolur, bant 1 → 1,065 → 1 esner; star-gain.
            int tape = lk.Tape;
            T(delay + 2.05f, 0.25f, p =>
            {
                if (lw.Body) { lw.Body.localScale = Vector3.one * Mathf.Lerp(0.98f, 0.7f, p); lw.BodyImg.color = new Color(1f, 1f, 1f, 1f - p); }
                var tv = tape >= 0 && tape < _view.Length ? _view[tape] : null;
                if (tv != null && tv.Wrap) tv.Wrap.localScale = Vector3.one * (1f + 0.065f * Mathf.Sin(p * Mathf.PI));
            }, () =>
            {
                if (lw.Grp) Kill(lw.Grp.gameObject);
                if (lw.Back) Kill(lw.Back.gameObject);
                var tv = tape >= 0 && tape < _view.Length ? _view[tape] : null;
                if (tv != null && tv.Wrap) tv.Wrap.localScale = Vector3.one;
                Flash(tape, 0f, 0.2f, 0.4f);
            });
            After(delay + 2.05f, () => Sound?.Invoke("star-gain", 0f, 0.4f));
        }
    }
}
