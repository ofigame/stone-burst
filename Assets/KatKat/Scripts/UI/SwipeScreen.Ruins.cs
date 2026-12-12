using System.Collections;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art M01 "Açılan antik harabe" (2026-12-12; ChatGPT StoneBurst_Modular_12_M01). Tema ruins:
    /// altın anahtar (gövde + nabız atan parlama), taş kapı (kapalı görselde kilit gömülü; açılış 4 kare × 100 ms),
    /// çıkış yuvası (boş), tapınak odasının üstünde taş alınlık, yanlarda meşale ve kırık sütun. 2. aşamada tahta
    /// genişlerken iki taş duvar paneli dışa kayar ve toz (4 kare) oynar. Görseller SwipeDraft/modular/M01 altında
    /// (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string MtDir = "SwipeDraft/modular/M01/";

        private bool ModularRuins => E != null && E.Level.Theme == "ruins" && SwipeArt.TemporaryAllowed;

        private Image _mtGlow;
        private float _mtT;

        private Sprite MtSprite(string path)
        {
            return WiSprite(path); // önbellek + MarkDraft; klasör temaya göre (MtDir)
        }

        private Image MtImg(Transform parent, string name, string sprite, float cx, float cy, float w, float h)
        {
            var img = UiFactory.Image(name, parent, MtSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        private void MtKey(RectTransform rt)
        {
            float e = _stoneSize * 0.08f;
            _mtGlow = UiFactory.Image("KeyGlow", rt, MtSprite("key/glow"), Color.white);
            _mtGlow.raycastTarget = false; _mtGlow.preserveAspect = true;
            UiFactory.Stretch(_mtGlow.rectTransform, -e * 2f, -e * 2f, -e * 2f, -e * 2f);
            var k = UiFactory.Image("Key", rt, MtSprite("key/body"), Color.white);
            k.raycastTarget = false; k.preserveAspect = true;
            UiFactory.Stretch(k.rectTransform, e, e, e, e);
        }

        private void MtDoor(RectTransform rt)
        {
            var d = UiFactory.Image("DoorBody", rt, MtSprite("door/closed"), Color.white);
            d.raycastTarget = false; d.preserveAspect = true;
            float e = _stoneSize * 0.06f;
            UiFactory.Stretch(d.rectTransform, -e, -e, -e, -e);
        }

        private void MtExit(Transform top, SwPos x)
        {
            float P = Layout.Cell + SwipeLayout.CellGap;
            var p = Local(x.R, x.C) + new Vector2(0.5f * _tk, 0f);
            MtImg(top, "ExitSlot", "exit/empty", p.x, p.y - P * 0.95f, P * 0.85f, P * 0.85f);
            var arrow = UiFactory.Image("ExitArrow", top, A6("conveyor_arrow"), new Color(1f, 0.85f, 0.35f, 0.95f));
            arrow.raycastTarget = false; arrow.preserveAspect = true;
            Place(arrow.rectTransform, p.x, p.y - Layout.Cell * 0.42f, Layout.Cell * 0.42f, Layout.Cell * 0.26f);
        }

        /// <summary>Alınlık, meşaleler, kırık sütunlar; 2. aşamada dışa kayan duvar panelleri ve toz.</summary>
        private void BuildRuins()
        {
            _mtT = 0f;
            if (!ModularRuins) return;
            float P = Layout.Cell + SwipeLayout.CellGap;
            var root = UiFactory.Rect("Ruins", _root);
            UiFactory.Stretch(root);
            // Tapınak odası (üst 3 sütun) tahta ortasında: alınlık onun üstünde.
            var g = Layout.Grid;
            MtImg(root, "Pediment", "door/pediment", g.CenterX, g.YMax + P * 0.55f, P * 4.2f, P * 1.26f);
            bool wide = E.Phase > 0;
            float side = wide ? g.W * 0.5f + P * 0.55f : P * 3.2f; // 1. aşama: 5 hücrelik odanın çerçevesi dışında
            float ty = wide ? g.Y + P * 1.0f : g.YMax - P * 1.0f;
            MtImg(root, "TorchL", "decor/torch", g.CenterX - side, ty, P * 0.7f, P * 1.4f);
            MtImg(root, "TorchR", "decor/torch", g.CenterX + side, ty, P * 0.7f, P * 1.4f);
            if (!wide)
            {
                MtImg(root, "ColumnL", "decor/broken_column", g.CenterX - P * 2.6f, g.Y + P * 1.2f, P * 0.9f, P * 1.8f);
                var cr = MtImg(root, "ColumnR", "decor/broken_column", g.CenterX + P * 2.6f, g.Y + P * 1.2f, P * 0.9f, P * 1.8f);
                cr.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
                return;
            }
            if (ReducedMotion) return;
            // 2. aşama açılışı: iki duvar paneli tahtanın üstünde başlar, dışa kayar; toz 4 kare × 100 ms.
            float pw = P * 3.5f, ph = P * 3.0f, cy = g.Y + P * 1.6f;
            var l = MtImg(root, "RevealL", "reveal/left", g.CenterX - pw * 0.5f, cy, pw, ph);
            var r = MtImg(root, "RevealR", "reveal/right", g.CenterX + pw * 0.5f, cy, pw, ph);
            var dust = MtImg(root, "RevealDust", "reveal/dust_0", g.CenterX, cy, P * 4f, P * 4f);
            StartCoroutine(MtReveal(l, r, dust, pw));
        }

        private IEnumerator MtReveal(Image l, Image r, Image dust, float pw)
        {
            Vector2 l0 = l.rectTransform.anchoredPosition, r0 = r.rectTransform.anchoredPosition;
            yield return Tween(0.45f, t =>
            {
                float e = 1f - Mathf.Pow(1f - t, 3f); // OutCubic
                if (l) { l.rectTransform.anchoredPosition = l0 - new Vector2(pw * 1.2f * e, 0f); l.color = new Color(1f, 1f, 1f, 1f - e * e); }
                if (r) { r.rectTransform.anchoredPosition = r0 + new Vector2(pw * 1.2f * e, 0f); r.color = new Color(1f, 1f, 1f, 1f - e * e); }
                if (dust) { dust.sprite = MtSprite("reveal/dust_" + Mathf.Min(3, (int)(t * 4f))); dust.color = new Color(1f, 1f, 1f, 1f - t * 0.6f); }
            });
            if (l) UiFactory.Kill(l.gameObject);
            if (r) UiFactory.Kill(r.gameObject);
            if (dust) UiFactory.Kill(dust.gameObject);
        }

        /// <summary>Kapı açılışı: 4 kare × 100 ms (son kare açık kapı), sonra söner.</summary>
        private IEnumerator MtDoorOpen(RectTransform v)
        {
            if (v == null) yield break;
            var body = v.Find("DoorBody")?.GetComponent<Image>();
            if (body == null) yield break;
            Sfx?.Invoke("crate-armor");
            yield return Tween(0.4f, t => { if (body) body.sprite = MtSprite("door/open_" + Mathf.Min(3, (int)(t * 4f))); });
            yield return Tween(0.2f, t => { if (body) body.color = new Color(1f, 1f, 1f, 1f - t); });
        }

        private void MtTick(float dt)
        {
            if (!ModularRuins || !_mtGlow) return;
            _mtT += dt;
            _mtGlow.color = new Color(1f, 1f, 1f, 0.55f + 0.45f * Mathf.Sin(_mtT * 4f));
        }
    }
}
