using System.Collections.Generic;
using System.Globalization;
using KatKat.Core;
using KatKat.Core.Swipe;
using UnityEngine;
using UnityEngine.UI;

namespace KatKat.UI
{
    /// <summary>
    /// Level Art konsept sahnesi (2026-12-12, kullanıcı: "konsepte olabildiğince benzesin"). Paketin konsept ekranı düzenli
    /// hücre ızgarasına esnetilip (scratchpad warp aracı) tahtanın arkasına birebir oturur: tanklar, borular, vanalar, şelaleler,
    /// havuz ve tahta zemini konseptten gelir; taşlar, karolar ve engeller oyunun kendisi. Hazne su seviyesi ve vana dönüşü
    /// motor durumuyla güncellenir; engeller konseptten kesilen görsellerle çizilir. Yalnız geliştirme ve test yapısında
    /// (Resources/SwipeDraft, K1); ekranda TASLAK etiketi. Tanım: Resources/SwipeDraft/scenes/level_NNNN.txt.
    /// </summary>
    public sealed partial class SwipeScreen
    {
        private sealed class SceneDef
        {
            public string Dir;
            public float Pitch, Ox, Oy, PlateW, PlateH;
            public readonly Dictionary<string, string> TypeSkin = new Dictionary<string, string>();
            public readonly Dictionary<(int, int), string> CellSkin = new Dictionary<(int, int), string>();
            /// <summary>Hücre görselinin sahnedeki kesin yeri (hücre ortasına oturmayan vana, ok düzeneği).</summary>
            public readonly Dictionary<(int, int), Rect> CellRect = new Dictionary<(int, int), Rect>();
            public readonly List<(int src, string sprite, Rect rect)> Tanks = new List<(int, string, Rect)>();
            public readonly List<(int src, string sprite, Rect rect)> Valves = new List<(int, string, Rect)>();
            public readonly List<(int r, int c, string sprite, Rect rect)> Falls = new List<(int, int, string, Rect)>();
            public bool KeepChannel = true;
            /// <summary>plate=none: tam ekran konsepti olmayan aile (yalnız küçük önizleme). Tahta oyunun maske tahtası; süsler
            /// hücre biriminde (yüzde: hücre (r,c) ortası = (100c, 100r)), konseptlerden kesilen parçalar.</summary>
            public bool NoPlate;
            public readonly List<(string sprite, Rect rect, bool front)> Decos = new List<(string, Rect, bool)>();
        }

        private SceneDef _scene;
        private readonly List<(int src, Image img)> _sceneWater = new List<(int, Image)>();
        private readonly List<(int src, RectTransform rt)> _sceneValves = new List<(int, RectTransform)>();
        private readonly List<(int r, int c, Image img)> _sceneFalls = new List<(int, int, Image)>();
        private static readonly Dictionary<string, Sprite> SceneSprites = new Dictionary<string, Sprite>();

        private bool SceneMode => _scene != null;

        private static float F(string s) => float.Parse(s.Trim(), CultureInfo.InvariantCulture);

        private static Rect R4(string s)
        {
            var p = s.Split(',');
            return new Rect(F(p[0]), F(p[1]), F(p[2]), F(p[3]));
        }

        /// <summary>Bölümün konsept sahnesi (yoksa ya da geçici görsele izin yoksa null).</summary>
        /// <summary>Konsept sahnesi kapalı (kullanıcı 2026-12-12: "Tam ekran konsept görsellerinin oyun sahnesinde arka plan veya
        /// mekanizma görseli olarak kullanılmasını durdur", "Unity sahnesinde render edilmeyecek"). Aileler oyunun maske tahtasıyla
        /// açılır; yeni modüler paketler bölüm bazında gelecek. Sahne dosyaları Arsiv/levelart-konsept-2026-12-12 altında.</summary>
        public static readonly bool ConceptScenesEnabled = false;

