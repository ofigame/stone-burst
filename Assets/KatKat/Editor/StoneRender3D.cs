using System.IO;
using UnityEditor;
using UnityEngine;

namespace KatKat.EditorTools
{
    /// <summary>
    /// 2026-12-04 kalın taş görünümü (kullanıcı: "taşlar böyle görünecek. bu şekilde üst üste konacak … 3 boyut görünüm olması
    /// lazım", 3D modeller Art3D/Stones/*.fbx, Tripo): her renk modeli tahtadaki kamera açısıyla bir kez render edilir;
    /// Resources/Stones3D/atlas.png (3×2 hücre). Oyun bu görselleri üst üste dizer (StackView.Thick). Komut: tools/unity.ps1 stone-render.
    /// Tanı: KATKAT_STONEDIAG=1 iken üstten/önden/açılı denetim kareleri Logs/captures/stone3d/.
    /// </summary>
    public static class StoneRender3D
    {
        /// <summary>Kamera yükselme açısı (yataydan, derece). Referans tahtalarda üst yüz yüksekliği / genişlik ≈ 0,77.</summary>
        public const float Elevation = 50f;
        public const int Width = 512;
        /// <summary>Katman kalınlığı (taş genişliği oranı); izdüşümde katman adımı Thickness·cos(Elevation).</summary>
        public const float Thickness = 0.28f;
        /// <summary>Atlas: 3 sütun × 2 satır, sıra Names (kırmızı, turkuaz, mor / inci, mavi). Hücre 512×486.</summary>
        public const int AtlasCols = 3, AtlasRows = 2;
        /// <summary>Tepsi: render genişliği (px), sığ yükseklik (genişlik oranı; model 0,40 derin kutu) ve 9 dilim kenarlığı (genişlik oranı).</summary>
        public const int TrayWidth = 1024;
        public const float TrayDepth = 0.05f, TrayBorder = 0.13f;
        private const string Src = "Assets/KatKat/Art3D/Stones/";
        private const string Out = "Assets/KatKat/Resources/Stones3D/";
        public static readonly string[] Names = { "kirmizi", "turkuaz", "mor", "inci", "mavi" };

        public static void RunBatch()
        {
            try
            {
                bool diag = System.Environment.GetEnvironmentVariable("KATKAT_STONEDIAG") == "1";
                if (System.Environment.GetEnvironmentVariable("KATKAT_TRAYDIAG") == "1")
                {
                    // Tepsi modeli tanısı: oranlar korunur (genişlik 1).
                    string dd = Path.Combine(Directory.GetCurrentDirectory(), "Logs/captures/tray3d");
                    Directory.CreateDirectory(dd);
                    var tg = SpawnTray(out var tb);
                    Debug.Log($"[KatKat] tepsi bounds {tb.size.x:0.###} x {tb.size.y:0.###} x {tb.size.z:0.###}");
                    Save(Render(tg, 90f, 0f, 768), Path.Combine(dd, "ust.png"));
                    Save(Render(tg, -90f, 0f, 768), Path.Combine(dd, "alt.png"));
                    Save(Render(tg, 0f, 0f, 768), Path.Combine(dd, "on.png"));
                    Save(Render(tg, Elevation, 0f, 768), Path.Combine(dd, "aci.png"));
                    Save(Render(tg, Elevation, 180f, 768), Path.Combine(dd, "aci_ters.png"));
                    EditorApplication.Exit(0);
                    return;
                }
                Directory.CreateDirectory(Out);
                string diagDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs/captures/stone3d");
                if (diag) Directory.CreateDirectory(diagDir);
                var report = new System.Text.StringBuilder();
                Texture2D atlas = null;
                int idx = 0;
                foreach (var n in Names)
                {
                    var go = Spawn(n, out var b);
                    report.AppendLine($"{n}: bounds size {b.size.x:0.###} x {b.size.y:0.###} x {b.size.z:0.###}");
                    if (diag)
                    {
                        Save(Render(go, 90f, 0f, 512), Path.Combine(diagDir, n + "_ust.png"));
                        Save(Render(go, 0f, 0f, 512), Path.Combine(diagDir, n + "_on.png"));
                        Save(Render(go, 0f, 90f, 512), Path.Combine(diagDir, n + "_yan.png"));
                        Save(Render(go, -90f, 0f, 512), Path.Combine(diagDir, n + "_alt.png"));
                        Save(Render(go, Elevation, 0f, 512), Path.Combine(diagDir, n + "_aci.png"));
                    }
                    else
                    {
                        var tex = Render(go, Elevation, 0f, Width);
                        if (atlas == null)
                        {
                            atlas = new Texture2D(tex.width * AtlasCols, tex.height * AtlasRows, TextureFormat.RGBA32, false);
                            atlas.SetPixels32(new Color32[atlas.width * atlas.height]);
                        }
                        // Atlas hücresi: sütun idx % 3, satır yukarıdan (doku koordinatında alttan: AtlasRows-1-row).
                        int col = idx % AtlasCols, row = AtlasRows - 1 - idx / AtlasCols;
                        atlas.SetPixels(col * tex.width, row * tex.height, tex.width, tex.height, tex.GetPixels());
                        report.AppendLine($"{n}: {tex.width}x{tex.height}");
                    }
                    Object.DestroyImmediate(go);
                    idx++;
                }
                if (!diag)
                {
                    // Tepsi: sığ (TrayDepth), tahta açısından; 9 dilimli sprite (köşe ve kenar sabit, iç esner).
                    var tray = SpawnTray(out _);
                    var tt = Render(tray, Elevation, 0f, TrayWidth);
                    Object.DestroyImmediate(tray);
                    Save(tt, Out + "tray.png");
                    report.AppendLine($"tepsi: {tt.width}x{tt.height}");
                    atlas.Apply();
                    Save(atlas, Out + "atlas.png");
                    AssetDatabase.Refresh();
                    var imp = (TextureImporter)AssetImporter.GetAtPath(Out + "atlas.png");
                    imp.textureType = TextureImporterType.Default;
                    imp.alphaIsTransparency = true;
                    imp.mipmapEnabled = true;
                    imp.wrapMode = TextureWrapMode.Clamp;
                    imp.filterMode = FilterMode.Trilinear;
                    imp.npotScale = TextureImporterNPOTScale.None;
                    imp.SaveAndReimport();
                    var ti = (TextureImporter)AssetImporter.GetAtPath(Out + "tray.png");
                    ti.textureType = TextureImporterType.Sprite;
                    ti.spriteImportMode = SpriteImportMode.Single;
                    ti.alphaIsTransparency = true;
                    ti.mipmapEnabled = true;
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.spritePixelsPerUnit = 100f;
                    // Kenarlık (px): yanlar ve üst köşe yarıçapı + kenar; alt ön dudak dahil.
                    int bw = Mathf.RoundToInt(TrayWidth * TrayBorder);
                    ti.spriteBorder = new Vector4(bw, Mathf.RoundToInt(bw * 1.15f), bw, bw);
                    ti.SaveAndReimport();
                }
                Debug.Log("[KatKat] stone-render\n" + report);
                EditorApplication.Exit(0);
            }
            catch (System.Exception e) { Debug.LogError(e); EditorApplication.Exit(1); }
        }

