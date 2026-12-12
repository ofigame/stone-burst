using System.Collections;
using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art T01 "Hazine odası" (2026-12-12; ChatGPT StoneBurst_Modular_03_T01). Tema treasure:
    /// hazine sandığı 5 hasar durumu (hp5 sağlam … hp1 çatlak), gölge; vuruşta ölçek 1→1,04→1 ve sarsıntı + kıvılcım;
    /// son vuruşta kilit düşer, 4 açılış karesi, ışık ve altın/mücevher saçılma kareleri. Buzlu kasa buz katmanı kırılınca
    /// 4 kare buz parçası. Sandık motorda tek hücre; görsel hücreden biraz taşar (komşu kasaları örtmeden).
    /// Görseller SwipeDraft/modular/T01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string TrDir = "SwipeDraft/modular/T01/";
        private const float TrChestSize = 1.0f; // hücre boyu cinsinden (FIX16: 300×300 kare, sandık ~%90; kapak boşluğu yok)

        private bool ModularChest => E != null && E.Level.Theme == "treasure" && SwipeArt.TemporaryAllowed;

        private static readonly Dictionary<string, Sprite> TrSprites = new Dictionary<string, Sprite>();

        private static Sprite TrSprite(string path)
        {
            if (TrSprites.TryGetValue(path, out var s) && s != null) return s;
            s = Resources.Load<Sprite>(TrDir + path);
            if (s != null) SwipeArt.MarkDraft();
            return TrSprites[path] = s;
        }

        /// <summary>Sandık hücresi: gölge + hasar durumu resmi (hp, 1..5; motorun HP'si azami değere göre ölçeklenir).</summary>
        private void TrChest(RectTransform rt, int hp, int maxHp)
        {
            float s = _stoneSize, cx = s * 0.5f + 0.5f * _tk, cy = s * 0.5f;
            int idx = Mathf.Clamp(Mathf.CeilToInt(hp * 5f / Mathf.Max(1, maxHp)), 1, 5);
            var sh = UiFactory.Image("ChestShadow", rt, TrSprite("chest/shadow"), Color.white);
            sh.raycastTarget = false; sh.preserveAspect = true;
            Place(sh.rectTransform, cx, cy - s * 0.04f, s * 1.05f, s * 1.05f); // gölge eski 600 px karede
            var img = UiFactory.Image("Chest", rt, TrSprite("chest/hp" + idx), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, cx, cy + s * 0.04f, s * TrChestSize, s * TrChestSize);
        }

        /// <summary>Kare dizisi efekti (FX katmanı): kareler eşit sürede, sonunda söner.</summary>
        private IEnumerator TrFrames(string prefix, int count, float frameSec, Vector2 at, float size)
        {
            var img = UiFactory.Image(prefix, _fx, TrSprite(prefix + "00"), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            Place(img.rectTransform, at.x, at.y, size, size);
            yield return Tween(count * frameSec, t => { if (img) img.sprite = TrSprite(prefix + "0" + Mathf.Min(count - 1, (int)(t * count))); });
            if (img) yield return FadeKill(img, 0.12f);
        }

        /// <summary>Buz katmanı kırılması (buzlu kasa): 4 kare × 65 ms.</summary>
        private void TrIceBreak(Vector2 origin) => Go(TrFrames("crate/ice_break_", 4, 0.065f, origin, _stoneSize * 1.1f));

        /// <summary>Sandık vuruşu (HP kaybı): kıvılcım.</summary>
        private void TrHitSpark(Vector2 origin)
        {
            var sp = UiFactory.Image("Spark", _fx, TrSprite("fx/hit_spark"), Color.white);
            sp.raycastTarget = false; sp.preserveAspect = true;
            Place(sp.rectTransform, origin.x, origin.y + _stoneSize * 0.2f, _stoneSize * 0.7f, _stoneSize * 0.55f);
            Go(FadeKill(sp, 0.12f));
        }

        /// <summary>Son vuruş (MECHANICS): sarsıntı 180 ms → açılış kareleri 4 × 105 ms → ışık + altın/mücevher saçılma 5 × 80 ms.</summary>
        private IEnumerator TrChestOpen(RectTransform v)
        {
            if (v == null) yield break;
            var origin = (Vector2)_fx.InverseTransformPoint(v.position);
            var chest = v.Find("Chest")?.GetComponent<Image>();
            var basePos = chest ? chest.rectTransform.anchoredPosition : Vector2.zero;
            yield return Tween(0.18f, t => { if (chest) chest.rectTransform.anchoredPosition = basePos + new Vector2(Mathf.Sin(t * Mathf.PI * 6f) * _stoneSize * 0.035f * (1f - t), 0f); });
            Sfx?.Invoke("crate-break");
            for (int i = 0; i < 4; i++)
            {
                if (chest) chest.sprite = TrSprite("chest/open_0" + i);
                yield return Wait(0.105f);
            }
            var light = UiFactory.Image("Light", _fx, TrSprite("fx/burst"), new Color(1f, 1f, 1f, 0.9f));
            light.raycastTarget = false; light.preserveAspect = true;
            Place(light.rectTransform, origin.x, origin.y + _stoneSize * 0.25f, _stoneSize * 1.6f, _stoneSize * 1.35f);
            Go(FadeKill(light, 0.5f));
            yield return TrFrames("chest/reward_fx_", 5, 0.08f, origin + new Vector2(0f, _stoneSize * 0.3f), _stoneSize * 1.3f);
        }
    }
}
