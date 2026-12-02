using System;
using System.Collections.Generic;
using UnityEngine;

namespace KatKat.View.Fluid
{
    /// <summary>
    /// 2026-12-01 bağımsız sıvı test sahnesi (Assets/KatKat/Scenes/WaterPhysicsTest.unity; menü "KatKat/WaterPhysicsTest sahnesini oluştur").
    /// Oyuna dokunmadan <see cref="FluidWorld"/> + <see cref="FluidRenderer"/> + <see cref="FluidSplashFX"/> + <see cref="FluidDebugView"/>.
    /// Tuşlar: 1–9, 0, Q, W, E, R, T → 15 senaryo; Boşluk yeniden başlat; fare sol tık taş kaldır/koy; F1 engel, F2 akış, F3 ekran.
    /// Taş ızgarası 9×9 (büyük alan senaryosu 16×16), hücre 1 birim; gider üstte 5. sütun; alt satır tahliye.
    /// </summary>
    public sealed class WaterPhysicsTest : MonoBehaviour
    {
        public string Quality = "Medium";
        private Camera _cam;
        private FluidWorld _w;
        private FluidRenderer _r;
        private readonly FluidSplashFX _fx = new FluidSplashFX();
        private FluidDebugView _dbg;
        private bool[,] _stone;
        private int _bw, _bh, _source;
        private float _t;
        private readonly List<(float at, Action act, bool done)> _timeline = new List<(float, Action, bool)>();
        private readonly List<SpriteRenderer> _stones = new List<SpriteRenderer>();
        private Sprite _white;
        private string _title = "";
        private bool _drainOpen = true;
        private double _tankAmount = 6000;

        private static readonly Color[] StoneColors = { new Color(0.95f, 0.38f, 0.25f), new Color(0.12f, 0.75f, 0.7f), new Color(0.6f, 0.32f, 0.9f) };

        private void Start()
        {
            _cam = Camera.main;
            if (_cam == null) { var go = new GameObject("Main Camera"); _cam = go.AddComponent<Camera>(); go.tag = "MainCamera"; }
            _cam.orthographic = true;
            _cam.backgroundColor = new Color(0.07f, 0.1f, 0.14f);
            _cam.clearFlags = CameraClearFlags.SolidColor;
            var tex = Texture2D.whiteTexture;
            _white = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            _r = new FluidRenderer(transform, 60);
            _dbg = gameObject.AddComponent<FluidDebugView>();
            _dbg.World = () => _w; _dbg.Renderer = () => _r; _dbg.Show = true;
            Load(1);
        }

        // ---- Senaryolar ----------------------------------------------------------------------------------------

        private static readonly string[] Names =
        {
            "", "1 Düz dikey kanal", "2 L kanal", "3 U kapalı cep", "4 Geniş boşluk aşağıdan dolar", "5 Dar açıklıktan geniş alana",
            "6 İki kanala ayrılan su", "7 Dolu alanın altındaki taş patlar", "8 Suyun önündeki taş kalkar", "9 Su olan yere taş yerleşir",
            "10 Roket: uzun kanal", "11 Prizma: çok boşluk", "12 Tank tamamen boşalır", "13 Alt çıkış kapanır / açılır",
            "14 Bağlı iki cep dengelenir", "15 Büyük alan (16×16) performans",
        };

