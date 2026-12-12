using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art K01 "Anahtar kuleleri" (2026-12-12; ChatGPT StoneBurst_Modular_02_K01). Tema keytower:
    /// tahtanın üstünde iki kule (anahtar sütunlarında), numaralı anahtar (1 mor, 2 turkuaz) gölge + parlama + gövde,
    /// kapı = kemerli kasa + iki kanat + kilit + numara plağı, çıkış = kemerli ağız. Kapı açılışı: kilit fırlar, 6 kare
    /// kilit FX'i, kanatlar dış kenarda sabit yatay ölçek 1→0 (420 ms). Konumlar MECHANICS/ASSEMBLY (hücre birimi).
    /// Görseller SwipeDraft/modular/K01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string KtDir = "SwipeDraft/modular/K01/";
        private const float KtTowerY = -1.45f, KtTowerW = 1.7f, KtTowerH = 2.1f;
        private const float KtExitDy = 0.95f, KtExitW = 0.95f, KtExitH = 1.0f; // çıkış ağzı: çıkış hücresinin altında, çerçevenin üstünde

        private bool ModularKeys => E != null && E.Level.Theme == "keytower" && SwipeArt.TemporaryAllowed;
        /// <summary>Kuleler için tahtanın üstünde ayrılan yer (hücre adımı).</summary>
        private float KtExtraTop => -KtTowerY + KtTowerH * 0.5f - 0.5f + 0.1f;
        private float KtExtraBottom => KtExitDy + KtExitH * 0.5f - 0.5f + 0.05f;

        private static readonly Dictionary<string, Sprite> KtSprites = new Dictionary<string, Sprite>();

        private static Sprite KtSprite(string path)
        {
            if (KtSprites.TryGetValue(path, out var s) && s != null) return s;
            s = Resources.Load<Sprite>(KtDir + path);
            if (s != null) SwipeArt.MarkDraft();
            return KtSprites[path] = s;
        }

        /// <summary>Anahtar/kapı/çıkış numarası 1 ya da 2 (paket iki takım içerir).</summary>
        private static int KtN(int key) => key >= 2 ? 2 : 1;

        private Image KtPart(Transform parent, string sprite, float cx, float cy, float w, float h, bool aspect = true)
        {
            var img = UiFactory.Image(System.IO.Path.GetFileName(sprite), parent, KtSprite(sprite), Color.white);
            img.raycastTarget = false;
            img.preserveAspect = aspect;
            Place(img.rectTransform, cx, cy, w, h);
            return img;
        }

        /// <summary>Kuleler: her çıkışın sütununda (anahtar o sütundan iner), tahtanın üstünde, tahtanın altında katmanda.</summary>
        private void BuildKeyTowers()
        {
            if (!ModularKeys) return;
            var L = Layout;
            float P = L.Cell + SwipeLayout.CellGap;
            var o = L.CellCenter(0, 0);
            var under = UiFactory.Rect("KeyTowers", _root);
            UiFactory.Stretch(under);
            under.SetSiblingIndex(Mathf.Min(2, _root.childCount - 1));
            for (int i = 0; i < E.Level.Exits.Count && i < 2; i++)
            {
                int n = i + 1;
                float x = o.x + E.Level.Exits[i].C * P, y = o.y - KtTowerY * P;
                KtPart(under, $"tower/tower_{n}_shadow", x, y - KtTowerH * 0.47f * P, KtTowerW * 1.1f * P, 0.42f * P, false);
                KtPart(under, $"tower/tower_{n}_body", x, y, KtTowerW * P, KtTowerH * P);
            }
        }

        /// <summary>Anahtar hücresi (taş değil): gölge, parlama, gövde. Renk numarayı gösterir.</summary>
        private void KtKey(RectTransform rt, int key)
        {
            int n = KtN(key);
            float s = _stoneSize, cx = s * 0.5f + 0.5f * _tk, cy = s * 0.5f;
            var glow = KtPart(rt, $"key/key_{n}_glow", cx, cy, s * 1.25f, s * 1.25f);
            glow.color = new Color(1f, 1f, 1f, 0.75f);
            KtPart(rt, $"key/key_{n}_shadow", cx, cy - s * 0.3f, s * 0.9f, s * 0.3f, false);
            KtPart(rt, $"key/key_{n}_body", cx, cy, s * 0.92f, s * 0.54f);
        }

        /// <summary>Kapı: kemerli kasa, iki kanat (menteşe dış kenarda), kilit, numara plağı.</summary>
        private void KtDoor(RectTransform rt, int key)
        {
            int n = KtN(key);
            float s = _stoneSize, cx = s * 0.5f + 0.5f * _tk, cy = s * 0.5f;
            KtPart(rt, $"door/door_{n}_shadow", cx, cy - s * 0.46f, s * 1.05f, s * 0.35f, false);
            KtPart(rt, $"door/door_{n}_back", cx, cy, s * 1.06f, s * 1.0f);
            // Kanatlar: pivot dış kenarda, açılışta yatay ölçek 1 → 0.
            // v2 kasa 300×300: kemer açıklığı x 0,2–0,8, y 0,17–0,9; kanat 73×197 (oran 0,37).
            const float lw = 0.27f, lh = 0.72f, ly = -0.07f;
            var l = KtPart(rt, $"door/door_{n}_leaf_left", cx - s * lw * 0.5f, cy + s * ly, s * lw, s * lh, false);
            l.name = "LeafL"; l.rectTransform.pivot = new Vector2(0f, 0.5f); l.rectTransform.anchoredPosition -= new Vector2(s * lw * 0.5f, 0f);
            var r = KtPart(rt, $"door/door_{n}_leaf_right", cx + s * lw * 0.5f, cy + s * ly, s * lw, s * lh, false);
            r.name = "LeafR"; r.rectTransform.pivot = new Vector2(1f, 0.5f); r.rectTransform.anchoredPosition += new Vector2(s * lw * 0.5f, 0f);
            KtPart(rt, $"door/door_{n}_lock", cx, cy - s * 0.06f, s * 0.3f, s * 0.3f).name = "Lock";
        }

        /// <summary>Çıkış ağzı: taşların altında, hücreyi kemerle çevreler (çıkış numarası = sırası).</summary>
        private void KtExit(Transform top, SwPos x, int index)
        {
            int n = index + 1;
            float P = Layout.Cell + SwipeLayout.CellGap;
            var p = Local(x.R, x.C) + new Vector2(0.5f * _tk, 0f);
            float y = p.y - KtExitDy * P;
            KtPart(top, $"exit/exit_{n}_shadow", p.x, y - KtExitH * 0.45f * P, KtExitW * 1.15f * P, 0.3f * P, false);
            KtPart(top, $"exit/exit_{n}_mouth", p.x, y, KtExitW * P, KtExitH * P);
            // Hücrenin alt kenarında aşağı ok: anahtar buradan çıkar.
            var arrow = UiFactory.Image("ExitArrow", top, A6("conveyor_arrow"), new Color(1f, 0.85f, 0.35f, 0.95f));
            arrow.raycastTarget = false; arrow.preserveAspect = true;
            Place(arrow.rectTransform, p.x, p.y - Layout.Cell * 0.42f, Layout.Cell * 0.42f, Layout.Cell * 0.26f);
        }

        /// <summary>Kapı açılışı (MECHANICS): kilit fırlar ve söner (180 ms), kilit FX'i 6 kare × 40 ms, kanatlar katlanır (420 ms).</summary>
        private IEnumerator KtDoorOpen(RectTransform v)
        {
            if (v == null) yield break;
            var lockT = v.Find("Lock") as RectTransform;
            var leafL = v.Find("LeafL") as RectTransform;
            var leafR = v.Find("LeafR") as RectTransform;
            var origin = (Vector2)_fx.InverseTransformPoint(v.position);
            Sfx?.Invoke("crate-armor");
            var fx = UiFactory.Image("UnlockFx", _fx, KtSprite("fx/unlock_00"), Color.white);
            fx.raycastTarget = false; fx.preserveAspect = true;
            Place(fx.rectTransform, origin.x, origin.y, _stoneSize * 1.3f, _stoneSize * 1.3f);
            Vector3 l0 = lockT ? lockT.localScale : Vector3.one;
            yield return Tween(0.24f, t =>
            {
                if (fx) fx.sprite = KtSprite("fx/unlock_0" + Mathf.Min(5, (int)(t * 6f)));
                if (lockT) { lockT.localScale = l0 * (1f + 0.35f * Mathf.Sin(t * Mathf.PI)); lockT.anchoredPosition += new Vector2(0f, _stoneSize * 0.01f); }
                if (lockT) { var im = lockT.GetComponent<Image>(); if (im) im.color = new Color(1f, 1f, 1f, 1f - t); }
            });
            if (fx) UiFactory.Kill(fx.gameObject);
            yield return Tween(0.42f, t =>
            {
                float e = t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f; // easeInOutCubic
                if (leafL) leafL.localScale = new Vector3(1f - e, 1f, 1f);
                if (leafR) leafR.localScale = new Vector3(1f - e, 1f, 1f);
            });
        }
    }
}
