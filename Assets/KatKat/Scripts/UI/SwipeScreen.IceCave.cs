using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art I01 "Buz mağarası" (2026-12-12; ChatGPT StoneBurst_Modular_05_I01). Tema icecave:
    /// hücre üstü buz kaplaması (hp2 sağlam, hp1 çatlak), 2×2 kafes = arka + buz kabı (hp3..hp1) + ön çubuklar,
    /// dikey kanal = buzlu altın kanal çerçevesi + iç maske (suyla dolunca maviye döner), T birleşimi, kaynak ve
    /// tahliye ağızları. Görseller SwipeDraft/modular/I01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string IcDir = "SwipeDraft/modular/I01/";

        private bool ModularIceCave => E != null && E.Level.Theme == "icecave" && SwipeArt.TemporaryAllowed;

        private static readonly Dictionary<string, Sprite> IcSprites = new Dictionary<string, Sprite>();

        /// <summary>Kanal parçaları I01 ve G01 (maden) paketlerinde ortak: anahtar → temaya göre görsel.</summary>
        private bool ModularChannel => ModularIceCave || ModularMine || ModularIslands || ModularMill || ModularSand || ModularDam || ModularVolcano;

        private Sprite ChSprite(string key)
        {
            if (ModularMine) return MnSprite(key switch { "mask" => "channel/mask", "frame" => "channel/vertical_fixed", "source" => "channel/source", "drain" => "channel/drain", _ => null });
            return IcSprite(key switch { "mask" => "channel/kanal_mask", "frame" => "channel/kanal_dikey", "source" => "channel/source_mouth", "drain" => "channel/drain_mouth", "t" => "channel/junction", _ => null });
        }

        private static Sprite IcSprite(string path)
        {
            if (path != null && IcSprites.TryGetValue(path, out var s) && s != null) return s;
            s = null;
            if (path == null) return null;
            s = Resources.Load<Sprite>(IcDir + path);
            if (s != null) SwipeArt.MarkDraft();
            return IcSprites[path] = s;
        }

        /// <summary>Buz kaplaması: hücreyi tam örter (paket kenarı yuvarlak kare).</summary>
        private void IcIce(RectTransform rt, bool cracked)
        {
            var ice = UiFactory.Image("Ice", rt, IcSprite(cracked ? "ice/hp1" : "ice/hp2"), new Color(1f, 1f, 1f, 0.85f));
            ice.preserveAspect = true; ice.raycastTarget = false;
            float e = (_crateSize - _stoneSize) * 0.5f + _stoneSize * 0.02f;
            UiFactory.Stretch(ice.rectTransform, -e, -e, -e, -e);
        }

        /// <summary>Kafes 2×2: arka, buz kabı (HP'ye göre), ön çubuklar; rt bloğun boyutunda.</summary>
        private void IcCage(RectTransform rt, int hp, int maxHp)
        {
            void Layer(string name, string sprite, float a = 1f)
            {
                var img = UiFactory.Image(name, rt, IcSprite(sprite), new Color(1f, 1f, 1f, a));
                img.raycastTarget = false; img.preserveAspect = true;
                UiFactory.Stretch(img.rectTransform, -_stoneSize * 0.04f, -_stoneSize * 0.04f, -_stoneSize * 0.04f, -_stoneSize * 0.04f);
            }
            int idx = Mathf.Clamp(Mathf.CeilToInt(hp * 3f / Mathf.Max(1, maxHp)), 1, 3);
            // CAGES17: 1×2 / 2×1 bloklar kendi boyalı setini kullanır (dönmüş kare değil).
            string d = CageOrient(rt);
            if (d != null && IcSprite(d + "back") == null) d = null;
            d ??= "cage/";
            Layer("CageBack", d + "back");
            Layer("CageIce", d + "ice_hp" + idx, 0.9f);
            Layer("CageBars", d + "front_bars");
        }

        /// <summary>Kanal parçası görseli: düz = iç maske (suyla boyanır) + altına buzlu altın çerçeve; T = birleşim.</summary>
        private void IcPipe(Image liq, string pieceName)
        {
            if (pieceName == "straight" || ModularMine) liq.sprite = ChSprite("mask");
            else if (pieceName == "t" && ChSprite("t") != null) liq.sprite = ChSprite("t");
        }

        /// <summary>Düz kanalın çerçevesi: iç maskenin hemen altında, aynı yer ve dönüşte.</summary>
        private void IcPipeFrame(Image liq)
        {
            if (liq.sprite != ChSprite("mask")) return;
            var fr = UiFactory.Image("PipeFrame", liq.rectTransform.parent, ChSprite("frame"), Color.white);
            fr.raycastTarget = false;
            var a = liq.rectTransform; var b = fr.rectTransform;
            b.anchorMin = a.anchorMin; b.anchorMax = a.anchorMax; b.pivot = a.pivot;
            b.anchoredPosition = a.anchoredPosition; b.sizeDelta = a.sizeDelta; b.localRotation = a.localRotation;
            fr.transform.SetSiblingIndex(liq.transform.GetSiblingIndex());
            // İç maske çerçevenin iç açıklığına daralır (çerçeve kenarları ~%13).
            a.sizeDelta = new Vector2(a.sizeDelta.x * (ModularMine ? 0.46f : 0.7f), a.sizeDelta.y);
            // Maden: kanal hep dikey (iki paralel hat yan yana T/artı görünmesin); vana kanalın üstünde.
            if (ModularMine) { a.localRotation = Quaternion.identity; b.localRotation = Quaternion.identity; MnValveOn(liq); }
        }

        /// <summary>Su rengi (iç maske): boşken koyu buz mavisi, doldukça W01 su tonu.</summary>
        private bool IcLiquidTint(Image img, float k)
        {
            if (!ModularChannel) return false;
            if (ModularStoneChannel) { WiTint(img, k); return true; }
            if (img.sprite != null && img.sprite == ChSprite("t")) { img.color = Color.white; return true; }
            if (img.sprite != ChSprite("mask")) return false;
            img.color = Color.Lerp(new Color(0.05f, 0.1f, 0.22f, 0.9f), new Color(0.1f, 0.74f, 0.88f, 1f), k <= 0f ? 0f : 0.4f + 0.6f * k);
            return true;
        }

        /// <summary>Kaynak ağzı (hücrenin üst kenarında) ya da tahliye ağzı (alt kenarında).</summary>
        private void IcMouth(Transform parent, Vector2 p, float cell, bool source)
        {
            if (ModularMine && MnMouth(parent, p, cell, source)) return;
            if (ModularStoneChannel) { WiMouth(parent, p, cell, source); return; }
            var img = UiFactory.Image(source ? "Source" : "Outlet", parent, ChSprite(source ? "source" : "drain"), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            if (source) Place(img.rectTransform, p.x, p.y + cell * 0.1f, cell * 1.1f, cell * 0.95f);
            else Place(img.rectTransform, p.x, p.y - cell * 0.45f, cell * 1.2f, cell * 0.8f);
        }
    }
}