        private static SceneDef LoadScene(int levelId)
        {
            if (!ConceptScenesEnabled || !SwipeArt.TemporaryAllowed) return null;
            var ta = Resources.Load<TextAsset>($"SwipeDraft/scenes/level_{levelId}");
            if (ta == null) return null;
            var d = new SceneDef();
            foreach (var raw in ta.text.Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "dir": d.Dir = v; break;
                    case "pitch": d.Pitch = F(v); break;
                    case "origin": { var p = v.Split(','); d.Ox = F(p[0]); d.Oy = F(p[1]); break; }
                    case "plate":
                        if (v == "none") { d.NoPlate = true; d.Pitch = 100f; d.Ox = 0f; d.Oy = 0f; }
                        else { var p = v.Split(','); d.PlateW = F(p[0]); d.PlateH = F(p[1]); }
                        break;
                    case "deco":
                    {
                        // deco=sprite:x,y,w,h[:front]
                        var p = v.Split(':');
                        d.Decos.Add((p[0].Trim(), R4(p[1]), p.Length > 2 && p[2].Trim() == "front"));
                        break;
                    }
                    case "channel": d.KeepChannel = v != "hide"; break;
                    case "skin": { var p = v.Split(':'); d.TypeSkin[p[0].Trim()] = p[1].Trim(); break; }
                    case "cell":
                    {
                        // cell=r,c:sprite[:x,y,w,h]
                        var p = v.Split(':'); var rc = p[0].Split(',');
                        var key = (int.Parse(rc[0]), int.Parse(rc[1]));
                        d.CellSkin[key] = p[1].Trim();
                        if (p.Length > 2) d.CellRect[key] = R4(p[2]);
                        break;
                    }
                    case "tank":
                    case "valve":
                    {
                        // tank=kaynak:sprite:x,y,w,h (kaynak * = herhangi)
                        var p = v.Split(':');
                        int src = p[0].Trim() == "*" ? -1 : int.Parse(p[0]);
                        (k == "tank" ? d.Tanks : d.Valves).Add((src, p[1].Trim(), R4(p[2])));
                        break;
                    }
                    case "fall":
                    {
                        // fall=r,c:sprite:x,y,w,h — tahliye hücresine su ulaşınca belirgin
                        var p = v.Split(':'); var rc = p[0].Split(',');
                        d.Falls.Add((int.Parse(rc[0]), int.Parse(rc[1]), p[1].Trim(), R4(p[2])));
                        break;
                    }
                }
            }
            return d.Dir != null && d.Pitch > 0f ? d : null;
        }

        private Sprite SceneSprite(string name)
        {
            if (_scene == null || string.IsNullOrEmpty(name)) return null;
            string path = $"SwipeDraft/scenes/{_scene.Dir}/{name}";
            if (!SceneSprites.TryGetValue(path, out var s) || s == null) SceneSprites[path] = s = TexSprite(path);
            return s;
        }

        /// <summary>Sahne pikselinin (sol-üst köken) kök tuval konumu; ölçek hücre adımına göre.</summary>
        private float SceneK => (Layout.Cell + SwipeLayout.CellGap) / _scene.Pitch;

        private Vector2 ScenePos(float x, float y)
        {
            var (cx, cy) = Layout.CellCenter(0, 0);
            float k = SceneK;
            return new Vector2(cx + (x - _scene.Ox) * k, cy - (y - _scene.Oy) * k);
        }