        /// <summary>Modeli ortalar ve genişliği 1 olacak biçimde ölçekler; üst yüz +Y.</summary>
        private static GameObject Spawn(string n, out Bounds b, bool keepDepth = false, float depth = 0f)
        {
            Mesh mesh = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Src + n + ".fbx"))
                if (o is Mesh m && (mesh == null || m.vertexCount > mesh.vertexCount)) mesh = m;
            if (mesh == null) throw new System.Exception("mesh yok: " + n);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Src + n + "_basecolor.png");
            var go = new GameObject("stone_" + n);
            var rot = new GameObject("r");
            rot.transform.SetParent(go.transform, false);
            // Tripo ağı: kalınlık Z ekseninde, sembollü üst yüz +Z (-Z alt yüz, küçük desenli). +Z → +Y.
            rot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(-90f, 0f, 0f); // sembolün üstü kameradan uzağa
            rot.layer = 31;
            var child = new GameObject("m");
            child.transform.SetParent(rot.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = new Material(Shader.Find("Unlit/Texture")) { mainTexture = tex };
            child.AddComponent<MeshRenderer>().sharedMaterial = mat;
            // Genişlik ve derinlik 1, kalınlık bütün renklerde Thickness (modellerin kalınlığı 0,17–0,31 arası değişiyor).
            b = mesh.bounds;
            var sc = keepDepth ? new Vector3(1f / b.size.x, 1f / b.size.x, depth > 0f ? depth / b.size.z : 1f / b.size.x) : new Vector3(1f / b.size.x, 1f / b.size.y, Thickness / b.size.z);
            child.transform.localScale = sc;
            child.transform.localPosition = -Vector3.Scale(b.center, sc);
            go.transform.position = new Vector3(0f, 0f, 0f);
            go.layer = 31;
            child.layer = 31;
            return go;
        }

        /// <summary>
        /// Tepsi modeli eğik üretilmiş (Tripo, açılı görselden): taban düzlemi köşe noktalarının temel bileşenlerinden bulunur
        /// (en küçük varyans = yukarı, en büyük = genişlik), model düzleştirilir; genişlik 1, yükseklik TrayDepth.
        /// </summary>
        private static GameObject SpawnTray(out Bounds b)
        {
            Mesh mesh = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Src + "tepsi.fbx"))
                if (o is Mesh m && (mesh == null || m.vertexCount > mesh.vertexCount)) mesh = m;
            var v = mesh.vertices;
            var c = Vector3.zero;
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
            Vector3 ex = Col(ord[0]), ez = Col(ord[1]), ey = Col(ord[2]);
            // Yukarı: kenar noktaları (dudak) tabandan yukarıdadır.
            float inner = 0f, outer = 0f; int ni = 0, no = 0;
            float maxX = 0f;
            foreach (var p in v) maxX = Mathf.Max(maxX, Mathf.Abs(Vector3.Dot(p - c, ex)));
            foreach (var p in v)
            {
                var d = p - c;
                float h = Vector3.Dot(d, ey);
                if (Mathf.Abs(Vector3.Dot(d, ex)) < maxX * 0.4f) { inner += h; ni++; }
                else if (Mathf.Abs(Vector3.Dot(d, ex)) > maxX * 0.9f) { outer += h; no++; }
            }
            if (ni > 0 && no > 0 && outer / no < inner / ni) ey = -ey;
            ez = Vector3.Cross(ex, ey); // sağ el: x × y = z
            // Satırları ex, ey, ez olan dönüş: ağ uzayından düz uzaya.
            var rot = Quaternion.LookRotation(new Vector3(ex.z, ey.z, ez.z), new Vector3(ex.y, ey.y, ez.y));
            // LookRotation(forward=R·(0,0,1), up=R·(0,1,0)) için R'nin sütunları; R = [ex;ey;ez] satırlarıyla R·(0,0,1) = (ex.z, ey.z, ez.z).
            float minX = float.MaxValue, mxX = float.MinValue, minY = float.MaxValue, mxY = float.MinValue, minZ = float.MaxValue, mxZ = float.MinValue;
            foreach (var p in v)
            {
                var q = rot * (p - c);
                minX = Mathf.Min(minX, q.x); mxX = Mathf.Max(mxX, q.x); minY = Mathf.Min(minY, q.y); mxY = Mathf.Max(mxY, q.y); minZ = Mathf.Min(minZ, q.z); mxZ = Mathf.Max(mxZ, q.z);
            }
            b = new Bounds(new Vector3((minX + mxX) * 0.5f, (minY + mxY) * 0.5f, (minZ + mxZ) * 0.5f), new Vector3(mxX - minX, mxY - minY, mxZ - minZ));
            var go = new GameObject("tray");
            var sc = new GameObject("s");
            sc.transform.SetParent(go.transform, false);
            sc.transform.localScale = new Vector3(1f / b.size.x, TrayDepth / b.size.y, 1f / b.size.x);
            sc.transform.localPosition = -Vector3.Scale(b.center, sc.transform.localScale);
            var child = new GameObject("m");
            child.transform.SetParent(sc.transform, false);
            child.transform.localRotation = rot;
            child.transform.localPosition = -(rot * c);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = new Material(Shader.Find("Unlit/Texture")) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Src + "tepsi_basecolor.png") };
            child.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.layer = sc.layer = child.layer = 31;
            Debug.Log($"[KatKat] tepsi düz boyut {b.size.x:0.###} x {b.size.y:0.###} x {b.size.z:0.###}, yukarı {ey}");
            return go;
        }

        /// <summary>Simetrik 3×3 matrisin özdeğer/özvektörleri (Jacobi dönüşleri); vecs sütunları özvektör.</summary>
        private static void Jacobi(double[,] a, out double[] vals, out double[,] vecs)
        {
            vecs = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            for (int sweep = 0; sweep < 50; sweep++)
            {
                for (int p = 0; p < 2; p++)
                for (int q = p + 1; q < 3; q++)
                {
                    if (System.Math.Abs(a[p, q]) < 1e-12) continue;
                    double th = 0.5 * System.Math.Atan2(2 * a[p, q], a[q, q] - a[p, p]);
                    double cs = System.Math.Cos(th), sn = System.Math.Sin(th);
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

        /// <summary>Dik izdüşümlü kamera: yükselme açısı ve yatay dönüş; çıktı genişliği w, yükseklik nesneye göre kırpılır.</summary>
        private static Texture2D Render(GameObject go, float elevation, float yaw, int w)
        {
            var r = go.GetComponentInChildren<MeshRenderer>();
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << 31;
            cam.transform.rotation = Quaternion.Euler(elevation, yaw, 0f);
            cam.transform.position = cam.transform.rotation * new Vector3(0f, 0f, -10f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            // Görünür alan: sınır kutusunun köşeleri kamera uzayında.
            var bb = r.bounds;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var p = bb.center + Vector3.Scale(bb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var v = cam.transform.InverseTransformPoint(p);
                minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
            }
            float pad = 0.02f;
            float ww = maxX - minX + pad * 2, hh = maxY - minY + pad * 2;
            int h = Mathf.CeilToInt(w * hh / ww);
            cam.transform.position += cam.transform.rotation * new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, 0f);
            cam.orthographicSize = hh * 0.5f;
            cam.aspect = ww / hh;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(cam.gameObject);
            return tex;
        }

        private static void Save(Texture2D t, string path) => File.WriteAllBytes(path, t.EncodeToPNG());
    }
}
