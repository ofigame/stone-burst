using UnityEngine;
using UnityEngine.UI;
using KatKat.Levels;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-21 kullanıcı oyun testi: (1) "alt tahtaya genel roketlerin seçildiği anlaşılmıyor" — tepsi roketi seçilince yuva altın
    /// halkayla atar, roket kalkar, taşlı her satırın solunda roket işareti ve satır boyunca altın bant nefes alır; (2) "taşlar karo
    /// üzerinde hareketli olsun kısıtlı seviyede" — taş yüzü beyaz karonun üstünde hücreye göre farklı evreyle çok hafif süzülür
    /// (±%1.6 P, ±1.5°); buzlu taş kilitli olduğu için kıpırdamaz.
    /// </summary>
    public sealed partial class GlassStage
    {
        private RectTransform _aimLayer;
        private readonly Image[] _aimBands = new Image[H];
        private readonly Image[] _rowAimMarks = new Image[H];
        private Image _aimRing;
        private int _aimSocket;

        private void BuildAim()
        {
            if (_aimLayer) return;
            _aimLayer = UiFactory.Stretch(UiFactory.Rect("RowAim", _top));
            _aimLayer.SetSiblingIndex(_boardHit.GetSiblingIndex());
            for (int r = 0; r < H; r++)
            {
                _aimBands[r] = GlassArt.Box("Band" + r, _aimLayer, GlassArt.A(GlassArt.Gold, 0.2f), 0.16f * P);
                _aimBands[r].raycastTarget = false;
                _rowAimMarks[r] = GlassArt.Pic("Mark" + r, _aimLayer, GlassArt.Sheet("Tray_Rocket"), Color.white);
                _rowAimMarks[r].raycastTarget = false;
            }
            _aimRing = GlassArt.Box("AimRing", _trayNormal, GlassArt.A(GlassArt.Gold, 0.95f), 75f, 8f);
            _aimRing.raycastTarget = false;
            _aimLayer.gameObject.SetActive(false);
            _aimRing.gameObject.SetActive(false);
        }

        private void AmbientAim()
        {
            if (_boardHit == null || _trayNormal == null) return;
            BuildAim();
            bool on = _targeting && _st != null && !_over;
            _aimLayer.gameObject.SetActive(on);
            _aimRing.gameObject.SetActive(on);
            int k = Mathf.Clamp(_aimSocket, 0, 1);
            for (int s = 0; s < 2; s++)
            {
                var rk = _socketRockets[s];
                if (!rk) continue;
                bool lift = on && s == k;
                rk.rectTransform.anchoredPosition = new Vector2(0f, lift ? 10f + 4f * Mathf.Sin(_now * 6f) : 0f);
                rk.rectTransform.localRotation = Quaternion.Euler(0f, 0f, lift ? 12f : 0f);
            }
            if (!on) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_now * 5f);
            var sock = _sockets[k];
            _aimRing.rectTransform.anchorMin = _aimRing.rectTransform.anchorMax = sock.anchorMin;
            _aimRing.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _aimRing.rectTransform.anchoredPosition = sock.anchoredPosition + new Vector2((0.5f - sock.pivot.x) * sock.sizeDelta.x, (0.5f - sock.pivot.y) * sock.sizeDelta.y);
            float ring = 162f + 10f * pulse;
            _aimRing.rectTransform.sizeDelta = new Vector2(ring, ring);
            _aimRing.color = GlassArt.A(GlassArt.Gold, 0.6f + 0.4f * pulse);
            for (int r = 0; r < H; r++)
            {
                int y = r + 1;
                bool any = false;
                for (int x = 1; x <= W; x++) if (_st.Board[GlassRules.Pos(x, y)] != '.') { any = true; break; }
                _aimBands[r].gameObject.SetActive(any);
                _rowAimMarks[r].gameObject.SetActive(any);
                if (!any) continue;
                float cy = OY + (H - y + 0.5f) * P;
                Place(_aimBands[r].rectTransform, OX + W * P * 0.5f, cy, W * P - 6f, P * 0.86f);
                _aimBands[r].color = GlassArt.A(GlassArt.Gold, 0.10f + 0.14f * pulse);
                float nudge = 6f * pulse;
                Place(_rowAimMarks[r].rectTransform, OX * 0.5f + nudge, cy, Mathf.Min(OX * 0.86f, 0.7f * P), Mathf.Min(OX * 0.6f, 0.49f * P));
            }
        }

        /// <summary>Taş yüzü karo üstünde hafifçe süzülür; buzlu, seçili, kasa ve özel taş sabit kalır.</summary>
        private void AmbientStones()
        {
            bool still = _busy || _st == null;
            for (int i = 0; i < N; i++)
            {
                var v = _sv[i];
                if (v?.Face == null || !v.Face) continue;
                var rt = v.Face.rectTransform;
                if (still || _st.Ice[i] || i == _selected || i == _downCell || GlassRules.IsSpecial(v.Kind))
                {
                    rt.anchoredPosition = Vector2.zero;
                    rt.localRotation = Quaternion.identity;
                    continue;
                }
                float ph = i * 1.37f + (i % 7) * 0.61f;
                float t = _now * 1.6f + ph;
                rt.anchoredPosition = new Vector2(0.008f * P * Mathf.Sin(t * 0.7f), 0.016f * P * Mathf.Sin(t));
                rt.localRotation = Quaternion.Euler(0f, 0f, 1.5f * Mathf.Sin(t * 0.83f + 1.1f));
            }
        }
    }
}
