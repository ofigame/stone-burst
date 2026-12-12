using System.Collections.Generic;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Level Art aileleri (2026-12-12): maskeli tahtada su sunumu (K3) ve boşluk mekanizmaları. Kanal oynanabilir hücrede karo
    /// altında, boşlukta tam boy boru; boşluktaki kaynak hazne (doluluğa göre üç durum), dikey boşluk borusunda şelale, çark /
    /// seviye göstergesi ve geçit. Boşluk dişlisi (G01) tek büyük gövde, boşluk kafesi (W04) boşluğun ortasında. Görseller
    /// <see cref="SwipeArt"/> bağlama tablosundan (water.*); eksikse mevcut görsel ya da çizim yok, eksik listesine girer.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private RectTransform _envUnder;
        private Image[] _tankImg;
        private int[] _tankCap;
        private Image[,] _fallImg;
        private readonly List<(Image img, TMPro.TMP_Text text, bool wheel, SwPos p)> _meters = new List<(Image, TMPro.TMP_Text, bool, SwPos)>();
        private readonly List<(Image img, SwPos p)> _gates = new List<(Image, SwPos)>();

        private bool LevelArtEnv => E != null && E.HasMask && E.HasEnv;

        /// <summary>Taşların altındaki kanal katmanı (karo altı); Pieces kardeşinden hemen önce.</summary>
        private RectTransform EnvUnder
        {
            get
            {
                if (_envUnder != null) return _envUnder;
                _envUnder = UiFactory.Rect("EnvUnder", _root);
                Place(_envUnder, Layout.Grid.CenterX, Layout.Grid.CenterY, Layout.Grid.W, Layout.Grid.H);
                if (_pieces != null) _envUnder.SetSiblingIndex(_pieces.GetSiblingIndex());
                return _envUnder;
            }
        }

        private void AddFall(int r, int c, Vector2 p, float cell)
        {
            var spr = SwipeArt.Get(out _, "water.fall");
            if (spr == null) return;
            _fallImg ??= new Image[E.Rows, E.Cols];
            var f = UiFactory.Image("Fall", _env, spr, new Color(1f, 1f, 1f, 0f));
            f.raycastTarget = false;
            Place(f.rectTransform, p.x, p.y, cell * 0.5f, cell * 1.1f);
            _fallImg[r, c] = f;
            if (r + 1 < E.Rows && !E.ChannelAt(r + 1, c)) return;
        }

        private void AddTank(int i, Vector2 p, float cell)
        {
            _tankImg ??= new Image[E.SourceCount];
            _tankCap ??= new int[E.SourceCount];
            var lv = E.Level;
            char m = E.SourceMat(i);
            _tankCap[i] = i < lv.SourceCaps.Count ? lv.SourceCaps[i] : m == 'w' ? lv.CapWater : m == 's' ? lv.CapSand : lv.CapLava;
            var spr = TankSprite(E.SourceLeft(i), _tankCap[i]);
            var t = UiFactory.Image("Tank", _env, spr ?? A7("channel_source"), spr != null ? Color.white : MaterialTint(m, 1f));
            t.raycastTarget = false; t.preserveAspect = true;
            // Hazne boşlukta: hücrenin tamamı ve üstüne taşar (boy kapasiteyle büyür, K3: hazneler farklı boyda).
            float h = cell * Mathf.Lerp(1.15f, 1.6f, Mathf.InverseLerp(6f, 16f, _tankCap[i]));
            Place(t.rectTransform, p.x, p.y + (h - cell) * 0.5f, cell * 1.05f, h);
            _tankImg[i] = t;
        }

        private static Sprite TankSprite(int left, int cap)
        {
            float k = cap <= 0 ? 0f : left / (float)cap;
            return SwipeArt.Get(out _, k <= 0.05f ? "water.tank_empty" : k < 0.6f ? "water.tank_half" : "water.tank_full");
        }

        private void BuildWaterMechs(float cell)
        {
            _meters.Clear(); _gates.Clear();
            for (int r = 0; r < E.Rows; r++)
                for (int c = 0; c < E.Cols; c++)
                {
                    var p = Local(r, c) + new Vector2(0.5f * _tk, 0f);
                    if (E.WheelAt(r, c))
                    {
                        bool wheel = E.IsVoid(r, c);
                        var spr = wheel ? SwipeArt.Get(out _, "water.wheel") : SwipeArt.Get(out _, "water.gauge_empty");
                        var img = UiFactory.Image(wheel ? "Wheel" : "Gauge", _env, spr, Color.white);
                        img.raycastTarget = false; img.preserveAspect = true;
                        if (wheel) Place(img.rectTransform, p.x, p.y, cell * 1.3f, cell * 1.3f);
                        else Place(img.rectTransform, p.x + cell * 0.32f, p.y + cell * 0.3f, cell * 0.42f, cell * 0.6f);
                        var b = UiFactory.Image("MeterBadge", _env, UiArt.Circle, new Color(0.2f, 0.45f, 0.95f, 1f));
                        b.raycastTarget = false;
                        Place(b.rectTransform, p.x, p.y - cell * (wheel ? 0.62f : 0.36f), cell * 0.62f, cell * 0.32f);
                        var tx = UiFactory.Text("N", b.rectTransform, "", Mathf.RoundToInt(cell * 0.2f), Color.white, TextAnchor.MiddleCenter);
                        UiFactory.Stretch(tx.rectTransform);
                        _meters.Add((img, tx, wheel, new SwPos(r, c)));
                        // Birden çok gösterge aynı sayacı paylaşır: rozet yalnız ilkinde.
                        if (_meters.Count > 1) b.gameObject.SetActive(false);
                    }
                    if (E.GateAt(r, c))
                    {
                        var img = UiFactory.Image("Gate", _env, SwipeArt.Get(out _, E.GatesOpen ? "water.gate_open" : "water.gate_closed"), Color.white);
                        img.raycastTarget = false; img.preserveAspect = true;
                        Place(img.rectTransform, p.x, p.y, cell * 0.95f, cell * 0.95f);
                        _gates.Add((img, new SwPos(r, c)));
                    }
                }
            RefreshWaterMechs(null);
        }

        private void RefreshWaterMechs(SwEnvStep st)
        {
            MnRefresh(); MlRefresh();
            if (!LevelArtEnv) return;
            int need = E.Level.HpWheel, have = st != null && st.WheelAfter >= 0 ? st.WheelAfter : E.WheelCount;
            foreach (var (img, text, wheel, _) in _meters)
            {
                if (img == null) continue;
                text.text = Mathf.Min(have, need) + "/" + need;
                if (wheel) img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -45f * have);
                else
                {
                    float k = have / (float)Mathf.Max(1, need);
                    var s = SwipeArt.Get(out _, k >= 1f ? "water.gauge_full" : k >= 0.4f ? "water.gauge_half" : "water.gauge_empty");
                    if (s != null) img.sprite = s;
                }
            }
            bool open = E.GatesOpen;
            foreach (var (img, _) in _gates)
                if (img != null) { var s = SwipeArt.Get(out _, open ? "water.gate_open" : "water.gate_closed"); if (s != null) img.sprite = s; }
            if (_tankImg != null)
                for (int i = 0; i < _tankImg.Length; i++)
                {
                    if (_tankImg[i] == null) continue;
                    var s = TankSprite(st != null ? st.SourceLeft[i] : E.SourceLeft(i), _tankCap[i]);
                    if (s != null) _tankImg[i].sprite = s;
                }
            if (_fallImg != null)
                for (int r = 0; r < E.Rows; r++)
                    for (int c = 0; c < E.Cols; c++)
                        if (_fallImg[r, c] != null)
                            _fallImg[r, c].color = new Color(1f, 1f, 1f, E.AmountAt(r, c) > 0 ? 0.9f : 0f);
        }

        // ---- boşluk mekanizmaları -------------------------------------------------------------------------------------

        /// <summary>Boşluk dişlisi: aynı numaralı boşluk dişli hücreleri tek gövde; görünüm okuma sırasındaki ilk hücrede.</summary>
        private void BuildVoidGear(RectTransform rt, SwCell cell, int r, int c)
        {
            int r0 = int.MaxValue, r1 = -1, c0 = int.MaxValue, c1 = -1; SwPos? first = null;
            for (int y = 0; y < E.Rows; y++)
                for (int x = 0; x < E.Cols; x++)
                {
                    var g = E.Cells[y, x];
                    if (!E.IsVoid(y, x) || g.Obstacle != SwObstacle.Gear || g.Key != cell.Key) continue;
                    first ??= new SwPos(y, x);
                    r0 = Mathf.Min(r0, y); r1 = Mathf.Max(r1, y); c0 = Mathf.Min(c0, x); c1 = Mathf.Max(c1, x);
                }
            if (first == null || first.Value.R != r || first.Value.C != c) return; // gövdenin diğer hücreleri görünmez
            var a = Local(r0, c0); var b = Local(r1, c1);
            rt.anchoredPosition = (a + b) * 0.5f;
            float span = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)) + _crateSize;
            rt.sizeDelta = new Vector2(span, span);
            int maxG = E.Level.HpGear;
            var gear = UiFactory.Image("Gear", rt, TexSprite("SwipeDev/b09_gear"), Color.white);
            gear.preserveAspect = true; gear.raycastTarget = false;
            UiFactory.Stretch(gear.rectTransform, span * 0.04f, span * 0.04f, span * 0.04f, span * 0.04f);
            gear.rectTransform.localRotation = Quaternion.Euler(0, 0, -90f * (maxG - cell.Hp));
            var gh = UiFactory.Text("Hp", rt, cell.Hp.ToString(), Mathf.RoundToInt(span * 0.16f), Color.white, TextAnchor.MiddleCenter);
            Place(gh.rectTransform, span * 0.5f, span * 0.5f, span * 0.4f, span * 0.24f);
            if (cell.Key > 1) NumberBadge(rt, cell.Key);
        }

        /// <summary>(r,c) boşluk hücresinin bağlı boşluk bölgesinin sınır kutusu ortası (Local uzayı).</summary>
        private Vector2 VoidCenter(int r, int c)
        {
            var seen = new bool[E.Rows, E.Cols];
            var st = new Stack<SwPos>();
            st.Push(new SwPos(r, c)); seen[r, c] = true;
            int r0 = r, r1 = r, c0 = c, c1 = c;
            while (st.Count > 0)
            {
                var q = st.Pop();
                r0 = Mathf.Min(r0, q.R); r1 = Mathf.Max(r1, q.R); c0 = Mathf.Min(c0, q.C); c1 = Mathf.Max(c1, q.C);
                foreach (var (dr, dc) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int y = q.R + dr, x = q.C + dc;
                    if (y < 0 || x < 0 || y >= E.Rows || x >= E.Cols || seen[y, x] || !E.IsVoid(y, x)) continue;
                    // Kenara değen dış boşluk değil, iç boşluk: tahta kenarına ulaşan bölgede yalnız hücrenin kendisi kullanılır.
                    seen[y, x] = true; st.Push(new SwPos(y, x));
                }
            }
            bool inner = r0 > 0 && c0 > 0 && r1 < E.Rows - 1 && c1 < E.Cols - 1;
            if (!inner) return (Local(r, c) + Local(r + 1, c + 1)) * 0.5f;
            return (Local(r0, c0) + Local(r1, c1)) * 0.5f;
        }
    }
}