        private void Load(int n)
        {
            _timeline.Clear();
            _drainOpen = true;
            _tankAmount = 6000;
            string[] map;
            switch (n)
            {
                case 2: map = M("####.####", "####.####", "####.####", "####.....", "########.", "########.", "########.", "########.", "########."); break;
                case 3: map = M("####.####", "####.####", "#.##.##.#", "#.##.##.#", "#.##.##.#", "#.......#", "#########", "#########", "#########"); break;
                case 4: map = M("####.####", "####.####", "####.####", "#.......#", "#.......#", "#.......#", "#.......#", "#########", "#########"); break;
                case 5: map = M("####.####", "####.####", "###...###", "##.....##", "#.......#", "#.......#", "#.......#", "#.......#", "####.####"); break;
                case 6: map = M("####.####", "####.####", "####.####", "#.......#", "#.#####.#", "#.#####.#", "#.#####.#", "#.#####.#", "#.#####.#"); break;
                case 7:
                    map = M("####.####", "####.####", "#.......#", "#.......#", "#.......#", "#.......#", "####.####", "####.####", "#########");
                    _timeline.Add((5f, () => SetStone(4, 8, false), false)); break;
                case 8:
                    map = M("####.####", "####.####", "####.####", "####....#", "########.", "#######..", "#######.#", "#######.#", "#######.#");
                    _timeline.Add((0f, () => SetStone(8, 3, true), false));
                    _timeline.Add((4f, () => SetStone(8, 3, false), false)); break;
                case 9:
                    map = M("####.####", "####.####", "####.####", "#.......#", "#.......#", "#.......#", "#.......#", "#########", "#########");
                    _timeline.Add((7f, () => { SetStone(3, 6, true); SetStone(4, 6, true); SetStone(5, 6, true); }, false)); break;
                case 10:
                    map = M("####.####", "####.####", "####.####", "####.####", "#########", "#########", "#########", "#########", "#########");
                    _timeline.Add((3f, () => { for (int x = 0; x < 9; x++) SetStone(x, 4, false); for (int y = 4; y < 9; y++) SetStone(0, y, false); }, false)); break;
                case 11:
                    map = M("####.####", "####.####", "#########", "#########", "#########", "#########", "#########", "#########", "#########");
                    _timeline.Add((2f, () => { var rng = new System.Random(5); for (int k = 0; k < 26; k++) SetStone(rng.Next(9), 2 + rng.Next(7), false); for (int y = 2; y < 9; y++) SetStone(4, y, y % 3 != 0 || y == 8 ? false : _stone[4, y]); }, false)); break;
                case 12:
                    map = M("####.####", "####.####", "####.####", "####.####", "####.####", "####.####", "####.####", "####.####", "####.####");
                    _tankAmount = 1500; break;
                case 13:
                    map = M("####.####", "####.####", "####.####", "##.....##", "##.....##", "####.####", "####.####", "####.####", "####.####");
                    _timeline.Add((3f, () => SetStone(4, 8, true), false));
                    _timeline.Add((9f, () => SetStone(4, 8, false), false)); break;
                case 14: map = M("####.####", "####.####", "####.####", "#..#.#..#", "#..#.#..#", "#..#.#..#", "#.......#", "#########", "#########"); break;
                case 15:
                {
                    var rows = new List<string>();
                    var rng = new System.Random(11);
                    for (int y = 0; y < 16; y++)
                    {
                        var c = new char[16];
                        for (int x = 0; x < 16; x++) c[x] = (y < 2 && x == 8) || rng.NextDouble() < 0.55 ? '.' : '#';
                        rows.Add(new string(c));
                    }
                    map = rows.ToArray(); break;
                }
                default: map = M("####.####", "####.####", "####.####", "####.####", "####.####", "####.####", "####.####", "####.####", "####.####"); break;
            }
            _title = Names[Mathf.Clamp(n, 1, 15)];
            Build(map);
        }

        private static string[] M(params string[] rows) => rows;

        private void Build(string[] map)
        {
            _bh = map.Length; _bw = map[0].Length;
            _stone = new bool[_bw, _bh];
            for (int y = 0; y < _bh; y++) for (int x = 0; x < _bw; x++) _stone[x, y] = map[y][x] == '#';
            _source = _bw / 2;
            _cam.orthographicSize = Mathf.Max((_bh + 4f) * 0.5f + 0.5f, (_bw + 2.5f) * 0.5f / Mathf.Max(0.3f, _cam.aspect)); // dikey ekranda da tahta sığar
            _cam.transform.position = new Vector3(0f, -0.5f, -10f);
            var p = FluidSimulationProfile.Load(Quality);
            float left = -_bw * 0.5f, top = _bh * 0.5f;
            var rect = Rect.MinMaxRect(left - 1f, -_bh * 0.5f - 3f, left + _bw + 1f, top + 1f);
            _w = FluidWorld.Create(p, rect, 1f, 1f, _tankAmount);
            _w.SetSource(left + _source + 0.07f, left + _source + 0.93f, 0);
            _w.Pressure = 1f;
            _fx.Clear();
            _t = 0f;
            RebuildObstacles();
            DrawStones();
        }

        private float BoardL => -_bw * 0.5f;
        private float BoardTop => _bh * 0.5f;
        private bool Open(int x, int y) => x >= 0 && y >= 0 && x < _bw && y < _bh && !_stone[x, y];

        private void SetStone(int x, int y, bool on)
        {
            if (x < 0 || y < 0 || x >= _bw || y >= _bh) return;
            _stone[x, y] = on;
            RebuildObstacles();
            DrawStones();
        }

