using System;
using System.Collections.Generic;
using System.IO;
using KatKat.UI;
using UnityEditor;
using UnityEngine;
using K = KatKat.UI.RunItemKind;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-03 koşu parkuru düzenleyici (teknik belge §22): gezegen, tohum, seviye, ayna; segment, öğe ve alternatif
    /// güzergâh düzenleme; denetim (<see cref="RunCourseCheck"/>: çözülebilirlik, görünürlük, rampa, geometri) — sorunlu
    /// yerler haritada kırmızı/sarı; rampa sıçrama bilgisi; Resources/LaneRun/Courses altına doğrulanmış varlık olarak kaydet.
    /// Menü: KatKat/Koşu parkuru düzenleyici. Toplu: <see cref="BuildGreenHillBatch"/>.
    /// </summary>
    public sealed class RunnerTrackEditor : EditorWindow
    {
        private static readonly string[] Worlds = { "Yeşil Tepe", "Kayalı Ada", "Fenerli Bahçe", "Küre Şehir", "Bulut Adası", "Kristal Çöl", "Kızıl Gezegen", "Kristal Ay", "Neon Gezegen" };
        public const string Dir = "Assets/KatKat/Resources/LaneRun/Courses";
        public static string IdFor(int world) => world == 0 ? "yesil_tepe" : "gezegen_" + world;

        private int _world, _seed = LaneRunScenario.GreenHillSeed, _level = 1;
        private bool _mirror, _showSegs, _showBranches = true, _showRamps;
        private RunCourse _c;
        private RunTrack _tr;
        private List<RunIssue> _issues = new List<RunIssue>();
        private RunValidation _val;
        private int _sel = -1;
        private float _view, _ppm = 5f;
        private Vector2 _scroll, _issueScroll;
        private K _addKind = K.Block;
        private RunCourseAsset _asset;

        [MenuItem("KatKat/Koşu parkuru düzenleyici")]
        public static void Open() => GetWindow<RunnerTrackEditor>("Koşu parkuru");

        private void OnEnable() { if (_c == null) Generate(); }

        private void Generate()
        {
            _c = LaneRunScenario.GreenHill(_seed, _level, _mirror);
            Changed(false);
        }

        private void Changed(bool validate)
        {
            _tr = new RunTrack(_c.Segs);
            _issues = RunCourseCheck.Run(_c, validate);
            if (validate) _val = LaneRunValidate.Check(_c);
            Repaint();
        }

        private void OnGUI()
        {
            if (_c == null) Generate();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                _world = EditorGUILayout.Popup(_world, Worlds, EditorStyles.toolbarPopup, GUILayout.Width(120));
                GUILayout.Label("Tohum", GUILayout.Width(40));
                _seed = EditorGUILayout.IntField(_seed, GUILayout.Width(50));
                GUILayout.Label("Seviye", GUILayout.Width(42));
                _level = EditorGUILayout.IntField(_level, GUILayout.Width(40));
                _mirror = GUILayout.Toggle(_mirror, "Ayna", EditorStyles.toolbarButton, GUILayout.Width(44));
                if (GUILayout.Button("Üret", EditorStyles.toolbarButton, GUILayout.Width(44))) Generate();
                if (GUILayout.Button("Sonraki geçerli tohum", EditorStyles.toolbarButton))
                {
                    int s = LaneRunScenario.FindValidSeed(_seed + 1, 40, out _);
                    if (s >= 0) { _seed = s; Generate(); } else ShowNotification(new GUIContent("40 tohumda hatasız parkur yok"));
                }
                if (GUILayout.Button("Yeşil Vadi (eski)", EditorStyles.toolbarButton)) { _c = LaneRunCourses.GreenValley(_level, _mirror); Changed(false); }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Doğrula", EditorStyles.toolbarButton, GUILayout.Width(60))) Changed(true);
                if (GUILayout.Button("Kaydet", EditorStyles.toolbarButton, GUILayout.Width(56))) Save(_c, _world, true);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _asset = (RunCourseAsset)EditorGUILayout.ObjectField("Varlık", _asset, typeof(RunCourseAsset), false);
                if (_asset != null && GUILayout.Button("Yükle", GUILayout.Width(60))) { _c = _asset.ToCourse(); _world = _asset.World; _seed = _asset.Seed; Changed(false); }
            }
            float secs = _c.Length / Mathf.Max(1f, _c.Speed);
            int err = RunCourseCheck.Errors(_issues);
            EditorGUILayout.LabelField($"{_c.Name}  {_c.Length:0} m  ≈{secs:0} sn  öğe {_c.Items.Count}  güzergâh {_c.Branches.Count}  tohum {_c.Seed} s{_c.Version}  " +
                $"hata {err}  uyarı {_issues.Count - err}" + (_val != null ? "  |  " + _val : ""), EditorStyles.miniBoldLabel);

            DrawMap();
            using (new EditorGUILayout.HorizontalScope())
            {
                _view = GUILayout.HorizontalSlider(_view, 0f, Mathf.Max(0f, _c.Length - 40f));
                GUILayout.Label("m/piksel", GUILayout.Width(56));
                _ppm = GUILayout.HorizontalSlider(_ppm, 2f, 16f, GUILayout.Width(90));
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawSelected();
            DrawAdd();
            DrawIssues();
            DrawBranches();
            DrawRamps();
            DrawSegs();
            EditorGUILayout.EndScrollView();
        }

        // ---- Harita ---------------------------------------------------------------------------------------

        private static Color KindColor(K k)
        {
            switch (k)
            {
                case K.Star: return new Color(1f, 0.85f, 0.2f);
                case K.Moves: return new Color(0.3f, 0.95f, 0.9f);
                case K.Rocket: return new Color(1f, 0.55f, 0.2f);
                case K.Ramp: case K.BigRamp: return new Color(0.6f, 0.75f, 1f);
                case K.LowWall: case K.Log: case K.Hole: return new Color(0.95f, 0.5f, 0.85f);
                case K.Arch: case K.Branch: return new Color(0.65f, 0.45f, 1f);
                case K.Mover: case K.Gate: return new Color(1f, 0.35f, 0.35f);
                case K.Tree: case K.BigRock: case K.Waterfall: return new Color(0.4f, 0.55f, 0.4f, 0.5f);
            }
            return new Color(0.85f, 0.85f, 0.85f);
        }

        private void DrawMap()
        {
            var r = GUILayoutUtility.GetRect(10, 230, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, new Color(0.13f, 0.14f, 0.16f));
            float X(float s) => r.x + 8f + (s - _view) * _ppm;
            float laneH = 26f, top = r.y + 30f;
            float Row(int lane, int track) => track > 0 ? top - 4f + (_mirror || BranchLaneFor(track) == 0 ? -1 : 3) * laneH + (BranchLaneFor(track) == 0 ? 0f : 4f) : top + lane * laneH;
            // Yüzey bantları.
            for (float s = Mathf.Max(0f, _view); s < _c.Length && X(s) < r.xMax; s += 1f)
            {
                var surf = _tr.Surf(s);
                var col = surf == RunSurf.Gap ? new Color(0.05f, 0.05f, 0.08f) : surf == RunSurf.Bridge ? new Color(0.35f, 0.26f, 0.17f) : new Color(0.2f, 0.3f, 0.2f);
                EditorGUI.DrawRect(new Rect(X(s), top, _ppm + 0.5f, laneH * 3f), col);
            }
            for (int l = 1; l < 3; l++) EditorGUI.DrawRect(new Rect(r.x, top + l * laneH, r.width, 1f), new Color(1f, 1f, 1f, 0.15f));
            foreach (var b in _c.Branches)
            {
                float y = Row(b.Lane, b.Id);
                EditorGUI.DrawRect(new Rect(X(b.S0), y, (b.S1 - b.S0) * _ppm, laneH - 2f), new Color(0.45f, 0.33f, 0.2f, 0.8f));
                GUI.Label(new Rect(X(b.S0) + 2f, y, 160f, 16f), $"güzergâh {b.Id} (şerit {b.Lane})", EditorStyles.miniLabel);
            }
            // Yükseklik profili (alt bant) ve 10 m çizgileri.
            float py = top + laneH * 3f + 12f, ph = r.yMax - py - 4f;
            float minY = _tr.MinY, maxY = Mathf.Max(_tr.MaxY, minY + 1f);
            Handles.color = new Color(0.6f, 0.85f, 1f);
            Vector3 prev = Vector3.zero;
            for (float s = Mathf.Max(0f, _view); s < _c.Length && X(s) < r.xMax; s += 1f)
            {
                var p = new Vector3(X(s), py + ph - (_tr.H(s) - minY) / (maxY - minY) * ph, 0f);
                if (s > _view + 0.5f) Handles.DrawLine(prev, p);
                prev = p;
                if (Mathf.Repeat(s, 10f) < 0.5f) GUI.Label(new Rect(X(s), r.y + 2f, 40f, 14f), s.ToString("0"), EditorStyles.miniLabel);
            }
            // Öğeler.
            var e = Event.current;
            for (int i = 0; i < _c.Items.Count; i++)
            {
                var it = _c.Items[i];
                float x0 = X(it.S);
                if (x0 < r.x - 20f || x0 > r.xMax) continue;
                float w = Mathf.Max(3f, (it.Kind == K.Hole || it.Kind == K.Ramp || it.Kind == K.BigRamp ? it.Len : it.Kind == K.Star ? 0.5f : 0.9f) * _ppm);
                bool deco = it.Kind == K.Tree || it.Kind == K.BigRock || it.Kind == K.Waterfall;
                for (int l = it.Lane; l <= it.Lane2; l++)
                {
                    float y = Row(l, it.Track) + (it.Kind == K.Star ? laneH * 0.5f - 3f : deco ? -10f : 3f);
                    var rr = new Rect(x0, y, w, it.Kind == K.Star ? 6f : deco ? 6f : laneH - 8f);
                    EditorGUI.DrawRect(rr, KindColor(it.Kind));
                    if (i == _sel) Handles.DrawSolidRectangleWithOutline(new Rect(rr.x - 2f, rr.y - 2f, rr.width + 4f, rr.height + 4f), Color.clear, Color.white);
                    if (e.type == EventType.MouseDown && rr.Contains(e.mousePosition)) { _sel = i; e.Use(); Repaint(); }
                }
            }
            // Sorunlar: dikey işaret (kırmızı hata, sarı uyarı).
            foreach (var iss in _issues)
            {
                float x0 = X(iss.S);
                if (x0 < r.x || x0 > r.xMax) continue;
                var col = iss.Level == RunIssueLevel.Error ? new Color(1f, 0.2f, 0.2f, 0.85f) : new Color(1f, 0.85f, 0.2f, 0.6f);
                EditorGUI.DrawRect(new Rect(x0 - 1f, r.y + 16f, 3f, laneH * 3f + 18f), col);
                var tip = new Rect(x0 - 5f, r.y + 14f, 10f, 10f);
                GUI.Label(tip, new GUIContent("", iss.ToString()));
            }
        }

        private int BranchLaneFor(int id) { var b = _c.BranchById(id); return b != null ? b.Lane : 2; }

        // ---- Seçili öğe, ekleme --------------------------------------------------------------------------

        private void DrawSelected()
        {
            if (_sel < 0 || _sel >= _c.Items.Count) return;
            var it = _c.Items[_sel];
            EditorGUILayout.LabelField($"Seçili öğe #{_sel}", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            it.Kind = (K)EditorGUILayout.EnumPopup("Tür", it.Kind);
            it.S = EditorGUILayout.FloatField("S (m)", it.S);
            it.Lane = EditorGUILayout.IntSlider("Şerit", it.Lane, 0, 2);
            it.Lane2 = EditorGUILayout.IntSlider("Son şerit", Mathf.Max(it.Lane, it.Lane2), it.Lane, 2);
            it.Y = EditorGUILayout.FloatField("Y", it.Y);
            it.Len = EditorGUILayout.FloatField("Uzunluk", it.Len);
            it.Param = EditorGUILayout.FloatField("Param", it.Param);
            it.Phase = EditorGUILayout.Slider("Faz", it.Phase, 0f, 1f);
            it.Track = EditorGUILayout.IntField("Yol (0 ana)", it.Track);
            if (EditorGUI.EndChangeCheck()) { _c.Items[_sel] = it; Changed(false); }
            if (RunObstacles.IsObstacle(it.Kind)) EditorGUILayout.HelpBox(RunObstacles.Def(it, _c.Speed) + $"  uyarı mesafesi {RunObstacles.Def(it, _c.Speed).WarningDistance:0.0} m" +
                (RunCourseCheck.Visible(_c, _tr, it, _c.Speed, out string why) ? "  görünür" : "  GÖRÜNMÜYOR: " + why), MessageType.None);
            if (GUILayout.Button("Sil", GUILayout.Width(60))) { _c.Items.RemoveAt(_sel); _sel = -1; Changed(false); }
        }

        private void DrawAdd()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                _addKind = (K)EditorGUILayout.EnumPopup("Yeni öğe", _addKind);
                if (GUILayout.Button("Görünümün ortasına ekle", GUILayout.Width(170)))
                {
                    float s = _view + position.width * 0.5f / _ppm;
                    _c.Add(_addKind, s, 1, _addKind == K.Star || _addKind == K.Moves ? 0.9f : 0f, _addKind == K.Ramp ? 3f : 0f, _addKind == K.Ramp ? LaneRunCourses.RampVy : 0f);
                    _sel = _c.Items.Count - 1;
                    Changed(false);
                }
            }
        }

        private void DrawIssues()
        {
            EditorGUILayout.LabelField($"Denetim ({_issues.Count})", EditorStyles.boldLabel);
            var red = new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(1f, 0.4f, 0.4f) } };
            var yel = new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(1f, 0.85f, 0.35f) } };
            foreach (var iss in _issues)
                if (GUILayout.Button(iss.ToString(), iss.Level == RunIssueLevel.Error ? red : yel)) _view = Mathf.Max(0f, iss.S - 20f);
        }

        private void DrawBranches()
        {
            _showBranches = EditorGUILayout.Foldout(_showBranches, $"Alternatif güzergâhlar ({_c.Branches.Count})");
            if (!_showBranches) return;
            EditorGUI.BeginChangeCheck();
            for (int i = 0; i < _c.Branches.Count; i++)
            {
                var b = _c.Branches[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("#" + b.Id, GUILayout.Width(26));
                    b.Lane = EditorGUILayout.IntSlider(b.Lane, 0, 2, GUILayout.Width(120));
                    b.S0 = EditorGUILayout.FloatField(b.S0, GUILayout.Width(50));
                    b.S1 = EditorGUILayout.FloatField(b.S1, GUILayout.Width(50));
                    b.Offset = EditorGUILayout.FloatField(b.Offset, GUILayout.Width(40));
                    b.Height = EditorGUILayout.FloatField(b.Height, GUILayout.Width(40));
                    if (GUILayout.Button("Sil", GUILayout.Width(36))) { _c.Branches.RemoveAt(i); break; }
                }
            }
            if (GUILayout.Button("Güzergâh ekle", GUILayout.Width(120)))
                _c.Branches.Add(new RunBranch { Id = _c.Branches.Count + 1, S0 = _view + 10f, S1 = _view + 70f });
            if (EditorGUI.EndChangeCheck()) Changed(false);
        }

        private void DrawRamps()
        {
            _showRamps = EditorGUILayout.Foldout(_showRamps, "Rampalar");
            if (!_showRamps) return;
            foreach (var it in _c.Items)
                if (it.Kind == K.Ramp || it.Kind == K.BigRamp) EditorGUILayout.LabelField(RunRamp.Info(_c, _tr, it, _c.Speed).ToString(), EditorStyles.miniLabel);
        }

        private void DrawSegs()
        {
            _showSegs = EditorGUILayout.Foldout(_showSegs, $"Segmentler ({_c.Segs.Count})");
            if (!_showSegs) return;
            EditorGUI.BeginChangeCheck();
            float at = 0f;
            for (int i = 0; i < _c.Segs.Count; i++)
            {
                var g = _c.Segs[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label($"{at:0}", GUILayout.Width(34));
                    g.Len = EditorGUILayout.FloatField(g.Len, GUILayout.Width(44));
                    g.Turn = EditorGUILayout.FloatField(g.Turn, GUILayout.Width(44));
                    g.Rise = EditorGUILayout.FloatField(g.Rise, GUILayout.Width(44));
                    g.Surf = (RunSurf)EditorGUILayout.EnumPopup(g.Surf, GUILayout.Width(70));
                    _c.Segs[i] = g;
                    if (GUILayout.Button("Sil", GUILayout.Width(36))) { _c.Segs.RemoveAt(i); break; }
                }
                at += g.Len;
            }
            if (GUILayout.Button("Segment ekle", GUILayout.Width(120))) _c.Seg(20f);
            if (EditorGUI.EndChangeCheck()) Changed(false);
        }

        // ---- Kayıt ----------------------------------------------------------------------------------------

        /// <summary>Denetler ve Resources/LaneRun/Courses altına kaydeder. Hata varsa Validated=false (oyun kullanmaz).</summary>
        public static RunCourseAsset Save(RunCourse c, int world, bool interactive)
        {
            var issues = RunCourseCheck.Run(c);
            var v = LaneRunValidate.Check(c);
            int err = RunCourseCheck.Errors(issues);
            Directory.CreateDirectory(Dir);
            string path = Dir + "/" + IdFor(world) + ".asset";
            var a = AssetDatabase.LoadAssetAtPath<RunCourseAsset>(path);
            bool fresh = a == null;
            if (fresh) a = ScriptableObject.CreateInstance<RunCourseAsset>();
            a.From(c, world);
            a.Validated = err == 0 && v.Solvable;
            a.Summary = $"{v}  hata {err} uyarı {issues.Count - err}";
            a.ValidatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            if (fresh) AssetDatabase.CreateAsset(a, path); else EditorUtility.SetDirty(a);
            AssetDatabase.SaveAssets();
            Debug.Log($"[KatKat] parkur kaydedildi {path}: doğrulandı={a.Validated} {a.Summary}");
            if (interactive && !a.Validated) EditorUtility.DisplayDialog("Koşu parkuru", $"Kaydedildi ama doğrulanmadı ({err} hata); oyun bu varlığı kullanmaz.", "Tamam");
            return a;
        }

        /// <summary>Toplu: hatasız ilk Yeşil Tepe tohumunu bulur, kaydeder, denetim listesini Logs/batch/yesil_tepe.txt'e yazar.</summary>
        public static void BuildGreenHillBatch()
        {
            int code = 0;
            try
            {
                int seed = LaneRunScenario.FindValidSeed(LaneRunScenario.GreenHillSeed, 60, out var issues);
                var lines = new List<string>();
                if (seed < 0)
                {
                    // Hatasız yok: ilk tohumun sorunlarını yaz.
                    var c0 = LaneRunScenario.GreenHill(LaneRunScenario.GreenHillSeed);
                    foreach (var i in RunCourseCheck.Run(c0)) lines.Add(i.ToString());
                    Debug.LogError("[KatKat] Yeşil Tepe: 60 tohumda hatasız parkur yok");
                    code = 2;
                }
                else
                {
                    var c = LaneRunScenario.GreenHill(seed);
                    var a = Save(c, 0, false);
                    lines.Add($"tohum {seed}  {c.Length:0} m ≈{c.Length / c.Speed:0.0} sn  {a.Summary}");
                    foreach (var i in issues) lines.Add(i.ToString());
                    foreach (var it in c.Items) if (it.Kind == K.Ramp || it.Kind == K.BigRamp) lines.Add(RunRamp.Info(c, new RunTrack(c.Segs), it, c.Speed).ToString());
                }
                Directory.CreateDirectory("Logs/batch");
                File.WriteAllLines("Logs/batch/yesil_tepe.txt", lines);
            }
            catch (Exception e) { Debug.LogError("[KatKat] Yeşil Tepe üretimi: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>Toplu: verilen tohum aralığının denetim özetini yazar (tasarım ayarı için).</summary>
        public static void ReportSeedsBatch()
        {
            var lines = new List<string>();
            for (int seed = 1; seed <= 12; seed++)
            {
                var c = LaneRunScenario.GreenHill(seed);
                var iss = RunCourseCheck.Run(c);
                lines.Add($"== tohum {seed}: {c.Length:0} m ≈{c.Length / c.Speed:0.0} sn hata {RunCourseCheck.Errors(iss)}");
                foreach (var i in iss) lines.Add("   " + i);
            }
            Directory.CreateDirectory("Logs/batch");
            File.WriteAllLines("Logs/batch/tohumlar.txt", lines);
            EditorApplication.Exit(0);
        }
    }
}
