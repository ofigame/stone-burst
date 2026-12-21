using KatKat.Core;
using KatKat.Levels;
using KatKat.UI;
using UnityEngine;

namespace KatKat.Game
{
    /// <summary>
    /// 2026-12-13 platform + eşleştirme hibrit prototipi (kullanıcı: "dikey yaparız. Platfrom oyunu+Eşleştirme oyunu"; GDD
    /// Logs/oyun_yazarligi/platform_hibrit_gdd_ozet.md). Yalnız Test listesinin son satırı: P01 Böcek Sürüsü.
    /// <para>Bulmaca blok indirme motorunun kırma aşamasıdır (kullanıcı: "blok indirme olmayacak direkt eşleştirme bulmacası olacak"):
    /// tahta dolu açılır, dizme atlanır; kırılan taşların yerine üstten yeni taş iner (boşluk kalmaz). Görevler bitince kutlama yerine
    /// platform sahnesi: silah kurulur, kalan hamleye göre 14/22/30 atış, böcekler kaçar, işçi yürür, sonra zafer kartı.</para>
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Test listesindeki yeri (blok indirme bölümlerinden sonra).</summary>
        public const int PlatformSlot = DropCount;
        /// <summary>Platform bölümleri: 0 P01 Böcek Sürüsü (orman, silah), 1 Mavi Liman 1 Kırık İskele (kit sahnesi, köprü).</summary>
        public const int PlatformLevels = 4; // + 2026-12-14 Kaçış Odası 1–2 (çakıl akışı)
        private static string PlatformLevelPath(int k) => $"Platform/platform_{k + 1:00}";

        /// <summary>Yakalama: verilirse bölümün sahnesi yerine bu kit sahnesi kurulur.</summary>
        public static PlatformScene PlatformSceneForce;

        private PlatformStage _plat;

        private bool PlatformOn => _v1Test && _level != null && _level.Id != null && _level.Id.StartsWith("platform_");

        /// <summary>Açık platform bölümünün sırası (0 tabanlı).</summary>
        private int PlatformIndex => PlatformOn && int.TryParse(_level.Id.Substring(9), out int n) ? n - 1 : 0;

        private bool PlatformBridge => PlatformIndex == 1;

        /// <summary>Kaçış Odası (3. ve 4. platform bölümü): kırılan yere yeni taş gelmez, boşluklara yığından çakıl akar.</summary>
        private bool PlatformEscape => PlatformOn && PlatformIndex >= 2;

        /// <summary>Sahne tam ekranken bulmaca durur (bloklar, kırılış, girdi).</summary>
        private bool PlatformHold => _plat != null && PlatformOn && !_plat.InPuzzle;

        public PlatformStage PlatformStageForTest => _plat;

        private LevelData PlatformLevel(int i)
        {
            var asset = Resources.Load<TextAsset>(PlatformLevelPath(i - PlatformSlot));
            if (asset == null) return null;
            LevelData d;
            try { d = LevelParser.Parse(asset.text, asset.name); }
            catch (System.FormatException e) { Debug.LogError("[KatKat] Platform bölümü okunamadı: " + e.Message); return null; }
            d.TrialType = "drop3d";
            d.Title = Loc.F("stack.slot", i + 1, Loc.T("board3d.title." + d.Title));
            return d;
        }

        /// <summary>DropBegin sonunda (açılış ve yeniden deneme): dizme atlanır, sahne baştan kurulur.</summary>
        private void PlatformDropBegin()
        {
            PlatformKill();
            if (!PlatformOn || _session == null) return;
            DropFill(); // tahta dolu: doğrudan kırma aşaması
            if (PlatformEscape) _hud.DropHideMoves(); // kaçış: hamle sınırı yok, süreyi yaklaşan duvar gösterir
            _hud.DropChevronOn = false;
            PlatformCratesBegin(); // kasa sayısı köprü dilimlerini belirler (sahne yokken simgeler beklemede)
            PlatformStage.Obstacle = PlatformBridge ? "bridge" : PlatformEscape ? "escape" : "gun";
            PlatformStage.EscapeKind = Mathf.Max(0, PlatformIndex - 2);
            PlatformStage.BridgePieces = Mathf.Max(1, _platCrateTotal);
            PlatformStage.Scene = PlatformSceneForce ?? (PlatformBridge ? PlatformScene.LimanBg[0] : null);
            _plat = PlatformStage.Create((RectTransform)_hud.transform);
            _plat.StripRect = PlatformBand;
            _plat.SiblingAnchor = () => _hud.PlatformHead;
            _plat.Progress = PlatformProgress;
            _plat.Sound = (n, st, v) => _sound.PlayV18(n, st, v);
            _plat.Haptic = Haptics.Light;
            _plat.Tick = PlatformCratesTick;
            _plat.Paused = () => _hud.PanelOpen || _menu.IsOpen || _hud.RuleCardOpen;
            _plat.WorkerDown = PlatformWorkerDown;
            if (PlatformEscape)
            {
                _plat.EscapeFill = () => _water == null ? 1f : _waterFlushT >= 0f ? 0f : Mathf.Clamp01(_water.Tank / Mathf.Max(1f, _water.TankCap));
                _plat.EscapePouring = () => { if (_water == null) return false; foreach (var p in _water.PourCol) if (p > 0f) return true; return false; };
            }
            PlatformCratesTick();
        }

