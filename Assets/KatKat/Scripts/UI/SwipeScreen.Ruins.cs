using System.Collections.Generic;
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
        // Bekleyen kapı ve çıkış yuvası canlı (kullanıcı 2026-12-13: "anahtarı o deliğe getirmemiz gerektiği belli olsun,
        // bekleyen kapı hareketli olsun"); anahtar yuvaya inince kapı büyür, anahtar kapıya uçar, kapı kalkar.
        private Image _mtDoorBody, _mtDoorGlow, _mtSlotGlow;
        private readonly List<Image> _mtChevrons = new List<Image>();
        private Vector2 _mtExitAt, _mtExitCell;
        private bool _mtDoorGrow, _mtKeyIn;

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
            float e = _stoneSize * 0.06f;
            var gl = UiFactory.Image("DoorGlow", rt, UiArt.Circle, new Color(1f, 0.8f, 0.35f, 0f));
            gl.raycastTarget = false;
            UiFactory.Stretch(gl.rectTransform, -e * 5f, -e * 5f, -e * 5f, -e * 5f);
            var d = UiFactory.Image("DoorBody", rt, MtSprite("door/closed"), Color.white);
            d.raycastTarget = false; d.preserveAspect = true;
            UiFactory.Stretch(d.rectTransform, -e, -e, -e, -e);
            _mtDoorBody = d; _mtDoorGlow = gl;
        }

        private void MtExit(Transform top, SwPos x)
        {
            float P = Layout.Cell + SwipeLayout.CellGap;
            var p = Local(x.R, x.C) + new Vector2(0.5f * _tk, 0f);
            var sg = UiFactory.Image("ExitSlotGlow", top, UiArt.Circle, new Color(1f, 0.85f, 0.35f, 0.5f));
            sg.raycastTarget = false;
            Place(sg.rectTransform, p.x, p.y - P * 0.95f, P * 1.35f, P * 1.35f);
            _mtSlotGlow = sg;
            MtImg(top, "ExitSlot", "exit/empty", p.x, p.y - P * 0.95f, P * 0.85f, P * 0.85f);
            _mtExitAt = p + new Vector2(0f, -P * 0.95f); _mtExitCell = p;
            // Yuvaya doğru akan üç ok (aşağı kayar, söner): anahtar buraya iner.
            _mtChevrons.Clear();
            for (int i = 0; i < 3; i++)
            {
                var arrow = UiFactory.Image("ExitArrow", top, A6("conveyor_arrow"), new Color(1f, 0.85f, 0.35f, 0.95f));
                arrow.raycastTarget = false; arrow.preserveAspect = true;
                Place(arrow.rectTransform, p.x, p.y, Layout.Cell * 0.55f, Layout.Cell * 0.34f);
                _mtChevrons.Add(arrow);
            }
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
            // Anahtar uçuşu varsa sırayı bekle: kapı büyür, anahtar girer, kapı açılır ve kalkar.
            for (float w = 0f; !_mtDoorGrow && w < 2.5f; w += Time.deltaTime) yield return null;
            v.SetAsLastSibling();
            body.rectTransform.localRotation = Quaternion.identity;
            yield return Tween(0.3f, t => { if (v) v.localScale = Vector3.one * Mathf.Lerp(1f, 1.35f, EaseOut(t)); if (_mtDoorGlow) _mtDoorGlow.color = new Color(1f, 0.85f, 0.4f, 0.6f * t); });
            for (float w = 0f; !_mtKeyIn && w < 2.5f; w += Time.deltaTime) yield return null;
            Sfx?.Invoke("crate-armor");
            yield return Tween(0.15f, t => { if (v) v.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(t * 60f) * 6f * (1f - t)); });
            yield return Tween(0.4f, t => { if (body) body.sprite = MtSprite("door/open_" + Mathf.Min(3, (int)(t * 4f))); });
            var at = (Vector2)_fx.InverseTransformPoint(v.position);
            var flash = UiFactory.Image("DoorFlash", _fx, UiArt.Circle, new Color(1f, 0.97f, 0.85f, 1f));
            flash.raycastTarget = false;
            Place(flash.rectTransform, at.x, at.y, Layout.Cell * 1.6f, Layout.Cell * 1.6f);
            Go(FlashFx(flash, 0.35f));
            for (int i = 0; i < 10; i++) { float a = i / 10f * Mathf.PI * 2f; Puff(at, new Color(0.85f, 0.75f, 0.6f, 0.8f), _stoneSize * 0.4f, 0.5f, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Layout.Cell * 1.2f); }
            yield return Tween(0.35f, t => { if (v) v.localScale = Vector3.one * Mathf.Lerp(1.35f, 1.9f, t); if (body) body.color = new Color(1f, 1f, 1f, 1f - t); if (_mtDoorGlow) _mtDoorGlow.color = new Color(1f, 0.85f, 0.4f, 0.6f * (1f - t)); });
        }

        private void MtTick(float dt)
        {
            if (!ModularRuins) return;
            _mtT += dt;
            if (_mtGlow) _mtGlow.color = new Color(1f, 1f, 1f, 0.55f + 0.45f * Mathf.Sin(_mtT * 4f));
            if (ReducedMotion) return;
            float P = Layout.Cell + SwipeLayout.CellGap;
            for (int i = 0; i < _mtChevrons.Count; i++)
            {
                var a = _mtChevrons[i];
                if (!a) continue;
                float u = Mathf.Repeat(_mtT * 0.9f + i / 3f, 1f);
                a.rectTransform.anchoredPosition = _mtExitCell + new Vector2(0f, Mathf.Lerp(P * 0.05f, -P * 0.75f, u));
                a.color = new Color(1f, 0.85f, 0.35f, Mathf.Sin(u * Mathf.PI) * 0.95f);
            }
            if (_mtSlotGlow) { float k = 0.5f + 0.5f * Mathf.Sin(_mtT * 4.5f); _mtSlotGlow.color = new Color(1f, 0.85f, 0.35f, 0.25f + 0.4f * k); _mtSlotGlow.rectTransform.localScale = Vector3.one * (0.9f + 0.2f * k); }
            // Bekleyen kapı: altın ışık nabzı, 2,4 sn'de bir kilit sallanır (anahtar bekliyor).
            if (_mtDoorGlow && !_mtDoorGrow) _mtDoorGlow.color = new Color(1f, 0.8f, 0.35f, 0.2f + 0.25f * (0.5f + 0.5f * Mathf.Sin(_mtT * 3f)));
            if (_mtDoorBody && !_mtDoorGrow)
            {
                float ph = Mathf.Repeat(_mtT, 2.4f);
                _mtDoorBody.rectTransform.localRotation = Quaternion.Euler(0, 0, ph < 0.4f ? Mathf.Sin(ph * 40f) * 5f * (1f - ph / 0.4f) : 0f);
                _mtDoorBody.rectTransform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(_mtT * 3f));
            }
        }

        /// <summary>Anahtar yuvaya iner (ışık), kapı büyür, anahtar ışık iziyle kapıya uçar ve içine girer.</summary>
        private IEnumerator MtKeyToDoor(RectTransform v, Vector2 door)
        {
            _mtDoorGrow = false; _mtKeyIn = false;
            if (v == null) { _mtDoorGrow = _mtKeyIn = true; yield break; }
            ToFx(v);
            Vector2 from = v.anchoredPosition, slot = _mtExitAt + new Vector2(Layout.Grid.X, Layout.Grid.Y);
            Sfx?.Invoke("goal-collect");
            yield return Tween(0.35f, t => { if (v) { v.anchoredPosition = Vector2.Lerp(from, slot, t * t); v.localScale = Vector3.one * Mathf.Lerp(1f, 0.8f, t); } });
            Go(RingFx(slot, new Color(1f, 0.85f, 0.35f, 1f), Layout.Cell * 0.7f, 2.6f, 0.4f));
            for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.PI * 2f; Puff(slot, new Color(1f, 0.9f, 0.5f, 0.95f), _stoneSize * 0.22f, 0.4f, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Layout.Cell); }
            HapticLevel(1);
            yield return Tween(0.15f, t => { if (v) v.localRotation = Quaternion.Euler(0, 0, -90f * t); }); // anahtar yuvada döner: kilit açıldı
            _mtDoorGrow = true;
            yield return Wait(0.3f);
            var ctrl = (slot + door) * 0.5f + new Vector2(0f, Layout.Cell * 2.2f);
            float last = 0f;
            yield return Tween(0.6f, t =>
            {
                if (!v) return;
                float k = t * t * (3f - 2f * t);
                v.anchoredPosition = (1 - k) * (1 - k) * slot + 2 * (1 - k) * k * ctrl + k * k * door;
                v.localRotation = Quaternion.Euler(0, 0, -90f + 450f * k);
                v.localScale = Vector3.one * Mathf.Lerp(0.8f, 1.15f, Mathf.Sin(k * Mathf.PI)) ;
                if (t - last > 0.05f) { last = t; Puff(v.anchoredPosition, new Color(1f, 0.92f, 0.55f, 0.9f), _stoneSize * 0.3f, 0.4f, Vector2.zero); }
            });
            Sfx?.Invoke("star-gain");
            Go(RingFx(door, new Color(1f, 0.95f, 0.7f, 1f), Layout.Cell * 0.8f, 3f, 0.4f));
            _mtKeyIn = true;
            yield return Tween(0.15f, t => { if (v) { v.localScale = Vector3.one * Mathf.Lerp(1f, 0.2f, t); SetAlpha(v, 1f - t); } });
            if (v) UiFactory.Kill(v.gameObject);
        }
    }
}
