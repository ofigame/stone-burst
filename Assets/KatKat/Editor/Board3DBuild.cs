using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-04 gerçek 3D oyun tahtası (kullanıcı: "Stone Burst – Gerçek 3D Katmanlı Oyun Tahtası Mimarisi"): Tripo taş ve tepsi
    /// modellerini (Art3D/Stones/*.fbx) ölçer, ortak standarda getirir. Taş: genişlik X 1, derinlik Z 1, yükseklik Y StoneHeight,
    /// üst yüz +Y, pivot alt yüz merkezi. Tepsi: eğik üretilmiş model temel bileşenlerle düzleştirilir; iç taban yüksekliği ve iç
    /// genişlik ölçülür. Komut: tools/unity.ps1 board3d-measure (yalnız rapor + tanı kareleri).
    /// </summary>
    public static class Board3DBuild
    {
        private const string Src = "Assets/KatKat/Art3D/Stones/";
        private const string TrayDir = "Assets/KatKat/Art3D/Tray3D/";
        /// <summary>Tepsi temiz taban rengi (referans görseldeki turkuaz; Gamma'da ışıkla ~1,4 kat açılır).</summary>
        private static readonly Color TrayBase = new Color(0.065f, 0.39f, 0.46f);
        /// <summary>Yeni Tripo tepsisi temel bileşenle düzleştirilsin mi (ağ yatık geldiyse).</summary>
        private const bool TrayStraightenNew = true;
        public static readonly string[] StoneNames = { "kirmizi", "turkuaz", "mor", "inci", "mavi" };

        /// <summary>Tripo taş ağı: kalınlık Z, sembollü üst yüz +Z; sembolün üstü -Y. Bu dönüş üst yüzü +Y'ye, sembolün üstünü +Z'ye (kameradan uzağa) çevirir.</summary>
        public static readonly Quaternion StoneFix = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(-90f, 0f, 0f);

        public static Mesh LoadMesh(string name)
        {
            Mesh mesh = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Src + name + ".fbx"))
                if (o is Mesh m && (mesh == null || m.vertexCount > mesh.vertexCount)) mesh = m;
            if (mesh == null) throw new System.Exception("ağ yok: " + name);
            return mesh;
        }

        public static void MeasureBatch()
        {
            try
            {
                var sb = new StringBuilder("# 3D model ölçümleri\n\n| Model | Köşe | Üçgen | Alt ağ | Ham sınır (x × y × z) | Düzeltilmiş (G × Y × D) |\n|---|---|---|---|---|---|\n");
                foreach (var n in StoneNames)
                {
                    var m = LoadMesh(n);
                    var b = m.bounds;
                    var fixedB = BoundsOf(m.vertices.Select(v => StoneFix * v));
                    sb.AppendLine($"| {n} | {m.vertexCount} | {m.triangles.Length / 3} | {m.subMeshCount} | {b.size.x:0.###} × {b.size.y:0.###} × {b.size.z:0.###} | {fixedB.size.x:0.###} × {fixedB.size.y:0.###} × {fixedB.size.z:0.###} |");
                }
                var tm = LoadMesh("tepsi");
                var rot = TrayStraighten(tm, out var c);
                var tv = tm.vertices.Select(v => rot * (v - c)).ToArray();
                var tb = BoundsOf(tv);
                sb.AppendLine($"| tepsi | {tm.vertexCount} | {tm.triangles.Length / 3} | {tm.subMeshCount} | {tm.bounds.size.x:0.###} × {tm.bounds.size.y:0.###} × {tm.bounds.size.z:0.###} | {tb.size.x:0.###} × {tb.size.y:0.###} × {tb.size.z:0.###} |");
                // Tepsi kesitleri: orta çizgi boyunca (|z| küçük) x'e göre en yüksek nokta; taban yüksekliği ve iç kenar.
                sb.AppendLine("\n## Tepsi kesiti (düzeltilmiş, genişlik birimi; x boyunca en yüksek y, orta şerit |z| < %5)\n");
                sb.AppendLine(Profile(tv, tb, true));
                sb.AppendLine("\n## Tepsi kesiti (z boyunca, orta şerit |x| < %5)\n");
                sb.AppendLine(Profile(tv, tb, false));
                File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), "Logs/board3d_models.md"), sb.ToString());
                Debug.Log("[KatKat] board3d-measure\n" + sb);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        private const string ArtOut = "Assets/KatKat/Art3D/Board3D/";
        private const string ResOut = "Assets/KatKat/Resources/Board3D/";

        /// <summary>
        /// Prefab standardı: Stone_&lt;renk&gt; (kök StoneView3D + BoxCollider, çocuk Visual: birim ağ), Tray (TrayView3D, düzleştirilmiş
        /// ağ, BoardFloorAnchor), BoardVisualSettings. Komut: tools/unity.ps1 board3d-build. Rapor Logs/board3d_models.md.
        /// </summary>
        public static void BuildBatch()
        {
            try
            {
                Directory.CreateDirectory(ArtOut);
                Directory.CreateDirectory(ResOut);
                var sb = new StringBuilder("# 3D tahta prefabları\n\n");
                // Dokular: 2048 (Tripo atlası 2048; taş adaları atlasın küçük bir kısmı, 1024'te bulanıklaşıyordu — kullanıcı 2026-12-04
                // "çözünürlüğü kötü"); eğik bakışta keskin kalsın diye üç çizgili süzme ve yönsel (anisotropic) süzme.
                foreach (var n in StoneNames.Concat(new[] { "tepsi" }))
                {
                    var ti = (TextureImporter)AssetImporter.GetAtPath(Src + n + "_basecolor.png");
                    if (ti == null) continue;
                    if (ti.maxTextureSize != 2048 || ti.anisoLevel != 8 || ti.filterMode != FilterMode.Trilinear)
                    {
                        ti.maxTextureSize = 2048; ti.anisoLevel = 8; ti.filterMode = FilterMode.Trilinear; ti.mipmapEnabled = true;
                        ti.SaveAndReimport();
                    }
                }
                var settings = AssetDatabase.LoadAssetAtPath<KatKat.Board3D.BoardVisualSettings>(ResOut + "BoardVisualSettings.asset");
                if (settings == null)
                {
                    settings = ScriptableObject.CreateInstance<KatKat.Board3D.BoardVisualSettings>();
                    AssetDatabase.CreateAsset(settings, ResOut + "BoardVisualSettings.asset");
                }
                // 2026-12-04 kullanıcının smart mesh modelleri (Art3D/Smart: dörtgen, dokusuz küp ve tepsi) varsa onlar: renk ve simge
                // kabartması koddan (Board3DSmart). Yoksa eski Tripo dokulu taşlar.
                bool smart = Board3DSmart.Available;
                sb.AppendLine(smart ? "Kaynak: smart mesh (Art3D/Smart)" : "Kaynak: Tripo dokulu (Art3D/Stones)");
                foreach (var n in StoneNames)
                {
                    float ratio = settings.StoneHeight / settings.StoneWidth;
                    var mesh = smart ? Board3DSmart.BakeStone(Board3DSmart.LoadMesh("tas"), n, ratio, true, sb) : BakeStone(LoadMesh(n));
                    mesh = SaveAsset(mesh, ArtOut + "stone_" + n + ".asset");
                    // Gömülü taş: düz üst, simgesiz (yığında üstteki taş tam oturur).
                    Mesh flatMesh = smart ? SaveAsset(Board3DSmart.BakeStone(Board3DSmart.LoadMesh("tas"), n, ratio, false, sb), ArtOut + "stone_" + n + "_flat.asset") : null;
                    var mats = smart ? SmartStoneMaterials(n, settings) : new[] { StoneMaterial(n, settings) };
                    var root = new GameObject("Stone_" + n);
                    var view = root.AddComponent<KatKat.Board3D.StoneView3D>();
                    var col = root.AddComponent<BoxCollider>();
                    var vis = new GameObject("Visual");
                    vis.transform.SetParent(root.transform, false);
                    vis.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = vis.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = mats;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    mr.receiveShadows = true;
                    view.Bind(vis.transform, col);
                    view.BindMeshes(flatMesh != null ? mesh : null, flatMesh);
                    view.ApplySize(settings);
                    PrefabUtility.SaveAsPrefabAsset(root, ResOut + "Stone_" + n + ".prefab");
                    Object.DestroyImmediate(root);
                    sb.AppendLine($"- Stone_{n}: {mesh.vertexCount} köşe, {mesh.triangles.Length / 3} üçgen, sınır {mesh.bounds.size.x:0.###} × {mesh.bounds.size.y:0.###} × {mesh.bounds.size.z:0.###}");
                }
                // Hücre yuvası malzemesi: mat, aynasal parlama ve yansıma kapalı (açık renk karo ışıkta beyaza patlamasın). Resources'ta:
                // anahtar sözcüklü gölgelendirici türevi derlemeye girsin.
                var slot = new Material(Shader.Find("Standard")) { name = "Slot", enableInstancing = true };
                slot.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                slot.SetFloat("_SpecularHighlights", 0f);
                slot.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
                slot.SetFloat("_GlossyReflections", 0f);
                slot.SetFloat("_Glossiness", 0.2f);
                slot.SetFloat("_Metallic", 0f);
                slot.color = settings.SlotColor;
                SaveAsset(slot, ResOut + "Slot.mat");
                // Tepsi.
                // 2026-12-04 (kullanıcı: "tepsi olarak bunu kullan", tepsi_3d.zip): Art3D/Tray3D/tepsi.fbx varsa o (Tripo, dokulu).
                bool tray3d = File.Exists(TrayDir + "tepsi.fbx");
                var tsrc = tray3d ? AssetDatabase.LoadAllAssetsAtPath(TrayDir + "tepsi.fbx").OfType<Mesh>().OrderByDescending(x => x.vertexCount).First()
                    : smart ? Board3DSmart.LoadMesh("tepsi") : LoadMesh("tepsi");
                var tray = BakeTray(tsrc, tray3d ? TrayStraightenNew : !smart, out float floorY, out Rect inner, out float rim, out string tlog);
                tray = SaveAsset(tray, ArtOut + "tray.asset");
                // 2026-12-04 (kullanıcı: kenar üstüne ışık, iç zemine gölge-ışık): smart mesh tepside KatKat/Board3DTray (Standard ışık + gerçek gölge).
                var tmat = new Material(Shader.Find(tray3d ? "KatKat/Board3DTray" : "Standard")) { name = "tray" };
                if (tray3d)
                {
                    // 2026-12-04 revizyon (§7, §14): Tripo dokusu başka açıdan pişmiş ışık çizgileri ve koyu lekeler taşıyordu (tepsi
                    // içinde düzensiz karanlık alanlar). Temiz taban rengi: dokusuz tek turkuaz; gölge ve kenar koyuluğu gerçek ışıktan.
                    // Saten: hafif aynasal parlama açık, ortam yansıması kapalı (güçlü yansıma taşları bastırmasın).
                    tmat.color = TrayBase;
                    tmat.SetFloat("_ShadowAmount", 0.52f);
                    tmat.SetFloat("_EdgeShade", 0.34f);
                    tmat.SetFloat("_EdgeWidth", 0.16f);
                    tmat.SetFloat("_FloorLight", 0f);
                    tmat.SetFloat("_RimLight", 0.36f);
                    tmat.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
                    tmat.SetFloat("_GlossyReflections", 0f);
                }
                else if (smart)
                {
                    // Gamma uzayında Standard'ın yalıtkan yansıması %22 (doğrusalda %4): beyaz ortam tepsiyi solgun açık maviye
                    // çeviriyordu. Tepsi mat: yansıma ve parlama kapalı, kendi turkuaz tonunda.
                    tmat.color = Board3DSmart.TrayColor;
                    tmat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    tmat.SetFloat("_SpecularHighlights", 0f);
                    tmat.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
                    tmat.SetFloat("_GlossyReflections", 0f);
                }
                else tmat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Src + "tepsi_basecolor.png"));
                tmat.SetFloat("_Glossiness", 0.6f);
                tmat.SetFloat("_Metallic", 0.05f);
                tmat = SaveAsset(tmat, ArtOut + "tray.mat");
                var troot = new GameObject("Tray");
                var tview = troot.AddComponent<KatKat.Board3D.TrayView3D>();
                var tvis = new GameObject("Visual");
                tvis.transform.SetParent(troot.transform, false);
                var tmf = tvis.AddComponent<MeshFilter>();
                tmf.sharedMesh = tray;
                var tmr = tvis.AddComponent<MeshRenderer>();
                tmr.sharedMaterial = tmat;
                tmr.receiveShadows = true;
                var anchor = new GameObject("BoardFloorAnchor").transform;
                anchor.SetParent(troot.transform, false);
                anchor.localPosition = new Vector3(0f, floorY, 0f);
                tview.Bind(tray, tmf, anchor, floorY, inner, rim);
                PrefabUtility.SaveAsPrefabAsset(troot, ResOut + "Tray.prefab");
                Object.DestroyImmediate(troot);
                sb.AppendLine($"- Tray: {tray.vertexCount} köşe, {tray.triangles.Length / 3} üçgen, sınır {tray.bounds.size.x:0.###} × {tray.bounds.size.y:0.###} × {tray.bounds.size.z:0.###}; iç taban y {floorY:0.####}, iç alan x {inner.xMin:0.###}…{inner.xMax:0.###} z {inner.yMin:0.###}…{inner.yMax:0.###}, kenar {rim:0.###}");
                sb.AppendLine(tlog);
                AssetDatabase.SaveAssets();
                File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), "Logs/board3d_build.md"), sb.ToString());
                Debug.Log("[KatKat] board3d-build\n" + sb);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        /// <summary>Varlığı kaydeder (varsa içeriği kopyalanır, GUID ve başvurular korunur); diskteki varlığı döndürür.</summary>
        private static T SaveAsset<T>(T o, string path) where T : Object
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (old != null) { EditorUtility.CopySerialized(o, old); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(o, path);
            return AssetDatabase.LoadAssetAtPath<T>(path);
        }

        /// <summary>Smart mesh taş malzemeleri: gövde ve simge, dokusuz renk; kendi renginde hafif ışıma.</summary>
        /// <summary>Gamma uzayında taban rengi çarpanı: ana + dolgu + ortam ışığı toplamı ~1,5; açık renkler beyaza patlamasın.</summary>
        private const float TopAlbedo = 0.59f, SideAlbedo = 0.96f;

        private static Material[] SmartStoneMaterials(string n, KatKat.Board3D.BoardVisualSettings s)
        {
            // 2026-12-04 (kullanıcı: "Oyma simgelerin iç renkleri ile taşın rengi aynı olacak"): oyuk gövdeyle aynı renk.
            // 2026-12-04 (kullanıcı: "üst yüzeyine kristal taş görünümü"): renk dokuda (Board3DSmart.CrystalTexture), malzeme rengi beyaz;
            // ışıma haritası aynı doku. Oyuk da aynı dokuyu alır (iç rengi gövdeyle aynı).
            string texPath = ArtOut + "stone_" + n + "_yuz.png";
            var faceTex = Board3DSmart.FaceTexture(n);
            File.WriteAllBytes(texPath, faceTex.EncodeToPNG());
            string sidePath = ArtOut + "stone_" + n + "_yan.png";
            File.WriteAllBytes(sidePath, Board3DSmart.SideTexture(faceTex, n).EncodeToPNG());
            AssetDatabase.ImportAsset(sidePath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(sidePath) is TextureImporter si)
            {
                si.sRGBTexture = true;
                si.wrapModeU = TextureWrapMode.Mirror;
                si.wrapModeV = TextureWrapMode.Clamp;
                si.mipmapEnabled = true;
                si.anisoLevel = 4;
                si.textureCompression = TextureImporterCompression.CompressedHQ;
                si.SaveAndReimport();
            }
            var sideTex = AssetDatabase.LoadAssetAtPath<Texture2D>(sidePath);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
            {
                ti.sRGBTexture = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            // Üst yüz: 2B taş PNG'si büyük ölçüde ışıktan bağımsız (az yayınık + güçlü ışıma = PNG'nin kendi rengi; parlama ve yansıma
            // kapalı, PNG kendi parıltısını taşır). Işık yalnız hafif hacim verir.
            // 2026-12-04 revizyon (§13): üst yüz gerçek PBR — PNG taban rengi, cilalı (pürüzsüzlük StoneSmoothness), metalik değil,
            // aynasal parlama ve ortam yansıması açık; ışıma yalnız gölgede doygunluk için düşük (StoneEmission). Önceden %72 ışıma
            // PNG'yi ışıksız basıyordu (taş 2B çıkartma gibi duruyordu).
            var top = new Material(Shader.Find("Standard")) { name = "stone_" + n, enableInstancing = true };
            top.color = new Color(TopAlbedo, TopAlbedo, TopAlbedo, 1f);
            top.SetTexture("_MainTex", tex);
            top.SetFloat("_Glossiness", s.StoneSmoothness);
            top.SetFloat("_Metallic", s.StoneMetallic);
            top.EnableKeyword("_EMISSION");
            top.SetTexture("_EmissionMap", tex);
            top.SetColor("_EmissionColor", Color.white * s.StoneEmission);
            top.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            // Yanlar: taşın canlı düz rengi (açık tona çekilmez), kendi renginde ışıma; alttaki katmanlar okunur.
            var (body, _) = Board3DSmart.Colors(n);
            var side = new Material(Shader.Find("Standard")) { name = "stone_" + n + "_simge", enableInstancing = true };
            // Yan yüz: kristal desen dokusu (ortalaması gövde rengi); ton önceki düz renkle aynı.
            side.color = Color.white;
            side.SetTexture("_MainTex", sideTex);
            side.SetTexture("_EmissionMap", sideTex);
            side.SetFloat("_Glossiness", s.StoneSideSmoothness);
            side.SetFloat("_Metallic", s.StoneMetallic);
            side.color = new Color(SideAlbedo, SideAlbedo, SideAlbedo, 1f);
            side.EnableKeyword("_EMISSION");
            // 2026-12-04 revizyon (§13): yan yüz de gerçek ışıkla (düşük ışıma); hacim ana ışık ve gölgeden.
            side.SetColor("_EmissionColor", Color.white * (s.StoneEmission * 3f));
            side.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return new[] { SaveAsset(top, ArtOut + top.name + ".mat"), SaveAsset(side, ArtOut + side.name + ".mat") };
        }

        private static Material StoneMaterial(string n, KatKat.Board3D.BoardVisualSettings s)
        {
            var m = new Material(Shader.Find("Standard")) { name = "stone_" + n, enableInstancing = true };
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Src + n + "_basecolor.png"));
            m.SetFloat("_Glossiness", s.StoneSmoothness);
            m.SetFloat("_Metallic", s.StoneMetallic);
            // 2026-12-04 (kullanıcı: "Taşların renkleri sönük … kendi renk tonlarında parlak ve yansıyan renkte olmalı yüzeyleri"): taş
            // kendi renginde hafif ışıldar (yayılım haritası = taban rengi); gölgede de renk doygun kalır, yansıma üstüne biner.
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Src + n + "_basecolor.png");
            m.EnableKeyword("_EMISSION");
            m.SetTexture("_EmissionMap", tex);
            m.SetColor("_EmissionColor", Color.white * s.StoneEmission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return SaveAsset(m, ArtOut + "stone_" + n + ".mat");
        }

        /// <summary>Taş: StoneFix ile üst yüz +Y; genişlik/derinlik/yükseklik 1 (Visual ölçeği ayardan), pivot alt yüz merkezi.</summary>
        private static Mesh BakeStone(Mesh src)
        {
            var v = src.vertices.Select(p => StoneFix * p).ToArray();
            var nrm = src.normals.Select(p => StoneFix * p).ToArray();
            var b = BoundsOf(v);
            var sc = new Vector3(1f / b.size.x, 1f / b.size.y, 1f / b.size.z);
            var off = new Vector3(b.center.x, b.min.y, b.center.z);
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i] - off, sc);
            // Eşit olmayan ölçekte normal: ters ölçekle çarpılıp normalize.
            for (int i = 0; i < nrm.Length; i++) nrm[i] = new Vector3(nrm[i].x / sc.x, nrm[i].y / sc.y, nrm[i].z / sc.z).normalized;
            var m = new Mesh { name = src.name + "_std" };
            Simplify(v, nrm, src.uv, src.triangles, StoneGrid, out var sv, out var sn, out var su, out var st);
            m.indexFormat = sv.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = sv;
            m.normals = sn;
            m.uv = su;
            m.triangles = st;
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Mobil sadeleştirme ızgarası (birim taş uzayında hücre sayısı X, Y, Z). Y birimi taş kalınlığıdır (gerçekte ~0,32), bu yüzden
        /// Y hücresi gerçekte ~0,01: oyulmuş sembolün tabanı ve duvarı korunur. Taş başına ~19 bin üçgen → ~7 bin (20 ızgarada sembol kenarı tırtıklanıyor; 2026-12-04 karşılaştırma).
        /// </summary>
        private static readonly Vector3Int StoneGrid = new Vector3Int(40, 30, 40);

        /// <summary>
        /// Köşe kümeleme ile sadeleştirme (2026-12-04, mobil: en kalabalık 3D bölümde ~170 taş). Konum ızgara hücresinde birleşir
        /// (hücrenin tüm köşeleri aynı noktaya: dikiş boyunca çatlak olmaz); doku koordinatı UV adası ayrı tutularak ortalanır (adalar
        /// arası doku kayması olmaz), normal baskın eksen yönüne göre ayrı (ince duvarın iki yüzü karışmaz). Aynı hücreye düşen
        /// köşesi olan üçgen atılır.
        /// </summary>
        private static void Simplify(Vector3[] v, Vector3[] n, Vector2[] uv, int[] tris, Vector3Int grid,
            out Vector3[] ov, out Vector3[] on, out Vector2[] ouv, out int[] otris)
        {
            var b = BoundsOf(v);
            // UV adaları: üçgenlerle bağlı köşe kümeleri (Tripo ağında dikişte köşeler zaten ayrık).
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = Find(tris[i]), c = Find(tris[i + 1]), d = Find(tris[i + 2]);
                parent[c] = a; parent[Find(d)] = a;
            }
            long Cell(Vector3 p)
            {
                int ix = Mathf.Clamp(Mathf.FloorToInt((p.x - b.min.x) / Mathf.Max(1e-6f, b.size.x) * grid.x), 0, grid.x - 1);
                int iy = Mathf.Clamp(Mathf.FloorToInt((p.y - b.min.y) / Mathf.Max(1e-6f, b.size.y) * grid.y), 0, grid.y - 1);
                int iz = Mathf.Clamp(Mathf.FloorToInt((p.z - b.min.z) / Mathf.Max(1e-6f, b.size.z) * grid.z), 0, grid.z - 1);
                return ((long)ix * 4096 + iy) * 4096 + iz;
            }
            int Bucket(Vector3 nn)
            {
                float ax = Mathf.Abs(nn.x), ay = Mathf.Abs(nn.y), az = Mathf.Abs(nn.z);
                if (ax >= ay && ax >= az) return nn.x >= 0 ? 0 : 1;
                if (ay >= az) return nn.y >= 0 ? 2 : 3;
                return nn.z >= 0 ? 4 : 5;
            }
            var cellSum = new Dictionary<long, Vector4>();
            var cellOf = new long[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                long k = Cell(v[i]);
                cellOf[i] = k;
                cellSum.TryGetValue(k, out var s);
                cellSum[k] = s + new Vector4(v[i].x, v[i].y, v[i].z, 1f);
            }
            var clusterIndex = new Dictionary<(long, int, int), int>();
            var map = new int[v.Length];
            var pos = new List<Vector3>(); var nsum = new List<Vector3>(); var usum = new List<Vector2>(); var cnt = new List<int>();
            for (int i = 0; i < v.Length; i++)
            {
                var key = (cellOf[i], Find(i), Bucket(n[i]));
                if (!clusterIndex.TryGetValue(key, out int ci))
                {
                    ci = pos.Count;
                    clusterIndex[key] = ci;
                    var s = cellSum[cellOf[i]];
                    pos.Add(new Vector3(s.x, s.y, s.z) / s.w);
                    nsum.Add(Vector3.zero); usum.Add(Vector2.zero); cnt.Add(0);
                }
                map[i] = ci;
                nsum[ci] += n[i]; usum[ci] += uv[i]; cnt[ci]++;
            }
            var outTris = new List<int>(tris.Length / 3);
            var seen = new HashSet<(int, int, int)>();
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = tris[i], c = tris[i + 1], d = tris[i + 2];
                if (cellOf[a] == cellOf[c] || cellOf[c] == cellOf[d] || cellOf[a] == cellOf[d]) continue;
                int ma = map[a], mc = map[c], md = map[d];
                // Aynı üçgen iki kez (sıralı anahtar; yön korunur).
                int lo = Mathf.Min(ma, Mathf.Min(mc, md)), hi = Mathf.Max(ma, Mathf.Max(mc, md)), mid = ma + mc + md - lo - hi;
                if (!seen.Add((lo, mid, hi))) continue;
                outTris.Add(ma); outTris.Add(mc); outTris.Add(md);
            }
            ov = pos.ToArray();
            on = nsum.Select(x => x.normalized).ToArray();
            ouv = usum.Select((x, i) => x / cnt[i]).ToArray();
            otris = outTris.ToArray();
        }

        /// <summary>
        /// Tepsi: temel bileşenlerle kaba düzleştirme, sonra iç taban üst yüzeyine düzlem uydurarak ince düzeltme; genişlik 1,
        /// pivot alt yüz merkezi. İç taban yüksekliği ve iç alan (kenar dudağının taban seviyesine indiği yer) ölçülür.
        /// </summary>
        private static Mesh BakeTray(Mesh src, bool straighten, out float floorY, out Rect inner, out float rim, out string log)
        {
            // Smart mesh tepsi zaten düz (Y yukarı) ve kareye yakın: temel bileşen ekseni belirsiz olur, döndürülmez.
            var c = Vector3.zero;
            var rot = straighten ? TrayStraighten(src, out c) : Quaternion.identity;
            string flatLog = "";
            var v = src.vertices.Select(p => rot * (p - c)).ToArray();
            var nrm = src.normals.Select(p => rot * p).ToArray();
            var b = BoundsOf(v);
            // İnce düzeltme: iç bölgede (orta %60 × %50) üst yüzey noktaları → y = a·x + b·z + c.
            var region = v.Where(p => Mathf.Abs(p.x - b.center.x) < b.size.x * 0.3f && Mathf.Abs(p.z - b.center.z) < b.size.z * 0.25f).ToArray();
            float ymid = (region.Min(p => p.y) + region.Max(p => p.y)) * 0.5f;
            var topPts = region.Where(p => p.y > ymid).ToArray();
            double sxx = 0, sxz = 0, szz = 0, sx = 0, sz = 0, sy = 0, sxy = 0, szy = 0; int cnt = topPts.Length;
            foreach (var p in topPts) { sxx += p.x * p.x; sxz += p.x * p.z; szz += p.z * p.z; sx += p.x; sz += p.z; sy += p.y; sxy += p.x * p.y; szy += p.z * p.y; }
            var A = new double[3, 3] { { sxx, sxz, sx }, { sxz, szz, sz }, { sx, sz, cnt } };
            var B = new[] { sxy, szy, sy };
            var sol = Solve3(A, B);
            var n = new Vector3(-(float)sol[0], 1f, -(float)sol[1]).normalized;
            var level = Quaternion.FromToRotation(n, Vector3.up);
            for (int i = 0; i < v.Length; i++) { v[i] = level * v[i]; nrm[i] = level * nrm[i]; }
            // 2026-12-04 kareye yakın tepside temel bileşen yönü belirsiz (köşeler çapraz kalıyordu): Y çevresinde XZ kapsayan
            // dikdörtgeni en küçük yapan açı (±45°, 0,25° adım).
            if (straighten)
            {
                float bestA = 0f, bestArea = float.MaxValue;
                for (float a = -45f; a <= 45f; a += 0.25f)
                {
                    float cs = Mathf.Cos(a * Mathf.Deg2Rad), sn = Mathf.Sin(a * Mathf.Deg2Rad);
                    float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                    foreach (var p in v)
                    {
                        float x = p.x * cs - p.z * sn, z = p.x * sn + p.z * cs;
                        if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z;
                    }
                    float area = (x1 - x0) * (z1 - z0);
                    if (area < bestArea) { bestArea = area; bestA = a; }
                }
                var yaw = Quaternion.Euler(0f, -bestA, 0f);
                for (int i = 0; i < v.Length; i++) { v[i] = yaw * v[i]; nrm[i] = yaw * nrm[i]; }
            }
            b = BoundsOf(v);
            float s = 1f / b.size.x;
            var off = new Vector3(b.center.x, b.min.y, b.center.z);
            for (int i = 0; i < v.Length; i++) v[i] = (v[i] - off) * s;
            b = BoundsOf(v);
            // Taban: iç bölgedeki üst yüzey ortanca yüksekliği.
            var floorPts = v.Where(p => Mathf.Abs(p.x) < 0.3f && Mathf.Abs(p.z - b.center.z) < b.size.z * 0.25f).Select(p => p.y).OrderBy(y => y).ToArray();
            float fmid = (floorPts[0] + floorPts[floorPts.Length - 1]) * 0.5f;
            var upper = floorPts.Where(y => y > fmid).ToArray();
            floorY = upper[upper.Length / 2];
            // İç alan: orta şeritte üst yüzey tabandan %1 genişlik yukarı çıktığı ilk nokta (merkezden dışa).
            float thr = floorY + 0.01f;
            float Edge(bool alongX, int sign)
            {
                float best = 0f;
                float limit = alongX ? b.extents.x : b.extents.z;
                // Merkezden dışa ilerle; şeritteki noktaların en yükseği eşiği geçince dur.
                const int steps = 400;
                float cz = b.center.z;
                for (int k = 0; k < steps; k++)
                {
                    float t0 = k / (float)steps * limit, t1 = (k + 1) / (float)steps * limit;
                    float hi = float.MinValue;
                    foreach (var p in v)
                    {
                        float a = alongX ? p.x * sign : (p.z - cz) * sign;
                        float o = alongX ? p.z - cz : p.x;
                        if (a < t0 || a >= t1 || Mathf.Abs(o) > 0.04f) continue;
                        hi = Mathf.Max(hi, p.y);
                    }
                    if (hi > thr) return sign * t0 + (alongX ? 0f : cz);
                    best = sign * t1 + (alongX ? 0f : cz);
                }
                return best;
            }
            float ix0 = Edge(true, -1), ix1 = Edge(true, 1), iz0 = Edge(false, -1), iz1 = Edge(false, 1);
            inner = Rect.MinMaxRect(ix0, iz0, ix1, iz1);
            // 2026-12-04 revizyon (§6): iç taban tam düz — iç alandaki taban yüzeyi köşeleri tek yüksekliğe, normaller yukarı (Tripo ağı
            // hafif dalgalı/bombeli; taşların oturduğu yüzey her yerde aynı Y olmalı). İç duvar eğrisine dokunulmaz (kenardan pay).
            {
                float pad = 0.008f, tol = Mathf.Max(0.012f, (b.max.y - floorY) * 0.25f);
                int snapped = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    var p = v[i];
                    if (p.x < ix0 + pad || p.x > ix1 - pad || p.z < iz0 + pad || p.z > iz1 - pad) continue;
                    if (Mathf.Abs(p.y - floorY) > tol || nrm[i].y < 0.5f) continue;
                    v[i] = new Vector3(p.x, floorY, p.z);
                    nrm[i] = Vector3.up;
                    snapped++;
                }
                flatLog = $"; düzleştirilen taban köşesi {snapped}";
            }
            rim = Mathf.Min(ix0 - b.min.x, b.max.x - ix1);
            log = "  - düzeltme:" + flatLog + $"\n  - eğim: temel bileşen + taban düzlemi eğimi ({sol[0]:0.####}, {sol[1]:0.####}); taban üst yüz {floorY:0.####}, kenar üstü {b.max.y:0.####}, ön kenar {iz0 - b.min.z:0.###}, arka kenar {b.max.z - iz1:0.###}";
            var m = new Mesh { name = "tray_std" };
            m.indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = v;
            m.normals = nrm;
            m.uv = src.uv;
            m.triangles = src.triangles;
            m.RecalculateBounds();
            return m;
        }

        private static double[] Solve3(double[,] a, double[] b)
        {
            double Det(double[,] m) => m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0]);
            double d = Det(a);
            var r = new double[3];
            for (int k = 0; k < 3; k++)
            {
                var m = (double[,])a.Clone();
                for (int i = 0; i < 3; i++) m[i, k] = b[i];
                r[k] = Det(m) / d;
            }
            return r;
        }

        private static string Profile(Vector3[] v, Bounds b, bool alongX)
        {
            const int bins = 40;
            var top = new float[bins];
            var bot = new float[bins];
            for (int i = 0; i < bins; i++) { top[i] = float.MinValue; bot[i] = float.MaxValue; }
            float span = alongX ? b.size.x : b.size.z, other = alongX ? b.size.z : b.size.x;
            foreach (var p in v)
            {
                float a = alongX ? p.x - b.min.x : p.z - b.min.z, o = alongX ? p.z - b.center.z : p.x - b.center.x;
                if (Mathf.Abs(o) > other * 0.05f) continue;
                int k = Mathf.Clamp((int)(a / span * bins), 0, bins - 1);
                top[k] = Mathf.Max(top[k], p.y - b.min.y);
                bot[k] = Mathf.Min(bot[k], p.y - b.min.y);
            }
            var sb = new StringBuilder("| konum | en yüksek | en alçak |\n|---|---|---|\n");
            for (int i = 0; i < bins; i++)
                sb.AppendLine($"| {(i + 0.5f) / bins:0.000} | {(top[i] > float.MinValue ? top[i].ToString("0.0000") : "-")} | {(bot[i] < float.MaxValue ? bot[i].ToString("0.0000") : "-")} |");
            return sb.ToString();
        }

        public static Bounds BoundsOf(IEnumerable<Vector3> pts)
        {
            Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
            foreach (var p in pts) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
            var b = new Bounds();
            b.SetMinMax(mn, mx);
            return b;
        }

        /// <summary>
        /// Tepsi modeli Tripo'da açılı bir görselden üretildiği için ~10° yatık: köşe noktalarının kovaryansının özvektörleri
        /// (en büyük varyans = genişlik X, en küçük = yukarı Y) ile düzleştiren dönüş. Yukarı yönü: kenar dudağı tabandan yüksekte.
        /// </summary>
        public static Quaternion TrayStraighten(Mesh mesh, out Vector3 c)
        {
            var v = mesh.vertices;
            c = Vector3.zero;
            foreach (var p in v) c += p;
            c /= v.Length;
            var C = new double[3, 3];
            foreach (var p in v)
            {
                var d = p - c;
                double[] a = { d.x, d.y, d.z };
                for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) C[i, j] += a[i] * a[j];
            }
            Jacobi(C, out var vals, out var vecs);
            int[] ord = { 0, 1, 2 };
            System.Array.Sort(ord, (p, q) => vals[q].CompareTo(vals[p]));
            Vector3 Col(int k) => new Vector3((float)vecs[0, k], (float)vecs[1, k], (float)vecs[2, k]).normalized;
            Vector3 ex = Col(ord[0]), ey = Col(ord[2]);
            var cc = c;
            float maxX = v.Max(p => Mathf.Abs(Vector3.Dot(p - cc, ex)));
            float inner = 0f, outer = 0f; int ni = 0, no = 0;
            foreach (var p in v)
            {
                var d = p - c;
                float h = Vector3.Dot(d, ey), ax = Mathf.Abs(Vector3.Dot(d, ex));
                if (ax < maxX * 0.4f) { inner += h; ni++; }
                else if (ax > maxX * 0.9f) { outer += h; no++; }
            }
            if (ni > 0 && no > 0 && outer / no < inner / ni) ey = -ey;
            // Sağ el sistemi; ez = ex × ey. Dönüş ağ uzayındaki (ex, ey, ez) üçlüsünü dünya (X, Y, Z) eksenlerine taşır.
            var ez = Vector3.Cross(ex, ey).normalized;
            var toAxes = Quaternion.LookRotation(ez, ey); // (0,0,1)→ez, (0,1,0)→ey
            return Quaternion.Inverse(toAxes);
        }

        /// <summary>Simetrik 3×3 matrisin özdeğer/özvektörleri (Jacobi dönüşleri); vecs sütunları özvektör.</summary>
        private static void Jacobi(double[,] a, out double[] vals, out double[,] vecs)
        {
            vecs = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            for (int sweep = 0; sweep < 60; sweep++)
            {
                double off = System.Math.Abs(a[0, 1]) + System.Math.Abs(a[0, 2]) + System.Math.Abs(a[1, 2]);
                if (off < 1e-14) break;
                for (int p = 0; p < 2; p++)
                for (int q = p + 1; q < 3; q++)
                {
                    if (System.Math.Abs(a[p, q]) < 1e-15) continue;
                    double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    double t = System.Math.Sign(theta) / (System.Math.Abs(theta) + System.Math.Sqrt(theta * theta + 1));
                    if (theta == 0) t = 1;
                    double cs = 1 / System.Math.Sqrt(t * t + 1), sn = t * cs;
                    for (int k = 0; k < 3; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = cs * akp - sn * akq; a[k, q] = sn * akp + cs * akq;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = cs * apk - sn * aqk; a[q, k] = sn * apk + cs * aqk;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        double vkp = vecs[k, p], vkq = vecs[k, q];
                        vecs[k, p] = cs * vkp - sn * vkq; vecs[k, q] = sn * vkp + cs * vkq;
                    }
                }
            }
            vals = new[] { a[0, 0], a[1, 1], a[2, 2] };
        }
    }
}
