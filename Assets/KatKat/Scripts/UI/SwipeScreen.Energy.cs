using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art E01 "Enerji santrali" (2026-12-12; ChatGPT StoneBurst_Modular_06_E01). Tema powerplant:
    /// enerji tüpü boş/şarjlı, enerji kapısı (kapalı + 4 açılış karesi), dikey 1×2 kafes (arka + ön çubuk), ortadaki
    /// boşlukta 3×3 jeneratör (layout.json: merkez c5 r6), üstünde dönen rotor ve 4 gösterge ışığı (dolan enerji sayısı).
    /// Dört enerji dolunca rotor sürekli döner (360°/900 ms). Ark/ışık FX'lerinin alfası pakette bozuk: kullanılmadı.
    /// Görseller SwipeDraft/modular/E01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string EnDir = "SwipeDraft/modular/E01/";
        private static readonly Vector2 EnGenCenter = new Vector2(5f, 6f); // (c, r) hücre birimi
        private const float EnGenSize = 3f;

        private bool ModularEnergy => E != null && E.Level.Theme == "powerplant" && SwipeArt.TemporaryAllowed;

        private static readonly Dictionary<string, Sprite> EnSprites = new Dictionary<string, Sprite>();
        private readonly List<Image> _enLights = new List<Image>();
        private RectTransform _enRotor;
        private Image _enArc, _enArc2, _enGlow;
        private float _enArcT;
        private float _enSpin;

        private static Sprite EnSprite(string path)
        {
            if (EnSprites.TryGetValue(path, out var s) && s != null) return s;
            s = Resources.Load<Sprite>(EnDir + path);
            if (s != null) SwipeArt.MarkDraft();
            return EnSprites[path] = s;
        }

        private Image EnPart(Transform parent, string sprite, float cx, float cy, float w, float h, bool aspect = true)
        {
            var img = UiFactory.Image(System.IO.Path.GetFileName(sprite), parent, EnSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = aspect;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        /// <summary>Enerji tüpü hücresi: sağlamken boş tüp, hasar almışsa şarjlı.</summary>
        private void EnTube(RectTransform rt, int hp, int maxHp)
        {
            float s = _stoneSize, cx = s * 0.5f + 0.5f * _tk, cy = s * 0.5f;
            var glow = EnPart(rt, "energy/glow", cx, cy, s * 1.3f, s * 1.3f);
            glow.color = new Color(1f, 1f, 1f, hp < maxHp ? 0.8f : 0.35f);
            EnPart(rt, hp < maxHp ? "energy/charged" : "energy/empty", cx, cy, s * 1.08f, s * 1.08f);
        }

        /// <summary>Enerji kapısı (kapalı kalkan).</summary>
        private void EnDoor(RectTransform rt)
        {
            float s = _stoneSize, cx = s * 0.5f + 0.5f * _tk, cy = s * 0.5f;
            EnPart(rt, "door/closed", cx, cy, s * 1.08f, s * 1.08f).name = "EnDoor";
        }

        /// <summary>Dikey kafes (rt bloğun boyutunda): arka + ön çubuklar.</summary>
        private void EnCage(RectTransform rt)
        {
            string d = CageOrient(rt);
            if (d != null && EnSprite(d + "back") == null) d = null;
            d ??= "cage/";
            foreach (var (n, sp) in new[] { ("CageBack", d + "back"), ("CageBars", d + "front_bars") })
            {
                var img = UiFactory.Image(n, rt, EnSprite(sp), Color.white);
                img.raycastTarget = false; img.preserveAspect = true;
                UiFactory.Stretch(img.rectTransform, -_stoneSize * 0.03f, -_stoneSize * 0.03f, -_stoneSize * 0.03f, -_stoneSize * 0.03f);
            }
        }

        /// <summary>Jeneratör (tahtanın altı), rotor ve göstergeler (taşların üstü katmanında).</summary>
        private void BuildGenerator()
        {
            _enLights.Clear(); _enRotor = null; _enArc = null; _enArc2 = null; _enGlow = null;
            if (!ModularEnergy) return;
            var L = Layout;
            float P = L.Cell + SwipeLayout.CellGap;
            var o = L.CellCenter(0, 0);
            Vector2 At(float x, float y) => new Vector2(o.x + x * P, o.y - y * P);
            var under = UiFactory.Rect("Generator", _root);
            UiFactory.Stretch(under);
            under.SetSiblingIndex(Mathf.Min(3, _root.childCount - 1));
            var g = At(EnGenCenter.x, EnGenCenter.y);
            EnPart(under, "generator/body", g.x, g.y, EnGenSize * P, EnGenSize * P);
            var over = UiFactory.Rect("GeneratorOver", _root);
            UiFactory.Stretch(over);
            var rot = EnPart(over, "generator/rotor", g.x, g.y + 0.12f * P, 0.95f * P, 0.95f * P);
            _enRotor = rot.rectTransform;
            // Ark (FIX16 generator/arc_0..3, 65 ms döngü): enerji doldukça parlar.
            _enGlow = UiFactory.Image("GenGlow", over, UiArt.Circle, new Color(0.75f, 0.4f, 1f, 0f));
            _enGlow.raycastTarget = false;
            Place(_enGlow.rectTransform, g.x, g.y + 0.12f * P, 1.3f * P, 1.3f * P);
            _enGlow.transform.SetSiblingIndex(rot.transform.GetSiblingIndex());
            _enArc = EnPart(over, "generator/arc_0", g.x, g.y + 0.12f * P, 1.5f * P, 1.5f * P);
            _enArc.color = new Color(1f, 0.85f, 1f, 0f);
            _enArc2 = EnPart(over, "generator/arc_2", g.x, g.y + 0.12f * P, 1.3f * P, 1.3f * P);
            _enArc2.color = new Color(1f, 0.85f, 1f, 0f);
            for (int i = 0; i < 4; i++)
            {
                var p = At(EnGenCenter.x - 0.6f + i * 0.4f, EnGenCenter.y + 1.15f);
                _enLights.Add(EnPart(over, "generator/indicator_off", p.x, p.y, 0.3f * P, 0.3f * P));
            }
            EnTick(0f);
        }

        /// <summary>Gösterge ışıkları = dolan enerji sayısı; dördü dolunca rotor döner.</summary>
        private void EnTick(float dt)
        {
            if (!ModularEnergy || _enLights.Count == 0) return;
            int done = 0, total = 0;
            foreach (var gl in E.Goals) if (gl.Kind == SwGoalKind.Energy) { total += gl.Target; done += gl.Target - gl.Remaining; }
            int lit = total <= 0 ? 0 : Mathf.RoundToInt(done * 4f / total);
            for (int i = 0; i < _enLights.Count; i++)
                if (_enLights[i]) _enLights[i].sprite = EnSprite(i < lit ? "generator/indicator_on" : "generator/indicator_off");
            // Rotor hep döner (mekanizma canlı görünsün, kullanıcı 2026-12-12); enerji doldukça hızlanır.
            if (_enRotor) { _enSpin += dt * (40f + 90f * lit); _enRotor.localRotation = Quaternion.Euler(0, 0, -_enSpin); }
            if (_enArc)
            {
                _enArcT += dt;
                _enArc.sprite = EnSprite("generator/arc_" + (Mathf.FloorToInt(_enArcT / 0.065f) % 4));
                float flick = Mathf.PerlinNoise(_enArcT * 9f, 0.3f);
                float a = lit <= 0 ? 0f : Mathf.Clamp01(0.55f + lit * 0.12f) * (0.55f + 0.45f * flick);
                _enArc.color = new Color(1f, 0.85f, 1f, a);
                _enArc.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Floor(_enArcT / 0.26f) * 97f);
                if (_enArc2)
                {
                    _enArc2.sprite = EnSprite("generator/arc_" + ((Mathf.FloorToInt(_enArcT / 0.065f) + 2) % 4));
                    _enArc2.color = new Color(1f, 0.85f, 1f, lit < 2 ? 0f : a * (1f - flick * 0.6f));
                    _enArc2.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f + Mathf.Floor(_enArcT / 0.2f) * 131f);
                }
                if (_enGlow)
                {
                    float gs = 1f + 0.08f * Mathf.Sin(_enArcT * 6f);
                    _enGlow.rectTransform.localScale = new Vector3(gs, gs, 1f);
                    _enGlow.color = new Color(0.75f, 0.4f, 1f, lit * 0.07f * (0.7f + 0.3f * flick));
                }
            }
        }

        /// <summary>Enerji kapısı açılışı: 4 kare × 90 ms.</summary>
        private IEnumerator EnDoorOpen(RectTransform v)
        {
            var img = v ? v.Find("EnDoor")?.GetComponent<Image>() : null;
            if (img == null) yield break;
            for (int i = 0; i < 4; i++) { if (img) img.sprite = EnSprite("door/open_" + i); yield return Wait(0.09f); }
        }
    }
}
