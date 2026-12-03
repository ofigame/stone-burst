using System.Collections.Generic;
using UnityEngine;

namespace KatKat.UI
{
    /// <summary>
    /// 2026-12-03 koşu modelleri (teknik belge §9, §10): ilkel nesne adından yordamsal meshe eşleme, çok malzemeli meshlerin
    /// malzemeleri, taş kemerler (engel kemeri düz altlı, süs kemeri yarım daire), fener (çerçeve, cam, ışıldayan iç), halat
    /// korkuluk, uzay konteyneri nervürleri.
    /// </summary>
    public sealed partial class LaneRun
    {
        private Mesh KitMesh(PrimitiveType type, string n, Vector3 size, Vector3 pos, out bool baked)
        {
            baked = false;
            int hv = Mathf.Abs(Mathf.RoundToInt(pos.x * 7.3f + pos.z * 3.1f + pos.y * 5.7f + size.y * 11f));
            switch (type)
            {
                case PrimitiveType.Cube:
                    baked = true;
                    return RunMeshKit.RoundBox(size, CubeBevel(n, size));
                case PrimitiveType.Cylinder:
                    switch (n)
                    {
                        case "Trunk": case "Palm": case "Stem": case "Branch": return RunMeshKit.Trunk(hv % 4);
                        case "Log": return RunMeshKit.Log();
                        case "Column": return RunMeshKit.Column();
                    }
                    baked = true;
                    return RunMeshKit.BevelCylinder(Mathf.Abs(size.x), Mathf.Abs(size.y) * 2f, Mathf.Abs(size.z), CylBevel(n, size));
                case PrimitiveType.Capsule:
                    return n == "Cactus" || n == "Arm" ? RunMeshKit.Cactus() : null;
                case PrimitiveType.Sphere:
                    switch (n)
                    {
                        case "Rock": case "Rock2": case "Boulder": case "Boulder2":
                            return RunMeshKit.Rock(hv % 5, MossOn(n), _w.Ground == Tx.Sand, _w.Index == 6);
                        case "Crown": case "Crown2": case "Leaves": case "Leaves2": case "Bush": case "Moss": case "Cloud": case "Foam": case "Puff":
                            return RunMeshKit.Blob(hv % 3);
                        case "Pine": return MeshFor(n);
                    }
                    return RunMeshKit.IcoSphere(2);
            }
            return null;
        }

        private bool MossOn(string n) => _w.Style == Style.Nature && _w.Ground == Tx.Grass && (n == "Rock" || n == "Boulder");

        private static float CubeBevel(string n, Vector3 size)
        {
            float m = Mathf.Min(Mathf.Abs(size.x), Mathf.Min(Mathf.Abs(size.y), Mathf.Abs(size.z)));
            switch (n)
            {
                case "Stone": case "MoverStone": return 0.13f;
                case "Ice": return 0.09f;
                case "Container": return 0.07f;
                case "Crate": return 0.05f;
                case "Plank": case "Edge": case "Splinter": return 0.03f;
                case "Arrow": case "RampRail": case "RampLip": case "RampBrace": case "Rail": case "Neon": case "Stripe": case "Band": case "BandV":
                case "DoorBand": case "ArchStripe": case "IceCrack": case "Rib": return 0.012f;
                case "Glow": case "Water": case "CloudSea": return 0f;
            }
            return Mathf.Min(0.07f, m * 0.18f);
        }

        private static float CylBevel(string n, Vector3 size)
        {
            switch (n)
            {
                case "Coin": case "Rim": return 0.02f;
                case "LampPole": case "Neon": return 0.012f;
            }
            return Mathf.Min(0.04f, Mathf.Min(Mathf.Abs(size.x), Mathf.Abs(size.y)) * 0.15f);
        }

        /// <summary>Çok alt meshli modellerin malzemeleri.</summary>
        private Material[] SubMats(string n, Color c)
        {
            switch (n)
            {
                case "Rock": case "Boulder":
                    return new[] { SurfMat(n, c), MatT(Color.Lerp(_pal.Leaf2, _pal.Leaf, 0.35f), Tx.Leaf, 0.08f) };
                case "Log":
                    return new[] { MatT(c, Tx.Wood, 0.16f), MatT(Color.Lerp(c, new Color(0.93f, 0.78f, 0.55f), 0.65f), Tx.Wood, 0.12f) };
            }
            var m = SurfMat(n, c);
            return new[] { m, m };
        }