        private Image SceneImage(string name, string sprite, Rect r, Color tint)
        {
            var img = UiFactory.Image(name, _root, SceneSprite(sprite), tint);
            img.raycastTarget = false;
            float k = SceneK;
            var c = ScenePos(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
            Place(img.rectTransform, c.x, c.y, r.width * k, r.height * k);
            return img;
        }

        /// <summary>Konsept arka zemin: bulanık sahne (kaplar) + esnetilmiş sahne (ızgaraya oturur) + hazne ve vana katmanları.</summary>
        private void BuildSceneBackground(float cw, float ch)
        {
            _sceneWater.Clear(); _sceneValves.Clear(); _sceneFalls.Clear();
            var back = SceneSprite("backdrop");
            if (back != null)
            {
                var img = UiFactory.Image("Backdrop", _root, back, Color.white);
                img.raycastTarget = false;
                float aspect = back.rect.width / back.rect.height;
                float w = Mathf.Max(cw, ch * aspect), h = w / aspect;
                Place(img.rectTransform, cw * 0.5f, ch * 0.5f, w, h);
            }
            if (!_scene.NoPlate) SceneImage("Plate", "plate", new Rect(0, 0, _scene.PlateW, _scene.PlateH), Color.white);
            foreach (var (sprite, r, front) in _scene.Decos) if (!front) SceneImage("Deco", sprite, r, Color.white);
            UsedDraftScene();
            foreach (var (src, sprite, r) in _scene.Tanks)
            {
                // Boş cam (konseptteki su bunun altında kalır), üstünde alttan dolan su kesiti.
                var glass = UiFactory.Image("TankGlass", _root, UiArt.Box, new Color(0.74f, 0.87f, 0.97f, 0.88f), true);
                glass.raycastTarget = false;
                float k = SceneK;
                var c = ScenePos(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
                Place(glass.rectTransform, c.x, c.y, r.width * k, r.height * k);
                var water = SceneImage("TankWater", sprite, r, Color.white);
                water.type = Image.Type.Filled;
                water.fillMethod = Image.FillMethod.Vertical;
                water.fillOrigin = (int)Image.OriginVertical.Bottom;
                _sceneWater.Add((src, water));
            }
            foreach (var (src, sprite, r) in _scene.Valves)
                _sceneValves.Add((src, SceneImage("Valve", sprite, r, Color.white).rectTransform));
            foreach (var (fr, fc, sprite, r) in _scene.Falls)
                _sceneFalls.Add((fr, fc, SceneImage("Fall", sprite, r, Color.white)));
            RefreshScene(null);
        }

        private static void UsedDraftScene() => SwipeArt.MarkDraft();

        /// <summary>Tahtanın önündeki süsler (plakasız sahnede çerçeveye binen kemer, konveyör ucu).</summary>
        private void BuildSceneFront()
        {
            if (_scene == null) return;
            foreach (var (sprite, r, front) in _scene.Decos) if (front) SceneImage("DecoFront", sprite, r, Color.white);
        }

        private bool ScenePlate => _scene != null && !_scene.NoPlate;

        /// <summary>Hazne doluluğu, vana dönüşü (akan birim başına), şelale belirginliği.</summary>
        private void RefreshScene(SwEnvStep st)
        {
            if (_scene == null || E == null || !E.HasEnv) return;
            var lv = E.Level;
            int total = 0, totalCap = 0;
            for (int i = 0; i < E.SourceCount; i++)
            {
                int cap = i < lv.SourceCaps.Count ? lv.SourceCaps[i] : lv.CapWater;
                int left = st != null ? st.SourceLeft[i] : E.SourceLeft(i);
                total += cap - left; totalCap += cap;
                foreach (var (src, img) in _sceneWater)
                    if (src == i && img != null) img.fillAmount = cap <= 0 ? 0f : Mathf.Lerp(0.12f, 1f, left / (float)cap) * (left > 0 ? 1f : 0.6f);
                foreach (var (src, rt) in _sceneValves)
                    if (src == i && rt != null) rt.localRotation = Quaternion.Euler(0f, 0f, -36f * (cap - left));
            }
            int totalLeft = totalCap - total;
            foreach (var (src, img) in _sceneWater)
                if (src < 0 && img != null) img.fillAmount = totalCap <= 0 ? 0f : Mathf.Lerp(0.12f, 1f, totalLeft / (float)totalCap) * (totalLeft > 0 ? 1f : 0.6f); // ortak hazne
            foreach (var (src, rt) in _sceneValves)
                if (src < 0 && rt != null) rt.localRotation = Quaternion.Euler(0f, 0f, -24f * total);
            foreach (var (r, c, img) in _sceneFalls)
                if (img != null) img.color = new Color(1f, 1f, 1f, E.CollectedWater > 0 || (r > 0 && E.AmountAt(r - 1, c) > 0) ? 1f : 0.25f);
        }

        /// <summary>Sahne görselli engel (konseptten kesit). Hücre adımı boyunda; 1×2 kapı iki satır.</summary>
        private bool SceneObstacle(RectTransform rt, SwCell cell, int r, int c)
        {
            if (_scene == null) return false;
            string name = null;
            if (_scene.CellSkin.TryGetValue((r, c), out var cs)) name = cs;
            else
            {
                string type = cell.Obstacle switch
                {
                    SwObstacle.Wood => "wood", SwObstacle.Steel => "steel", SwObstacle.Cage => cell.Key == 9 ? "gate" : "cage",
                    SwObstacle.IceCrate => "icecrate", SwObstacle.Chest => "chest", SwObstacle.Barrel => "barrel", SwObstacle.Door => "door",
                    SwObstacle.Energy => "energy", SwObstacle.Gear => "gear", SwObstacle.Valve => "valve", _ => null,
                };
                if (type == null || !_scene.TypeSkin.TryGetValue(type, out name)) return false;
            }
            // Çelik: son canında ahşap kasa görünümü (konseptte zincirli kasa → kasa).
            // skin=steel1:same ile kendi görünümünde kalır (yalnız kararır), steel1:<görsel> ile o görsele geçer.
            if (cell.Obstacle == SwObstacle.Steel && cell.Hp == 1)
            {
                if (_scene.TypeSkin.TryGetValue("steel1", out var s1)) { if (s1 != "same") name = s1; }
                else if (_scene.TypeSkin.TryGetValue("wood", out var wood)) name = wood;
            }
            var s = SceneSprite(name);
            if (s == null) return false;
            float P = Layout.Cell + SwipeLayout.CellGap;
            bool gate = cell.Obstacle == SwObstacle.Cage;
            var img = UiFactory.Image("Skin", rt, s, Color.white);
            img.raycastTarget = false;
            float cx = _stoneSize * 0.5f + 0.5f * _tk, cy = _stoneSize * 0.5f;
            if (gate)
            {
                var (bh, bw) = CageDims(r, c, cell);
                var p1 = Local(r + bh - 1, c + bw - 1); var p0 = Local(r, c);
                rt.anchoredPosition = (p0 + p1) * 0.5f;
            }
            if (_scene.CellRect.TryGetValue((r, c), out var at))
            {
                // Sahne konumu: kök tuvalden hücre görünümünün sol-alt köşesine göre (kafes bloğunda blok ortası).
                float k = SceneK;
                var w = ScenePos(at.x + at.width * 0.5f, at.y + at.height * 0.5f) - new Vector2(Layout.Grid.X, Layout.Grid.Y) - (rt.anchoredPosition - new Vector2(_stoneSize, _stoneSize) * 0.5f);
                Place(img.rectTransform, w.x, w.y, at.width * k, at.height * k);
            }
            else if (gate)
            {
                var (bh, bw) = CageDims(r, c, cell);
                Place(img.rectTransform, cx, cy, P * bw, P * bh);
            }
            else Place(img.rectTransform, cx, cy, P, P);
            // Hasar: her vuruşta biraz koyulaşır; kalan can küçük rozetle (kapı ve çok canlı engel).
            int max = cell.Obstacle switch { SwObstacle.Cage => E.Level.HpCage, SwObstacle.Wood => E.Level.HpWood, SwObstacle.Steel => E.Level.HpSteel, _ => cell.Hp };
            if (cell.Hp < max && (cell.Obstacle != SwObstacle.Steel || _scene.TypeSkin.TryGetValue("steel1", out var keep) && keep == "same")) img.color = Color.Lerp(Color.white, new Color(0.62f, 0.55f, 0.5f), 1f - cell.Hp / (float)Mathf.Max(1, max));
            if (cell.Obstacle == SwObstacle.Gear)
            {
                // Ok düzeneği: kalan dönüş rozeti; her dönüşte 90° (konsept görselinin kendisi döner).
                img.rectTransform.localRotation = Quaternion.Euler(0, 0, -90f * (E.Level.HpGear - cell.Hp));
                float b = P * 0.36f;
                var badge = UiFactory.Image("GearHp", rt, UiArt.Circle, new Color(0.25f, 0.12f, 0.45f, 0.95f));
                badge.raycastTarget = false;
                Place(badge.rectTransform, img.rectTransform.anchoredPosition.x, img.rectTransform.anchoredPosition.y, b, b);
                var t = UiFactory.Text("N", badge.rectTransform, cell.Hp.ToString(), Mathf.RoundToInt(b * 0.62f), Color.white, TextAnchor.MiddleCenter);
                UiFactory.Stretch(t.rectTransform);
            }
            if (gate)
            {
                float b = P * 0.36f;
                var badge = UiFactory.Image("GateHp", rt, UiArt.Circle, new Color(0.25f, 0.12f, 0.45f, 0.95f));
                badge.raycastTarget = false;
                var (bh2, bw2) = CageDims(r, c, cell);
                Place(badge.rectTransform, cx + P * (bw2 * 0.5f - 0.17f), cy + P * (bh2 * 0.5f - 0.28f), b, b);
                var t = UiFactory.Text("N", badge.rectTransform, cell.Hp.ToString(), Mathf.RoundToInt(b * 0.62f), Color.white, TextAnchor.MiddleCenter);
                UiFactory.Stretch(t.rectTransform);
            }
            return true;
        }
    }
}