        /// <summary>Bulmaca kipinde sahne (maket bulmaca_ekran_v1): ekranın tepesinden tahtanın üst kenarına dek tam genişlik; bilgi
        /// şeridi ve ilerleme çubuğu sahnenin üstüne biner (HUD kökü yerel koordinatı).</summary>
        private Rect? PlatformBand()
        {
            var bottom = PlatformBoardTop();
            if (!bottom.HasValue) return null;
            // Kural (kullanıcı 2026-12-13: "platform alanı her zaman görünsün ... araya yıldız çubuğu da gelecek"): sahne, yıldız çubuğu
            // bandı, tahta alt alta; sahne tahtanın ve çubuğun üstünde kalır, hiçbir zaman örtülmez.
            _hud.PlatformBarAt(bottom.Value, PlatformBarBand * 0.5f);
            var r = ((RectTransform)_hud.transform).rect;
            return Rect.MinMaxRect(r.xMin, bottom.Value + PlatformBarBand, r.xMax, r.yMax);
        }

        /// <summary>Sahne ile tahta arasındaki yıldız çubuğu bandı (tuval birimi).</summary>
        private const float PlatformBarBand = 96f;

        private static KatKat.Board3D.BoardVisualSettings _platLook;

        /// <summary>Platform tahtası (kullanıcı: "Taşların arasındaki boşluğu da küçültebiliriz. Karoların gölgeleri olmasın"): varsayılan
        /// görünümün kopyası, karolar sık ve gölgesiz. Ana oyunun tahtası değişmez.</summary>
        private static KatKat.Board3D.BoardVisualSettings PlatformBoardLook()
        {
            if (_platLook != null) return _platLook;
            _platLook = Instantiate(KatKat.Board3D.BoardVisualSettings.Default);
            _platLook.name = "PlatformBoardLook";
            _platLook.hideFlags = HideFlags.DontSave;
            _platLook.CellGap = -0.055f;
            // Kullanıcı: "tahta alanı çok büyük olduğu için silah görünmüyor taşları küçülterek tahta alanını da küçültelim".
            _platLook.ScreenSideMargin = 0.09f;
            _platLook.ContactShadows = false;
            _platLook.SoftShadows = false;
            _platLook.GroundShadow = 0f;
            _platLook.ShadowStrength = 0f;
            _platLook.ReflectionShadow = 0f;
            return _platLook;
        }