        private void RebuildObstacles()
        {
            const float ins = 0.07f;
            _w.BuildObstacles(p =>
            {
                float bx = p.x - BoardL, by = BoardTop - p.y;
                if (by < 0f) return !(bx > _source + ins && bx < _source + 1f - ins); // üstte yalnız gider
                if (bx < 0f || bx >= _bw) return by < _bh; // tahtanın yanları
                if (by >= _bh) return !_drainOpen && by < _bh + 0.5f; // alt: açık (kapalı senaryosunda bir şerit)
                int cx = (int)bx, cy = (int)by;
                if (Open(cx, cy)) return false;
                float fx = bx - cx, fy = by - cy;
                if (Open(cx - 1, cy) && fx < ins) return false;
                if (Open(cx + 1, cy) && fx > 1f - ins) return false;
                if (Open(cx, cy - 1) && fy < ins) return false;
                if (Open(cx, cy + 1) && fy > 1f - ins) return false;
                return true;
            });
        }

        private void DrawStones()
        {
            int k = 0;
            for (int y = 0; y < _bh; y++)
            for (int x = 0; x < _bw; x++)
            {
                if (!_stone[x, y]) continue;
                SpriteRenderer sr;
                if (k < _stones.Count) sr = _stones[k];
                else { sr = new GameObject("Stone").AddComponent<SpriteRenderer>(); sr.transform.SetParent(transform, false); sr.sprite = _white; _stones.Add(sr); }
                k++;
                sr.gameObject.SetActive(true);
                sr.color = StoneColors[(x * 7 + y * 3) % 3];
                sr.sortingOrder = 10;
                sr.transform.position = new Vector3(BoardL + x + 0.5f, BoardTop - y - 0.5f, 0f);
                sr.transform.localScale = new Vector3(0.86f, 0.86f, 1f);
            }
            for (; k < _stones.Count; k++) _stones[k].gameObject.SetActive(false);
        }

        private void Update()
        {
            for (int i = 0; i < 15; i++)
            {
                KeyCode key = i < 9 ? KeyCode.Alpha1 + i : i == 9 ? KeyCode.Alpha0 : i == 10 ? KeyCode.Q : i == 11 ? KeyCode.W : i == 12 ? KeyCode.E : i == 13 ? KeyCode.R : KeyCode.T;
                if (Input.GetKeyDown(key)) Load(i + 1);
            }
            if (Input.GetKeyDown(KeyCode.Space)) Load(Array.IndexOf(Names, _title));
            if (Input.GetMouseButtonDown(0))
            {
                var wp = _cam.ScreenToWorldPoint(Input.mousePosition);
                int cx = Mathf.FloorToInt(wp.x - BoardL), cy = Mathf.FloorToInt(BoardTop - wp.y);
                if (cx >= 0 && cy >= 0 && cx < _bw && cy < _bh) SetStone(cx, cy, !_stone[cx, cy]);
            }
            float dt = Time.deltaTime;
            _t += dt;
            for (int i = 0; i < _timeline.Count; i++)
                if (!_timeline[i].done && _t >= _timeline[i].at) { _timeline[i].act(); _timeline[i] = (_timeline[i].at, _timeline[i].act, true); }
            _w.Pressure = Mathf.Clamp01((float)(_w.TankMass / Math.Max(1.0, _w.TankInitial)) * 0.8f + 0.2f);
            _w.Tick(dt, true);
            _fx.Update(_w, dt, _w.Profile.SplashIntensity);
        }

        /// <summary>Toplu yakalama: senaryoyu kurar, sabit 60 kare/sn ilerletir ve çizer (Start çağrılmamışsa kurar).</summary>
        public string SimulateForCapture(int scenario, float sec)
        {
            if (_r == null) Start();
            Load(scenario);
            for (float t = 0f; t < sec; t += 1f / 60f)
            {
                _t += 1f / 60f;
                for (int i = 0; i < _timeline.Count; i++)
                    if (!_timeline[i].done && _t >= _timeline[i].at) { _timeline[i].act(); _timeline[i] = (_timeline[i].at, _timeline[i].act, true); }
                _w.Pressure = Mathf.Clamp01((float)(_w.TankMass / Math.Max(1.0, _w.TankInitial)) * 0.8f + 0.2f);
                _w.Tick(1f / 60f, true);
                _fx.Update(_w, 1f / 60f, _w.Profile.SplashIntensity);
            }
            _r.Render(_w, _cam, _fx, "water", -0.5f);
            return _title + "\n" + _dbg.Text();
        }

        private void LateUpdate() => _r.Render(_w, _cam, _fx, "water", -0.5f);

        private void OnGUI()
        {
            var st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 45) };
            GUI.Label(new Rect(Screen.width * 0.35f, 8, Screen.width * 0.65f, 40), _title, st);
            GUI.Label(new Rect(Screen.width * 0.35f, 8 + st.fontSize * 1.4f, Screen.width * 0.65f, 40), "1–9, 0, Q–T senaryo · Boşluk yeniden · tık taş", st);
        }
    }
}
