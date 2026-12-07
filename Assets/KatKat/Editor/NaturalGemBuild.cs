using System.IO;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-07 doğal taşlar (kullanıcı: "Kare taşlar yerine doğal kesimli taşlar"; Tripo modelleri Art3D/DogalTaslar/Set1):
    /// her tür için tahtaya hazır ağ ve malzeme üretir → Resources/Board3D/Gems/gem_&lt;tür&gt;.asset ve .mat.
    /// <para>Ağ: Unity'nin ağ LOD üreticisiyle ~1,8 bin üçgene indirilir; ön yüz kameraya dönük 62° eğik, hücre biriminde ölçekli
    /// (tepeden görünen alana göre; en uzun kenar en çok 0,86), taban y=0, ortada. Yükseklik dik kamerada görünmediği için 0,33'e
    /// basılır (buz/sürpriz kapakları üstte kalsın); normaller ve teğetler basılmadan önceki hâlinde kalır (ışık değişmez).</para>
    /// <para>Dokular en çok 512 piksel. Malzeme değerleri onaylanan önizlemedeki (KatKat/Gem) değerler.</para>
    /// Komut: menü KatKat/Doğal taşları üret ya da script.eval ile NaturalGemBuild.Build().
    /// </summary>
    public static class NaturalGemBuild
    {
        private const string Src = "Assets/KatKat/Art3D/DogalTaslar/Set1/";
        public const string Out = "Assets/KatKat/Resources/Board3D/Gems/";
        public static readonly string[] Kinds = { "kirmizi", "mavi", "mor", "sari", "yesil" };
        // Görünen alan ince ayarı (yakut, lapis, ametist, kehribar, malahit).
        private static readonly float[] KindK = { 1.0f, 0.96f, 1.12f, 1.06f, 0.96f };
        private const int TargetTris = 1800;
        private const float MaxHeight = 0.33f;

        [MenuItem("KatKat/Doğal taşları üret")]
        public static string Build()
        {
            Directory.CreateDirectory(Out);
            var log = new System.Text.StringBuilder();
            for (int k = 0; k < Kinds.Length; k++)
            {
                string n = Kinds[k];
                SetTex(Src + n + "_renk.png", false);
                SetTex(Src + n + "_normal.png", true);
                var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Src + n + ".fbx");
                var mf = fbx != null ? fbx.GetComponentInChildren<MeshFilter>() : null;
                if (mf == null) { log.Append(n + ": model yok; "); continue; }
                var mesh = BakeMesh(mf, KindK[k], out int tris);
                string mp = Out + "gem_" + n + ".asset";
                var old = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                if (old != null) { EditorUtility.CopySerialized(mesh, old); Object.DestroyImmediate(mesh); }
                else AssetDatabase.CreateAsset(mesh, mp);
                string matp = Out + "gem_" + n + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matp);
                var sh = AssetDatabase.LoadAssetAtPath<Shader>("Assets/KatKat/Resources/Shaders/KatKatGem.shader");
                if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, matp); }
                mat.shader = sh;
                Configure(mat, k, AssetDatabase.LoadAssetAtPath<Texture2D>(Src + n + "_renk.png"), AssetDatabase.LoadAssetAtPath<Texture2D>(Src + n + "_normal.png"));
                EditorUtility.SetDirty(mat);
                log.Append(n + " t=" + tris + "; ");
            }
            AssetDatabase.SaveAssets();
            for (int k = 0; k < Kinds.Length; k++) BakeIcon(Kinds[k]);
            return log.ToString();
        }

        /// <summary>
        /// Arayüz simgesi (hedef çipi, uçan taş): taş tepeden, saydam zeminde 256 piksel → Resources/Board3D/Gems/icon_&lt;tür&gt;.png
        /// (UiStoneArt kullanır). Taşın arka yüz geçişi alfa 1 yazdığı için simge içi opak; kenar yumuşatması ön-çarpımdan çözülür.
        /// </summary>
        private static void BakeIcon(string n)
        {
            const int L = 31, Px = 256;
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Out + "gem_" + n + ".asset");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Out + "gem_" + n + ".mat");
            if (mesh == null || mat == null) return;
            var o = new Vector3(7000f, 0f, 0f);
            var go = new GameObject("GemIcon") { hideFlags = HideFlags.HideAndDontSave, layer = L };
            go.transform.position = o;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var cg = new GameObject("GemIconCam") { hideFlags = HideFlags.HideAndDontSave };
            var cam = cg.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << L;
            cam.orthographic = true;
            var b = mesh.bounds;
            cam.orthographicSize = Mathf.Max(b.size.x, b.size.z) * 0.5f * 1.08f;
            cam.nearClipPlane = 0.01f; cam.farClipPlane = 20f;
            cam.transform.position = o + new Vector3(b.center.x, 5f, b.center.z);
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var rt = new RenderTexture(Px, Px, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(Px, Px, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Px, Px), 0, 0);
            RenderTexture.active = null;
            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (c.a == 0) { px[i] = default; continue; }
                float k = 255f / c.a;
                px[i] = new Color32((byte)Mathf.Min(255f, c.r * k), (byte)Mathf.Min(255f, c.g * k), (byte)Mathf.Min(255f, c.b * k), c.a);
            }
            tex.SetPixels32(px);
            tex.Apply();
            string path = Out + "icon_" + n + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(cg); Object.DestroyImmediate(go);
            AssetDatabase.ImportAsset(path);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 256;
                ti.SaveAndReimport();
            }
        }

        private static void SetTex(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (ti.maxTextureSize != 512) { ti.maxTextureSize = 512; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        private static Mesh BakeMesh(MeshFilter mf, float kindK, out int tris)
        {
            var src = Object.Instantiate(mf.sharedMesh);
            // Model kendi dönüşü/ölçeğiyle (FBX kökü) dünya ölçüsüne.
            var m4 = mf.transform.localToWorldMatrix;
            // Ağ LOD: hedefe en yakın seviyenin üçgenleri alınır.
            int[] idx = src.triangles;
            try
            {
                MeshLodUtility.GenerateMeshLods(src, 8);
                int best = -1, bestDiff = int.MaxValue;
                for (int l = 0; l < src.lodCount; l++)
                {
                    var r = src.GetLod(0, l);
                    int t = (int)r.indexCount / 3;
                    int d = Mathf.Abs(t - TargetTris);
                    if (d < bestDiff) { bestDiff = d; best = l; }
                }
                if (best >= 0)
                {
                    idx = src.GetIndices(0, best, true);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[NaturalGemBuild] LOD üretilemedi: " + e.Message); }
            var v = src.vertices; var nr = src.normals; var tg = src.tangents; var uv = src.uv;
            var rot = Quaternion.Euler(62f, 0f, 0f);
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = rot * m4.MultiplyPoint3x4(v[i]);
                nr[i] = rot * m4.MultiplyVector(nr[i]).normalized;
                if (tg.Length == v.Length) { var t3 = rot * m4.MultiplyVector(new Vector3(tg[i].x, tg[i].y, tg[i].z)).normalized; tg[i] = new Vector4(t3.x, t3.y, t3.z, tg[i].w); }
            }
            // Yalnız kullanılan köşeler sınırı belirler.
            var used = new bool[v.Length];
            foreach (var i in idx) used[i] = true;
            var b = new Bounds(); bool first = true;
            for (int i = 0; i < v.Length; i++) if (used[i]) { if (first) { b = new Bounds(v[i], Vector3.zero); first = false; } else b.Encapsulate(v[i]); }
            float s = Mathf.Min(0.74f * kindK / Mathf.Sqrt(b.size.x * b.size.z), 0.86f / Mathf.Max(b.size.x, b.size.z));
            float hy = Mathf.Min(1f, MaxHeight / Mathf.Max(1e-4f, b.size.y * s));
            for (int i = 0; i < v.Length; i++)
                v[i] = new Vector3((v[i].x - b.center.x) * s, (v[i].y - b.min.y) * s * hy, (v[i].z - b.center.z) * s);
            var m = new Mesh { name = "gem" };
            m.indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.vertices = v; m.normals = nr; m.uv = uv;
            if (tg.Length == v.Length) m.tangents = tg;
            m.triangles = idx;
            m.RecalculateBounds();
            m.UploadMeshData(false);
            Object.DestroyImmediate(src);
            tris = idx.Length / 3;
            return m;
        }

        /// <summary>Onaylanan önizleme değerleri (Logs/dogal_taslar_tahta.png).</summary>
        private static void Configure(Material m, int k, Texture2D c, Texture2D n)
        {
            m.SetTexture("_MainTex", c);
            m.SetTexture("_BumpMap", n);
            m.SetFloat("_BumpScale", 1f);
            switch (k)
            {
                case 0: // yakut
                    m.SetColor("_EdgeColor", new Color(0.20f, 0.0f, 0.02f)); m.SetColor("_MidColor", new Color(0.62f, 0.0f, 0.06f));
                    m.SetColor("_CoreColor", new Color(0.95f, 0.06f, 0.14f)); m.SetColor("_GlowColor", new Color(1.0f, 0.22f, 0.28f));
                    m.SetColor("_InnerColor", new Color(0.85f, 0.02f, 0.08f)); m.SetColor("_VeinColor", new Color(0.30f, 0.0f, 0.04f));
                    m.SetFloat("_Veins", 0.35f); m.SetFloat("_VeinScale", 2.4f); m.SetFloat("_Bubbles", 0f); m.SetFloat("_Clear", 0.5f);
                    m.SetFloat("_Gloss", 420f); m.SetFloat("_Spec", 2.0f); m.SetFloat("_Glow", 0.6f); m.SetFloat("_Facets", 0.85f);
                    m.SetFloat("_Sheen", 0.4f); m.SetFloat("_Window", 0.4f);
                    m.SetFloat("_InnerDark", 0.5f); m.SetColor("_InnerDarkColor", new Color(0.16f, 0.0f, 0.03f));
                    m.SetFloat("_TexMix", 1f); m.SetFloat("_TexLum", 0.288f);
                    break;
                case 1: // lapis (opak)
                    m.SetColor("_EdgeColor", new Color(0.02f, 0.02f, 0.18f));
                    m.SetFloat("_TexColor", 1f); m.SetFloat("_TexGain", 1.25f); m.SetFloat("_Clear", 0f); m.SetFloat("_Glow", 0f);
                    m.SetFloat("_Veins", 0f); m.SetFloat("_Bubbles", 0f); m.SetFloat("_Flecks", 0.95f); m.SetFloat("_FleckScale", 6f); m.SetFloat("_WhiteVein", 0.75f);
                    m.SetFloat("_Spec", 1.2f); m.SetFloat("_Gloss", 140f); m.SetFloat("_Sheen", 0.5f); m.SetFloat("_Window", 0.55f); m.SetFloat("_Rim", 0.15f);
                    break;
                case 2: // ametist
                    m.SetColor("_EdgeColor", new Color(0.16f, 0.03f, 0.28f)); m.SetColor("_MidColor", new Color(0.48f, 0.18f, 0.78f));
                    m.SetColor("_CoreColor", new Color(0.80f, 0.60f, 1.0f)); m.SetColor("_GlowColor", new Color(0.88f, 0.72f, 1.0f));
                    m.SetColor("_InnerColor", new Color(0.62f, 0.34f, 0.95f));
                    m.SetFloat("_TexColor", 1f); m.SetFloat("_TexGain", 1.35f); m.SetFloat("_Veins", 0f); m.SetFloat("_Bubbles", 0f);
                    m.SetFloat("_Clear", 0.25f); m.SetFloat("_Glow", 0.8f); m.SetFloat("_Facets", 0.6f); m.SetFloat("_Gloss", 380f); m.SetFloat("_Spec", 2.0f);
                    m.SetFloat("_Sheen", 0.45f); m.SetFloat("_Window", 0.45f);
                    break;
                case 3: // kehribar
                    m.SetFloat("_TexMix", 0.8f); m.SetFloat("_TexLum", 0.647f);
                    m.SetFloat("_InnerDark", 0.35f); m.SetColor("_InnerDarkColor", new Color(0.36f, 0.12f, 0.0f));
                    break;
                default: // malahit (opak)
                    m.SetColor("_EdgeColor", new Color(0.0f, 0.12f, 0.05f));
                    m.SetFloat("_TexColor", 1f); m.SetFloat("_TexGain", 1.12f); m.SetFloat("_Clear", 0f); m.SetFloat("_Glow", 0f);
                    m.SetFloat("_Veins", 0f); m.SetFloat("_Bubbles", 0f); m.SetFloat("_Spec", 1.5f); m.SetFloat("_Gloss", 220f);
                    m.SetFloat("_Sheen", 0.55f); m.SetFloat("_Window", 0.6f); m.SetFloat("_Rim", 0.15f);
                    break;
            }
        }
    }
}