        /// <summary>Tahtanın üst kenarı, HUD kökü yerel y'si.</summary>
        private float? PlatformBoardTop()
        {
            if (_session == null || _board == null) return null;
            var root = (RectTransform)_hud.transform;
            var w = _board.CellCenter(0, 0) + Vector3.up * _board.Pitch * 0.5f;
            var sp = _cam.WorldToScreenPoint(w);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, _cam, out var lp)) return null;
            return lp.y + 6f;
        }

        private float PlatformProgress()
        {
            if (_session == null) return 0f;
            if (PlatformEscape) return _water == null ? 0f : _waterFlushT >= 0f ? 1f : 1f - Mathf.Clamp01(_water.Tank / Mathf.Max(1f, _water.TankCap));
            if (_platCrateTotal > 0) return _plat != null ? Mathf.Clamp01((float)_plat.PartsArrived / _platCrateTotal) : 0f; // yuvaya varan parçalar
            int have = 0, need = 0;
            foreach (var g in _session.State.Goals) { need += g.Amount; have += Mathf.Min(g.Progress, g.Amount); }
            return need > 0 ? (float)have / need : 0f;
        }

        /// <summary>DropWin yerine: kutlama yok; kalan hamleye göre atış gücü, sahne bitince zafer kartı.</summary>
        private bool PlatformWin()
        {
            if (!PlatformOn || _plat == null) return false;
            var s = _session.State;
            s.Status = GameStatus.Won;
            DropShow();
            DropProgress(true);
            _session.MarkVictoryRecorded();
            SetPhase(Phase.Ended);
            // GDD Burst Power: Normal / Güçlü / Turbo → 14 / 22 / 30 atış (5 isabet her durumda).
            int limit = Mathf.Max(1, _level.MoveLimit);
            float left = (float)s.MovesLeft / limit;
            int shots = left >= 0.4f ? 30 : left >= 0.2f ? 22 : 14;
            _plat.Win(shots, () => { if (_plat == null) return; PlatformKill(); OnLevelWon(); });
            return true;
        }

        // ---- Silah parçalı kasalar (kullanıcı 2026-12-13: "oyun tahtasında kasalar olsun kasaların içinde de silahın parçaları varmış
        // gibi olsun hedef kasaları kırıp silahı çıkartmak") --------------------------------------------------------------------------

        /// <summary>Kasa hücresi ve içindeki parça (0–5: kaide, namlu, çekirdek, mafsal, nişangah, kanatçık).</summary>
        private readonly System.Collections.Generic.List<(int cell, int part, UnityEngine.UI.Image img)> _platCrates =
            new System.Collections.Generic.List<(int, int, UnityEngine.UI.Image)>();
        private int _platCrateTotal;
        /// <summary>Parçalar çelik kasada gizli: kasa tahtaya dönünce (bir vuruş) görünür.</summary>
        private bool _platHidden;
        private RectTransform _platPartsLayer;
        private Sprite[] _platPartSprites;

        private Sprite[] _platBridgeParts;

        private Sprite PlatformPart(int i)
        {
            if (PlatformBridge)
            {
                // Kırık İskele v2: çelik kasalarda dört köprü parçası (kalas demeti, kazık, halat, kelepçe seti; ChatGPT Y3).
                if (_platBridgeParts == null)
                {
                    _platBridgeParts = new Sprite[4];
                    for (int k = 0; k < 4; k++)
                    {
                        var tex = Resources.Load<Texture2D>("Platform/Kit/Liman/E01/part_" + k) ?? Resources.Load<Texture2D>("Platform/Kit/Liman/part_plank");
                        if (tex != null) _platBridgeParts[k] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    }
                }
                return _platBridgeParts[((i % 4) + 4) % 4];
            }
            if (_platPartSprites == null)
            {
                _platPartSprites = new Sprite[6];
                string[] fallback = { "gun_base", "gun_barrel", "muzzle", "gun_base", "gun_barrel", "bullet" };
                for (int k = 0; k < 6; k++)
                {
                    var tex = Resources.Load<Texture2D>("Platform/P01/part_" + k) ?? Resources.Load<Texture2D>("Platform/P01/" + fallback[k]);
                    if (tex != null) _platPartSprites[k] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }
            return _platPartSprites[Mathf.Clamp(i, 0, 5)];
        }

        /// <summary>Açılışta tahtadaki kasalara sırayla parça verir ve simgelerini kurar.</summary>
        private void PlatformCratesBegin()
        {
            PlatformCratesClear();
            var b = _session.State.Board;
            var root = (RectTransform)_hud.transform;
            _platPartsLayer = UiFactory.Rect("PlatParts", root);
            UiFactory.Stretch(_platPartsLayer);
            var head = _hud.PlatformHead;
            if (head != null) _platPartsLayer.SetSiblingIndex(head.GetSiblingIndex());
            int n = 0;
            // Kullanıcı 2026-12-13: "çelik kasaların içinde çözüm parçaları olsun. Çelik kasayken görünmezler kasaya dönüştüklerinde
            // görünürler": tahtada çelik kasa varsa parça yalnız çeliklerde (tahta kasalar engel); yoksa her kasada parça (P01).
            bool steelOnly = false;
            for (int i = 0; i < b.Count; i++) if (b[i].Active && b[i].Crate >= 2) steelOnly = true;
            _platHidden = steelOnly;
            for (int i = 0; i < b.Count; i++)
            {
                if (!b[i].Active || b[i].Crate <= 0 || (steelOnly && b[i].Crate < 2)) continue;
                // Kullanıcı: "Kasaların üzerinde duran silah parçaları mavi ışıltılı olsun dikkat çeksinler büyüyüp küçülsünler".
                var img = UiFactory.Image("PartGlow", _platPartsLayer, KatKat.View.FxKit.Glow, new Color(0.35f, 0.95f, 1f, 0.8f));
                img.raycastTarget = false;
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                var part = UiFactory.Image("Part", img.rectTransform, PlatformPart(n % 6), Color.white);
                part.raycastTarget = false;
                part.preserveAspect = true;
                part.rectTransform.anchorMin = new Vector2(0.2f, 0.2f);
                part.rectTransform.anchorMax = new Vector2(0.8f, 0.8f);
                part.rectTransform.offsetMin = part.rectTransform.offsetMax = Vector2.zero;
                _platCrates.Add((i, n % 6, img));
                n++;
            }
            _platCrateTotal = n;
            PlatformCratesTick();
        }

        private void PlatformCratesClear()
        {
            if (_platPartsLayer != null) Destroy(_platPartsLayer.gameObject);
            _platPartsLayer = null;
            _platCrates.Clear();
            _platCrateTotal = 0;
        }

        /// <summary>Hücre merkezi ve hücre genişliği, HUD kökü yerel birimiyle.</summary>
        private bool PlatformCellRoot(int x, int y, out Vector2 p, out float size)
        {
            p = Vector2.zero; size = 0f;
            var root = (RectTransform)_hud.transform;
            var a = _cam.WorldToScreenPoint(_board.CellCenter(x, y));
            var c = _cam.WorldToScreenPoint(_board.CellCenter(x, y) + Vector3.right * _board.Pitch);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, a, _cam, out var la)) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, c, _cam, out var lc)) return false;
            p = la;
            size = Mathf.Abs(lc.x - la.x);
            return true;
        }

        /// <summary>Her karede: simgeler kasaların üstünde; kasası kalmayan parça (aynı sütunda aşağı inmediyse) yuvaya uçar.</summary>
        private void PlatformCratesTick()
        {
            if (_platPartsLayer == null || _session == null || _plat == null) return;
            var b = _session.State.Board;
            bool show = _plat.InPuzzle;
            _platPartsLayer.gameObject.SetActive(show);
            for (int k = _platCrates.Count - 1; k >= 0; k--)
            {
                var e = _platCrates[k];
                if (b[e.cell].Crate > 0) continue;
                // Altı boşalan kasa aşağı iner: aynı sütunda, aşağıda, eşlenmemiş kasa varsa parça onunla gider.
                int x = b.X(e.cell), moved = -1;
                for (int y = b.Y(e.cell) + 1; y < b.Height && moved < 0; y++)
                {
                    int j = b.Index(x, y);
                    if (b[j].Crate > 0 && !_platCrates.Exists(o => o.cell == j)) moved = j;
                }
                if (moved >= 0) { _platCrates[k] = (moved, e.part, e.img); continue; }
                if (PlatformCellRoot(x, b.Y(e.cell), out var from, out float cs))
                    _plat.PartFly(PlatformPart(e.part), from + ((RectTransform)_hud.transform).rect.center * 0f, cs * 0.8f);
                e.img.gameObject.SetActive(false);
                Destroy(e.img.gameObject);
                _platCrates.RemoveAt(k);
            }
            if (!show) return;
            foreach (var e in _platCrates)
            {
                bool hidden = _platHidden && b[e.cell].Crate >= 2;
                if (e.img.gameObject.activeSelf == hidden)
                {
                    e.img.gameObject.SetActive(!hidden);
                    if (!hidden) { e.img.rectTransform.localScale = Vector3.one * 1.6f; _sound.PlayV18("crystal-chime", 7f, 0.5f); } // açığa çıktı
                }
                if (hidden || !PlatformCellRoot(b.X(e.cell), b.Y(e.cell), out var p, out float cs)) continue;
                var rt = e.img.rectTransform;
                float ph = Time.unscaledTime * 3.6f + e.part * 0.9f;
                rt.anchoredPosition = p - _platPartsLayer.rect.center;
                rt.sizeDelta = Vector2.one * cs * 1.05f;
                rt.localScale = Vector3.one * (1f + 0.13f * Mathf.Sin(ph));
                e.img.color = new Color(0.35f, 0.95f, 1f, 0.55f + 0.35f * (0.5f + 0.5f * Mathf.Sin(ph)));
            }
        }

        /// <summary>Yakalama: ilk iki kasayı kırar (parça uçuşu görünsün).</summary>
        public void PlatformBreakCratesForTest(int n)
        {
            if (_session == null) return;
            var b = _session.State.Board;
            for (int k = 0; k < _platCrates.Count && n > 0; k++, n--) b[_platCrates[k].cell].Crate = 0;
            _board.Sync(_session.State);
        }

        /// <summary>Yakalama: üstten başlayarak üçlü kuran ilk kaydırmayı yapar (yoksa false).</summary>
        public bool PlatformSwapForTest()
        {
            if (_session == null) return false;
            var b = _session.State.Board;
            LayerColor? Col(int x, int y) => b.InBounds(x, y) && b[x, y].Active && b[x, y].Layers.Count > 0 && b[x, y].Crate == 0 && !b[x, y].HasSpecial ? b[x, y].Layers[b[x, y].Layers.Count - 1] : (LayerColor?)null;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    for (int dir = 0; dir < 2; dir++)
                    {
                        int nx = x + (dir == 0 ? 1 : 0), ny = y + (dir == 1 ? 1 : 0);
                        var a = Col(x, y); var c = Col(nx, ny);
                        if (a == null || c == null || a == c) continue;
                        LayerColor? At(int px, int py) => px == x && py == y ? c : px == nx && py == ny ? a : Col(px, py);
                        bool Line(int px, int py)
                        {
                            var k = At(px, py);
                            int h = 1, v = 1;
                            for (int i = 1; At(px - i, py) == k; i++) h++;
                            for (int i = 1; At(px + i, py) == k; i++) h++;
                            for (int i = 1; At(px, py - i) == k; i++) v++;
                            for (int i = 1; At(px, py + i) == k; i++) v++;
                            return h >= 3 || v >= 3;
                        }
                        if (!Line(x, y) && !Line(nx, ny)) continue;
                        DropSwapTry(x, y, dir);
                        return true;
                    }
            return false;
        }

        /// <summary>Yakalama (toplu kipte takas animasyonu bitmez): sağ üstten n taşı kırılmış sayar (sütunlar oturur), çakıl akışını
        /// başlatır ve <paramref name="seconds"/> sn ilerletir.</summary>
        public void PlatformCarveForTest(int n, float seconds)
        {
            if (_session == null || _water == null) return;
            var b = _session.State.Board;
            for (int k = 0; k < n; k++)
            {
                int x = b.Width - 1 - (k % 3), y = k / 3;
                if (!b.InBounds(x, y)) break;
                b[x, y].Layers.Clear();
            }
            // Yerçekimi: her sütunda taşlar dibe iner, boşluk üstte kalır.
            for (int x = 0; x < b.Width; x++)
            {
                var col = new System.Collections.Generic.List<LayerColor>();
                for (int y = 0; y < b.Height; y++) if (b[x, y].Layers.Count > 0) col.Add(b[x, y].Layers[b[x, y].Layers.Count - 1]);
                for (int y = 0; y < b.Height; y++) b[x, y].Layers.Clear();
                for (int i = 0; i < col.Count; i++) b[x, b.Height - col.Count + i].Layers.Add(col[i]);
            }
            _board.Sync(_session.State);
            _water.Started = true;
            for (float t = 0f; t < seconds; t += 0.05f) DropWaterTick(0.05f);
        }

        /// <summary>Yakalama: ilk n parça kasasını bir vuruşla tahtaya çevirir (gizli parça görünür).</summary>
        public void PlatformCrackSteelForTest(int n)
        {
            if (_session == null) return;
            var b = _session.State.Board;
            for (int k = 0; k < _platCrates.Count && n > 0; k++, n--) if (b[_platCrates[k].cell].Crate >= 2) b[_platCrates[k].cell].Crate = 1;
            _board.Sync(_session.State);
        }

        /// <summary>Can bitti, işçi yandı: bölüm kaybedilir (kayıp kartı; yeniden dene sahneyi baştan kurar).</summary>
        private void PlatformWorkerDown()
        {
            if (!PlatformOn || _session == null || _session.State.Status != GameStatus.Idle) return;
            DropLose();
        }

        /// <summary>Kırılmayı bekleyen kasa sayısı (uçan parçalar dahil değil).</summary>
        private int PlatformCratesLeft => _platCrates.Count;

        private void PlatformKill()
        {
            GlassKill();
            PlatformCratesClear();
            if (_plat != null) Destroy(_plat.gameObject);
            _plat = null;
        }
    }
}
