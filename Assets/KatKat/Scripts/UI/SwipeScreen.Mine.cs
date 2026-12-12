using System.Collections.Generic;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Modüler Level Art G01 "Maden" (2026-12-12; ChatGPT StoneBurst_Modular_07_G01). Tema mine: ahşap-demir oluk kanalı
    /// (I01 kanal kancalarını ChSprite ile paylaşır), iki kanalı birlikte örten tek kaynak ve tahliye ağzı, boşlukta
    /// dişli (gövde + dönen çark), vana (gövde + kırmızı el çarkı), çelik tıkaç (hp2/hp1), dikey maden kafesi.
    /// Görseller SwipeDraft/modular/G01 altında (yalnız geliştirme/test, TASLAK).
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private const string MnDir = "SwipeDraft/modular/G01/";

        private bool ModularMine => E != null && E.Level.Theme == "mine" && SwipeArt.TemporaryAllowed;

        private static readonly Dictionary<string, Sprite> MnSprites = new Dictionary<string, Sprite>();
        private readonly List<Vector2> _mnMouths = new List<Vector2>();

        private static Sprite MnSprite(string path)
        {
            if (path == null) return null;
            if (MnSprites.TryGetValue(path, out var s) && s != null) return s;
            s = Resources.Load<Sprite>(MnDir + path);
            if (s != null) SwipeArt.MarkDraft();
            return MnSprites[path] = s;
        }

        private Image MnLayer(RectTransform rt, string name, string sprite, float inset)
        {
            var img = UiFactory.Image(name, rt, MnSprite(sprite), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            UiFactory.Stretch(img.rectTransform, inset, inset, inset, inset);
            return img;
        }

        /// <summary>Çelik tıkaç: sağlam hp2, çatlak hp1.</summary>
        private void MnPlug(RectTransform rt, bool cracked) => MnLayer(rt, "Plug", cracked ? "plug/hp1" : "plug/hp2", -_stoneSize * 0.04f);

        /// <summary>Dikey kafes (rt bloğun boyutunda): arka + ön çubuklar.</summary>
        private void MnCage(RectTransform rt)
        {
            MnLayer(rt, "CageBack", "cage/back", -_stoneSize * 0.03f).color = new Color(1f, 1f, 1f, 0.85f);
            MnLayer(rt, "CageBars", "cage/front_bars", -_stoneSize * 0.03f);
        }

        /// <summary>Boşluk dişlisi: gövde, üstünde her dönüşte 90° dönen çark; kalan dönüş rozeti.</summary>
        private void MnGear(RectTransform rt, SwCell cell, int maxG)
        {
            MnLayer(rt, "GearBody", "gear/body", -_stoneSize * 0.12f);
            var wheel = MnLayer(rt, "Gear", "gear/wheel", _stoneSize * 0.06f);
            wheel.rectTransform.localRotation = Quaternion.Euler(0, 0, -90f * (maxG - cell.Hp));
            var gh = UiFactory.Text("Hp", rt, cell.Hp.ToString(), Mathf.RoundToInt(_stoneSize * 0.26f), Color.white, TextAnchor.MiddleCenter);
            Place(gh.rectTransform, _stoneSize * 0.5f, _stoneSize * 0.5f, _stoneSize * 0.4f, _stoneSize * 0.34f);
            if (cell.Key > 1) NumberBadge(rt, cell.Key);
        }

        private readonly List<(Image img, SwPos pos)> _mnValves = new List<(Image, SwPos)>();

        /// <summary>Vana engel hücresinde çizilmez: kanal katmanının altında kalıyordu. Kanalın üstüne MnValveOn koyar.</summary>
        private void MnValve(RectTransform rt) { }

        /// <summary>Kanal parçası vana hücresindeyse dikey vana (kapalı/açık) kanalın üstüne, aynı yere.</summary>
        private void MnValveOn(Image liq)
        {
            var p = liq.rectTransform.anchoredPosition;
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    if (_liquid == null || _liquid[r, c] != null || E.Cells[r, c].Obstacle != SwObstacle.Valve) continue;
                    var q = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                    if ((q - p).sqrMagnitude > 4f) continue;
                    var img = UiFactory.Image("Valve", liq.rectTransform.parent, MnSprite("valve/closed_v"), Color.white);
                    img.raycastTarget = false; img.preserveAspect = true;
                    float s = Layout.Cell * 1.05f;
                    Place(img.rectTransform, p.x, p.y, s, s);
                    _mnValves.Add((img, new SwPos(r, c)));
                }
        }

        /// <summary>Vana açıldıysa (engel kalktı) açık görsel.</summary>
        private void MnRefresh()
        {
            if (!ModularMine) return;
            foreach (var (img, pos) in _mnValves)
                if (img != null && E.Cells[pos.R, pos.C].Obstacle != SwObstacle.Valve) img.sprite = MnSprite("valve/open_v");
        }

        /// <summary>Kaynak/tahliye ağzı iki kanal sütununu birlikte örter: ilk hücrede çizilir, komşu sütunda atlanır.</summary>
        private bool MnMouth(Transform parent, Vector2 p, float cell, bool source)
        {
            float y = source ? p.y + cell * 0.45f : p.y - cell * 0.1f;
            foreach (var q in _mnMouths)
                if (Mathf.Abs(q.y - y) < 1f && Mathf.Abs(q.x - p.x) < cell * 1.6f) return true;
            _mnMouths.Add(new Vector2(p.x, y));
            float P = cell + SwipeLayout.CellGap;
            var img = UiFactory.Image(source ? "Source" : "Outlet", parent, MnSprite(source ? "channel/source" : "channel/drain"), Color.white);
            img.raycastTarget = false; img.preserveAspect = true;
            // Su deposu (kaynak) büyük: kullanıcı 2026-12-12 "su deposu çok küçük".
            if (source) Place(img.rectTransform, p.x + P * 0.5f, y, P * 3.2f, P * 1.9f);
            else Place(img.rectTransform, p.x + P * 0.5f, y, P * 2.1f, P * 1.05f);
            return true;
        }

        private void MnReset() { _mnMouths.Clear(); _mnValves.Clear(); }
    }
}
