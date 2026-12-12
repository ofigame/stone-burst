using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art W02 "Şelale adaları" (2026-12-12; ChatGPT StoneBurst_Modular_08_W02). Tema islands:
    /// taş oluk kanal (düz/köşe/T çerçeve + aynı biçimde iç maske; maske suyla boyanır), adalar arası boşlukta
    /// akan şelale (4 kare × 80 ms) ve dipte köpük, adaların alt kenarına asılı kaya kütlesi (sol/orta/sağ),
    /// kaynak ve tahliye ağızları. Görseller SwipeDraft/modular/W02 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string WiDir = "SwipeDraft/modular/W02/";

        private bool ModularIslands => E != null && E.Level.Theme == "islands" && SwipeArt.TemporaryAllowed;

        private static readonly Dictionary<string, Sprite> WiSprites = new Dictionary<string, Sprite>();
        private readonly List<Image> _wiFalls = new List<Image>();
        private float _wiFallT;

        /// <summary>Maskeli taş/ahşap oluk kanalı (W02 adalar, W03 değirmen): aynı kancalar, tema klasörü farklı.</summary>
        private bool ModularStoneChannel => ModularIslands || ModularMill || ModularSand || ModularDam || ModularVolcano;

        private Sprite WiSprite(string path)
        {
            if (path == null) return null;
            string full = (ModularMill ? MlDir : ModularSand ? SdDir : ModularDam ? DmDir : ModularRuins ? MtDir : ModularCrystal ? CrDir : ModularVolcano ? LvDir : ModularPortal ? PtDir : WiDir) + path;
            if (WiSprites.TryGetValue(full, out var s) && s != null) return s;
            s = Resources.Load<Sprite>(full);
            if (s != null) SwipeArt.MarkDraft();
            return WiSprites[full] = s;
        }

        private string WiPiece(string pieceName) => ModularDam ? "vertical" : pieceName == "corner" ? "corner" : pieceName == "t" || pieceName == "cross" ? (ModularMill || ModularSand ? "t" : "tee") : "vertical";

        /// <summary>Kanal: iç maske parçanın biçiminde (düz/köşe/T); boşlukta dikey akışta şelale.</summary>
        private void WiPipe(Image liq, string pieceName, bool fall)
        {
            if (fall) { liq.sprite = WiSprite("waterfall/flow_0"); liq.name = "WiFall"; _wiFalls.Add(liq); return; }
            liq.sprite = WiSprite((ModularSand ? "sand/" + WiPiece(pieceName) : "channel/" + WiPiece(pieceName) + "_mask"));
            liq.name = "WiMask:" + WiPiece(pieceName);
        }

        /// <summary>Taş oluk çerçevesi maskenin altında, aynı yer, boy ve dönüşte; hücreyi tam örter.</summary>
        private void WiPipeFrame(Image liq)
        {
            var a = liq.rectTransform;
            float s = Layout.Cell * 1.04f;
            a.sizeDelta = new Vector2(s, s);
            if (liq.name == "WiFall") { a.localRotation = Quaternion.identity; return; }
            string piece = liq.name.Substring("WiMask:".Length);
            // W03 köşe parçası K/D ağızlı (motor tabanı G/D): 90° saat yönünde düzeltilir.
            if ((ModularMill || ModularSand) && piece == "corner") a.localRotation *= Quaternion.Euler(0f, 0f, -90f);
            if (ModularSand) return; // kum: doku parçanın kendisi, çerçeve yok
            if (ModularMill) MlValveOn(liq);
            var fr = UiFactory.Image("PipeFrame", a.parent, WiSprite("channel/" + piece), Color.white);
            fr.raycastTarget = false;
            var b = fr.rectTransform;
            b.anchorMin = a.anchorMin; b.anchorMax = a.anchorMax; b.pivot = a.pivot;
            b.anchoredPosition = a.anchoredPosition; b.sizeDelta = a.sizeDelta; b.localRotation = a.localRotation;
            fr.transform.SetSiblingIndex(liq.transform.GetSiblingIndex());
        }

        /// <summary>Su: maske boşken saydam, doldukça su mavisi; şelale suyla görünür.</summary>
        private void WiTint(Image img, float k)
        {
            if (ModularSand) { img.color = new Color(1f, 1f, 1f, k <= 0f ? 0.18f : 0.55f + 0.45f * k); return; }
            if (img.name == "WiFall") { img.color = new Color(1f, 1f, 1f, k > 0f ? 0.95f : 0f); return; } // su yokken şelale yok (kullanıcı 2026-12-12)
            img.color = Color.Lerp(new Color(0.3f, 0.5f, 0.75f, 0f), new Color(0.25f, 0.75f, 1f, 0.85f), k <= 0f ? 0f : 0.45f + 0.55f * k);
        }

        private void WiMouth(Transform parent, Vector2 p, float cell, bool source)
        {
            if (ModularMill && !source) { MlPool(parent, p, cell); return; }
            if (ModularSand) { SdMouth(parent, p, cell, source); return; }
            if (ModularDam) { DmMouth(parent, p, cell, source); return; }
            if (ModularVolcano) { LvMouth(parent, p, cell, source); return; }
            var img = UiFactory.Image(source ? "Source" : "Outlet", parent, WiSprite(source ? "channel/source" : "channel/drain"), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            if (source) Place(img.rectTransform, p.x, p.y + cell * 0.2f, cell * 1.35f, cell * 1.35f);
            else Place(img.rectTransform, p.x, p.y - cell * 0.55f, cell * 1.3f, cell * 1.3f);
        }

        /// <summary>Adaların altına asılı kaya kütlesi: altı boş (oyuk değil) her hücrenin altında, uçlarda sol/sağ parça.</summary>
        private void BuildIslands()
        {
            _wiFallT = 0f;
            if (!ModularIslands) return;
            var L = Layout;
            float P = L.Cell + SwipeLayout.CellGap;
            var root = UiFactory.Rect("Islands", _root);
            UiFactory.Stretch(root);
            root.SetSiblingIndex(Mathf.Min(2, _root.childCount - 1));
            bool On(int r, int c) => r >= 0 && r < E.Rows && c >= 0 && c < E.Cols && !E.IsVoid(r, c);
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    if (!On(r, c) || On(r + 1, c)) continue;
                    // Altı yalnız tek satırlık oyuksa (altında yine ada) kütle yok.
                    if (On(r + 2, c) && r + 1 < E.Rows) continue;
                    bool l = On(r, c - 1) && !On(r + 1, c - 1), rr = On(r, c + 1) && !On(r + 1, c + 1);
                    string part = !l && rr ? "island/left" : l && !rr ? "island/right" : "island/middle";
                    var (x, y) = L.CellCenter(c, r);
                    var img = UiFactory.Image("Rock", root, WiSprite(part), Color.white);
                    img.raycastTarget = false;
                    Place(img.rectTransform, x, y - P * 0.5f - P * 0.38f, P * 1.02f, P * 1.02f);
                }
        }

        private void WiTick(float dt)
        {
            if (_wiFalls.Count == 0 || !ModularIslands) return;
            _wiFallT += dt;
            var spr = WiSprite("waterfall/flow_" + (Mathf.FloorToInt(_wiFallT / 0.08f) % 4));
            foreach (var f in _wiFalls) if (f) f.sprite = spr;
        }

        private void WiReset() => _wiFalls.Clear();
    }
}