        /// <summary>Tek mesh nesnesi (çok malzeme).</summary>
        private Transform MeshObj(string n, Mesh mesh, Material[] mats, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, bool shadow = true)
        {
            var g = new GameObject(n);
            g.layer = Layer;
            g.transform.SetParent(parent != null ? parent : _world, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot;
            g.transform.localScale = scale;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        // ---- Taş kemerler ---------------------------------------------------------------------------------

        /// <summary>
        /// Taş bloklardan kemer (belge §10: "Kemerin merkez eğrisini tanımla; eğri boyunca taş bloklar"). flatUnder: eğilerek
        /// geçilen engel kemeri — alt açıklık düz (çarpışma kutusuyla aynı 1,0 m), üstü basık kemer; değilse yarım daire süs kemeri.
        /// </summary>
        private void StoneArch(Transform root, float span, float rise, float baseY, float thick, Color c, bool flatUnder, int blocks)
        {
            var dark = Color.Lerp(c, Color.black, 0.12f);
            float halfSpan = span * 0.5f;
            // Kemer merkez eğrisi: elips yayı (yarım daire ya da basık).
            for (int i = 0; i < blocks; i++)
            {
                float a0 = Mathf.PI * i / blocks, a1 = Mathf.PI * (i + 1) / blocks, am = (a0 + a1) * 0.5f;
                var p = new Vector3(-Mathf.Cos(am) * halfSpan, baseY + Mathf.Sin(am) * rise, 0f);
                var d = new Vector3(Mathf.Sin(am) * halfSpan, Mathf.Cos(am) * rise, 0f);
                float len = Vector3.Distance(new Vector3(-Mathf.Cos(a0) * halfSpan, Mathf.Sin(a0) * rise, 0f), new Vector3(-Mathf.Cos(a1) * halfSpan, Mathf.Sin(a1) * rise, 0f));
                var rot = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                PrimQ(PrimitiveType.Cube, "ArchBeam", p, new Vector3(len * 0.96f, thick, 0.62f), i % 2 == 0 ? c : dark, root, rot);
            }
            if (flatUnder)
            {
                // Düz alt kiriş: kayarak geçilecek açıklığın üstü net okunsun.
                PrimQ(PrimitiveType.Cube, "ArchBeam", new Vector3(0f, baseY - thick * 0.15f, 0f), new Vector3(span + 0.3f, thick * 0.7f, 0.64f), dark, root, Quaternion.identity);
                // Kilit taşı.
                PrimQ(PrimitiveType.Cube, "ArchPost", new Vector3(0f, baseY + rise, 0f), new Vector3(0.42f, thick * 1.25f, 0.7f), Color.Lerp(c, Color.white, 0.15f), root, Quaternion.identity);
            }
        }

        // ---- Fener ---------------------------------------------------------------------------------------

        /// <summary>Fener (belge §10): pahlı direk ve taban, metal çerçeve, yarı saydam cam, ışıldayan iç, üst bağlantı. Gerçek ışık yok.</summary>
        private void Lantern(Transform r, Color pole, Color glow)
        {
            Prim(PrimitiveType.Cylinder, "LampPole", new Vector3(0f, 1.35f, 0f), new Vector3(0.12f, 1.35f, 0.12f), pole, r);
            Prim(PrimitiveType.Cylinder, "LampPole", new Vector3(0f, 0.1f, 0f), new Vector3(0.32f, 0.1f, 0.32f), pole, r);
            Prim(PrimitiveType.Cylinder, "LampPole", new Vector3(0f, 0.26f, 0f), new Vector3(0.2f, 0.06f, 0.2f), pole, r);
            Box("LampPole", new Vector3(0f, 2.74f, 0f), new Vector3(0.4f, 0.07f, 0.4f), pole, r);
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? -1f : 1f, sz = i < 2 ? -1f : 1f;
                Box("LampPole", new Vector3(sx * 0.17f, 2.98f, sz * 0.17f), new Vector3(0.04f, 0.46f, 0.04f), pole, r);
            }
            var glass = Box("LampGlass", new Vector3(0f, 2.98f, 0f), new Vector3(0.32f, 0.42f, 0.32f), new Color(1f, 0.95f, 0.85f, 0.35f), r);
            glass.GetComponent<MeshRenderer>().sharedMaterial = GlassMat(new Color(1f, 0.93f, 0.78f, 0.38f));
            Prim(PrimitiveType.Sphere, "LampGlow", new Vector3(0f, 2.96f, 0f), new Vector3(0.18f, 0.24f, 0.18f), glow, r);
            Prim(PrimitiveType.Cylinder, "LampPole", new Vector3(0f, 3.26f, 0f), new Vector3(0.46f, 0.05f, 0.46f), pole, r);
            Prim(PrimitiveType.Sphere, "LampPole", new Vector3(0f, 3.36f, 0f), new Vector3(0.12f, 0.12f, 0.12f), pole, r);
        }

        // ---- Halat ---------------------------------------------------------------------------------------

        /// <summary>İki nokta arası sarkık halat (zincir eğrisi yaklaşımı), boru mesh.</summary>
        private void Rope(Vector3 a, Vector3 b, float sag, float r, Color c)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;
                pts.Add(Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t));
            }
            var mesh = RunMeshKit.Tube(pts, r, 6);
            _owned.Add(mesh);
            MeshObj("Rope", mesh, new[] { MatT(c, Tx.Wood, 0.1f) }, null, Vector3.zero, Quaternion.identity, Vector3.one, false);
        }
    }
}
