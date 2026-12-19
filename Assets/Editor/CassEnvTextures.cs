using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CassPrototype.EditorTools
{
    // Generates tiling procedural albedo + normal textures for the ENV_* map
    // materials and gives the baked environment meshes world-projected UVs.
    // The mesh builder writes no UVs, so a plain texture assignment would sample
    // one texel; UVs are derived per triangle from its dominant face axis.
    public static class CassEnvTextures
    {
        const string MatFolder = "Assets/Materials/Cass/Map";
        const string TexFolder = "Assets/Materials/Cass/Map/Textures";
        const string MeshFolder = "Assets/Meshes/Cass/Map";
        const int Size = 512;
        const float MeshUvScale = 0.25f;

        struct MatBinding
        {
            public string name;
            public string family;
            public float tileX;
            public float tileY;
            public float bump;
            public MatBinding(string name, string family, float tileX, float tileY, float bump)
            {
                this.name = name; this.family = family; this.tileX = tileX; this.tileY = tileY; this.bump = bump;
            }
        }

        static readonly MatBinding[] Bindings =
        {
            new MatBinding("ENV_ASPHALT", "asphalt", 1.5f, 1.5f, 0.75f),
            new MatBinding("ENV_OFFROAD", "dirt", 1f, 1f, 0.75f),
            new MatBinding("ENV_SIDEWALK", "paving", 1f, 1f, 0.6f),
            new MatBinding("ENV_HIGHWAY_CONCRETE", "concrete", 1f, 1f, 0.55f),
            new MatBinding("ENV_BRIDGE_CONCRETE", "concrete", 1f, 1f, 0.55f),
            new MatBinding("ENV_BRIDGE_STEEL", "metal", 1f, 1f, 0.4f),
            new MatBinding("ENV_WALL_CONCRETE", "concrete", 1f, 1f, 0.55f),
            new MatBinding("ENV_WALL_BRICK", "brick", 2f, 2f, 0.85f),
            new MatBinding("ENV_WALL_SAGE", "stucco", 1f, 1f, 0.35f),
            new MatBinding("ENV_WALL_SAND", "stucco", 1f, 1f, 0.35f),
            new MatBinding("ENV_WALL_SLATE", "stucco", 1f, 1f, 0.35f),
            new MatBinding("ENV_ROOF", "shingle", 2f, 2f, 0.75f),
            new MatBinding("ENV_ROOF_TILE", "roof_tile", 2f, 2f, 0.8f),
            new MatBinding("ENV_DOOR", "wood", 1f, 1f, 0.5f),
            new MatBinding("ENV_HOUSE_FLOOR", "wood", 1f, 1f, 0.5f),
            new MatBinding("ENV_HOUSE_TRIM", "paint", 1f, 1f, 0.2f),
            new MatBinding("ENV_HOUSE_METAL", "metal", 1f, 1f, 0.4f),
            new MatBinding("ENV_PROP_CONCRETE", "concrete", 1f, 1f, 0.55f),
            new MatBinding("ENV_PROP_METAL", "metal", 1f, 1f, 0.4f),
            new MatBinding("ENV_PROP_WOOD", "wood", 1f, 1f, 0.5f),
            new MatBinding("ENV_PROP_LEAF", "foliage", 1f, 1f, 0.65f),
            new MatBinding("ENV_PROP_SIGN", "paint", 1f, 1f, 0.2f),
            new MatBinding("ENV_PROP_CAR", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_RED", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_WHITE", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_BLACK", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_SILVER", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_BLUE", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_GREEN", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_YELLOW", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_CAR_ORANGE", "paint", 1f, 1f, 0.18f),
            new MatBinding("ENV_PROP_TYRE", "rubber", 2f, 2f, 0.7f),
            new MatBinding("ENV_PROP_CHROME", "metal", 1f, 1f, 0.35f),
            new MatBinding("ENV_PROP_GLASS", "paint", 1f, 1f, 0.1f),
            new MatBinding("ENV_MARKING", "paint", 1f, 1f, 0.25f),
            new MatBinding("ENV_FABRIC_BED", "fabric", 1.5f, 1.5f, 0.45f),
            new MatBinding("ENV_FABRIC_SOFA", "fabric", 1.5f, 1.5f, 0.45f),
            new MatBinding("ENV_GRASS", "foliage", 1f, 1f, 0.65f),
            new MatBinding("ENV_PATH", "paving", 1f, 1f, 0.6f),
            new MatBinding("ENV_SKATE_CONCRETE", "concrete", 1f, 1f, 0.55f)
        };

        public static void ApplyAll()
        {
            int uvMeshes = AddWorldUvs();
            int textures = GenerateTextures();
            int materials = ApplyMaterials();
            Debug.Log("[CASS] ENVTEXTURES DONE uvMeshes=" + uvMeshes + " textures=" + textures + " materials=" + materials);
        }

        // Every vertex of the baked map meshes is unshared (one vertex per triangle
        // corner), so a face-normal projection writes a seamless planar UV set.
        static int AddWorldUvs()
        {
            if (!Directory.Exists(MeshFolder))
            {
                Debug.LogWarning("[CASS] ENVTEXTURES missing mesh folder " + MeshFolder);
                return 0;
            }
            string[] guids = AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder });
            int count = 0;
            for (int gi = 0; gi < guids.Length; gi++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[gi]);
                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh == null) continue;
                Vector3[] verts = mesh.vertices;
                int subCount = mesh.subMeshCount;
                bool any = false;
                for (int s = 0; s < subCount; s++)
                {
                    int[] tris = mesh.GetTriangles(s);
                    if (tris != null && tris.Length > 0) { any = true; break; }
                }
                if (!any || verts.Length == 0) continue;

                Vector2[] uvs = new Vector2[verts.Length];
                bool[] assigned = new bool[verts.Length];
                for (int s = 0; s < subCount; s++)
                {
                    int[] tris = mesh.GetTriangles(s);
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                        Vector3 p0 = verts[i0], p1 = verts[i1], p2 = verts[i2];
                        Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                        float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                        int mode = (ay >= ax && ay >= az) ? 0 : (ax >= az ? 1 : 2);
                        AssignUv(uvs, assigned, i0, p0, mode);
                        AssignUv(uvs, assigned, i1, p1, mode);
                        AssignUv(uvs, assigned, i2, p2, mode);
                    }
                }
                mesh.uv = uvs;
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                count++;
            }
            AssetDatabase.SaveAssets();
            return count;
        }

        static void AssignUv(Vector2[] uvs, bool[] assigned, int index, Vector3 p, int mode)
        {
            // mode 0 = top/bottom (x,z); 1 = x-facing wall (z,y); 2 = z-facing wall (x,y)
            if (mode == 0) uvs[index] = new Vector2(p.x, p.z) * MeshUvScale;
            else if (mode == 1) uvs[index] = new Vector2(p.z, p.y) * MeshUvScale;
            else uvs[index] = new Vector2(p.x, p.y) * MeshUvScale;
            assigned[index] = true;
        }

        static int GenerateTextures()
        {
            EnsureFolder(TexFolder);
            string[] families = { "asphalt", "concrete", "stucco", "brick", "roof_tile", "shingle", "wood", "metal", "fabric", "dirt", "paving", "foliage", "paint", "rubber" };
            HashSet<string> seen = new HashSet<string>();
            int written = 0;
            for (int i = 0; i < families.Length; i++)
            {
                if (!seen.Add(families[i])) continue;
                float[] lum = new float[Size * Size];
                float[] h = new float[Size * Size];
                FillFamily(families[i], lum, h);
                float strength;
                switch (families[i])
                {
                    case "asphalt": strength = 3.2f; break;
                    case "brick": strength = 3.6f; break;
                    case "roof_tile": strength = 3.2f; break;
                    case "shingle": strength = 3.0f; break;
                    case "dirt": strength = 3.2f; break;
                    case "foliage": strength = 2.8f; break;
                    case "concrete": strength = 2.4f; break;
                    case "paving": strength = 2.4f; break;
                    case "wood": strength = 2.2f; break;
                    case "fabric": strength = 1.8f; break;
                    case "metal": strength = 1.1f; break;
                    case "stucco": strength = 1.3f; break;
                    case "rubber": strength = 3.0f; break;
                    default: strength = 0.8f; break;
                }
                WritePng(TexFolder + "/env_" + families[i] + "_a.png", BuildAlbedo(lum), false);
                WritePng(TexFolder + "/env_" + families[i] + "_n.png", BuildNormal(h, strength), true);
                written += 2;
            }
            AssetDatabase.Refresh();
            return written;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static Color32[] BuildAlbedo(float[] lum)
        {
            Color32[] px = new Color32[Size * Size];
            for (int i = 0; i < px.Length; i++)
            {
                byte v = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(lum[i]) * 255f), 0, 255);
                px[i] = new Color32(v, v, v, 255);
            }
            return px;
        }

        static Color32[] BuildNormal(float[] h, float strength)
        {
            Color32[] px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                int ym = ((y - 1) + Size) % Size;
                int yp = (y + 1) % Size;
                for (int x = 0; x < Size; x++)
                {
                    int xm = ((x - 1) + Size) % Size;
                    int xp = (x + 1) % Size;
                    float dx = (h[y * Size + xp] - h[y * Size + xm]) * strength;
                    float dy = (h[yp * Size + x] - h[ym * Size + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * Size + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                        255);
                }
            }
            return px;
        }

        static void WritePng(string assetPath, Color32[] px, bool normalMap)
        {
            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(px);
            tex.Apply();
            byte[] bytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            string abs = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(abs));
            File.WriteAllBytes(abs, bytes);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
                imp.sRGBTexture = !normalMap;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.filterMode = FilterMode.Trilinear;
                imp.anisoLevel = 8;
                imp.mipmapEnabled = true;
                imp.maxTextureSize = Size;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
        }

        static int ApplyMaterials()
        {
            int count = 0;
            for (int i = 0; i < Bindings.Length; i++)
            {
                MatBinding b = Bindings[i];
                string matPath = MatFolder + "/" + b.name + ".mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    Debug.LogWarning("[CASS] ENVTEXTURES missing material " + matPath);
                    continue;
                }
                Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(TexFolder + "/env_" + b.family + "_a.png");
                Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(TexFolder + "/env_" + b.family + "_n.png");
                if (albedo == null || normal == null)
                {
                    Debug.LogWarning("[CASS] ENVTEXTURES missing textures for family " + b.family);
                    continue;
                }
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTextureScale("_BaseMap", new Vector2(b.tileX, b.tileY));
                mat.SetTextureOffset("_BaseMap", Vector2.zero);
                mat.SetTexture("_BumpMap", normal);
                mat.SetTextureScale("_BumpMap", new Vector2(b.tileX, b.tileY));
                mat.SetTextureOffset("_BumpMap", Vector2.zero);
                if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", b.bump);
                mat.EnableKeyword("_NORMALMAP");
                EditorUtility.SetDirty(mat);
                count++;
                Debug.Log("[CASS] ENVTEXTURES material " + b.name + " <- " + b.family + " tile=" + b.tileX + "x" + b.tileY);
            }
            AssetDatabase.SaveAssets();
            return count;
        }

        // ---------------- procedural patterns ----------------

        static void FillFamily(string family, float[] lum, float[] h)
        {
            for (int y = 0; y < Size; y++)
            {
                float v = (y + 0.5f) / Size;
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float l, hh;
                    switch (family)
                    {
                        case "asphalt": PatternAsphalt(u, v, out l, out hh); break;
                        case "concrete": PatternConcrete(u, v, out l, out hh); break;
                        case "stucco": PatternStucco(u, v, out l, out hh); break;
                        case "brick": PatternBrick(u, v, out l, out hh); break;
                        case "roof_tile": PatternRoofTile(u, v, out l, out hh); break;
                        case "shingle": PatternShingle(u, v, out l, out hh); break;
                        case "wood": PatternWood(u, v, out l, out hh); break;
                        case "metal": PatternMetal(u, v, out l, out hh); break;
                        case "fabric": PatternFabric(u, v, out l, out hh); break;
                        case "dirt": PatternDirt(u, v, out l, out hh); break;
                        case "paving": PatternPaving(u, v, out l, out hh); break;
                        case "foliage": PatternFoliage(u, v, out l, out hh); break;
                        case "rubber": PatternRubber(u, v, out l, out hh); break;
                        default: PatternPaint(u, v, out l, out hh); break;
                    }
                    int idx = y * Size + x;
                    lum[idx] = l;
                    h[idx] = hh;
                }
            }
        }

        static void PatternAsphalt(float u, float v, out float l, out float h)
        {
            float fine = VNoise(u * 96f, v * 96f, 96, 96, 11);
            float agg = VNoise(u * 128f, v * 128f, 128, 128, 23);
            float mid = VNoise(u * 12f, v * 12f, 12, 12, 31);
            float macro = Fbm(u, v, 3, 4, 41);
            float bright = SmoothStep(0.55f, 0.9f, agg);
            l = 0.68f + 0.20f * (fine - 0.5f) + 0.16f * (agg - 0.5f) + 0.10f * (bright - 0.35f) + 0.12f * (macro - 0.5f) + 0.06f * (mid - 0.5f);
            h = 0.50f + 0.28f * fine + 0.16f * agg + 0.06f * mid;
        }

        static void PatternConcrete(float u, float v, out float l, out float h)
        {
            float f = Fbm(u, v, 3, 5, 53);
            float pores = VNoise(u * 72f, v * 72f, 72, 72, 59);
            float fine = VNoise(u * 140f, v * 140f, 140, 140, 61);
            float pit = SmoothStep(0.70f, 0.92f, pores);
            float stain = Fbm(u + 0.31f, v + 0.17f, 2, 3, 67);
            l = 0.76f + 0.22f * (f - 0.5f) + 0.10f * (fine - 0.5f) - 0.17f * pit - 0.10f * (stain - 0.5f);
            h = 0.52f + 0.42f * (f - 0.5f) + 0.16f * (fine - 0.5f) - 0.22f * pit;
        }

        static void PatternStucco(float u, float v, out float l, out float h)
        {
            float f = Fbm(u, v, 6, 4, 71);
            float trowel = VNoise(u * 18f, v * 22f, 18, 22, 73);
            float fine = VNoise(u * 90f, v * 90f, 90, 90, 79);
            l = 0.84f + 0.16f * (f - 0.5f) + 0.08f * (fine - 0.5f) + 0.04f * (trowel - 0.5f);
            h = 0.50f + 0.32f * (f - 0.5f) + 0.20f * (trowel - 0.5f) + 0.10f * (fine - 0.5f);
        }

        static void PatternBrick(float u, float v, out float l, out float h)
        {
            const int rows = 8, cols = 4;
            float vv = v * rows;
            int row = Mathf.FloorToInt(vv);
            float fv = vv - row;
            float uu = u * cols + ((row & 1) == 0 ? 0f : 0.5f);
            int col = Mathf.FloorToInt(uu);
            float fu = uu - Mathf.Floor(uu);
            float brickRand = Hash(Mod(col, cols), Mod(row, rows), 101);
            float brickNoise = VNoise(u * 40f, v * 40f, 40, 40, 103);
            float fine = VNoise(u * 110f, v * 110f, 110, 110, 107);
            float edgeX = Mathf.Min(fu, 1f - fu) / 0.055f;
            float edgeY = Mathf.Min(fv, 1f - fv) / 0.10f;
            float edge = Mathf.Clamp01(Mathf.Min(edgeX, edgeY));
            bool mortar = edge <= 0f;
            if (mortar)
            {
                l = 0.88f + 0.08f * (fine - 0.5f);
                h = 0.22f + 0.08f * (fine - 0.5f);
            }
            else
            {
                float bevel = SmoothStep(0f, 0.35f, edge);
                float tone = 0.66f + 0.24f * brickRand + 0.10f * (brickNoise - 0.5f) + 0.06f * (fine - 0.5f);
                l = tone - 0.12f * (1f - bevel);
                h = 0.42f + 0.36f * bevel + 0.10f * (brickNoise - 0.5f) + 0.05f * (fine - 0.5f);
            }
        }

        static void PatternRoofTile(float u, float v, out float l, out float h)
        {
            const int rows = 8, cols = 6;
            float vv = v * rows;
            int row = Mathf.FloorToInt(vv);
            float fv = vv - row;
            float uu = u * cols + ((row & 1) == 0 ? 0f : 0.5f);
            int col = Mathf.FloorToInt(uu);
            float fu = uu - Mathf.Floor(uu);
            float rand = Hash(Mod(col, cols), Mod(row, rows), 127);
            float barrel = Mathf.Cos((fu - 0.5f) * Mathf.PI);
            float groove = Mathf.Clamp01(Mathf.Min(Mathf.Min(fu, 1f - fu) / 0.07f, Mathf.Min(fv, 1f - fv) / 0.07f));
            float grain = VNoise(u * 70f, v * 70f, 70, 70, 131);
            float fine = VNoise(u * 140f, v * 140f, 140, 140, 137);
            float tileShade = 0.64f + 0.22f * rand + 0.12f * barrel - 0.08f * fv + 0.08f * (grain - 0.5f);
            l = Mathf.Lerp(0.38f, tileShade, groove) + 0.04f * (fine - 0.5f);
            h = 0.28f + 0.44f * groove + 0.26f * barrel * groove + 0.06f * (grain - 0.5f);
        }

        static void PatternShingle(float u, float v, out float l, out float h)
        {
            const int rows = 10, cols = 6;
            float vv = v * rows;
            int row = Mathf.FloorToInt(vv);
            float fv = vv - row;
            float uu = u * cols + ((row & 1) == 0 ? 0f : 0.5f);
            int col = Mathf.FloorToInt(uu);
            float fu = uu - Mathf.Floor(uu);
            float rand = Hash(Mod(col, cols), Mod(row, rows), 149);
            float grain = VNoise(u * 96f, v * 96f, 96, 96, 151);
            float fine = VNoise(u * 150f, v * 150f, 150, 150, 157);
            float gapU = Mathf.Clamp01(Mathf.Min(fu, 1f - fu) / 0.05f);
            float gapV = Mathf.Clamp01((1f - fv) / 0.16f);
            float lip = SmoothStep(0f, 1f, Mathf.Min(gapU, gapV));
            float tab = 0.64f + 0.20f * rand + 0.12f * (grain - 0.5f) + 0.06f * (fine - 0.5f) - 0.10f * fv;
            l = Mathf.Lerp(0.36f, tab, lip);
            h = 0.25f + 0.50f * lip + 0.10f * fv + 0.08f * (grain - 0.5f);
        }

        static void PatternWood(float u, float v, out float l, out float h)
        {
            const int planks = 4;
            float uu = u * planks;
            int plank = Mathf.FloorToInt(uu);
            float fu = uu - plank;
            float rand = Hash(Mod(plank, planks), 0, 173);
            float warp = VNoise(u, v, 4, 4, 179);
            float grain = VNoise((u + warp * 0.015f) * 28f, v * 3f, 28, 3, 181);
            float fine = VNoise((u + warp * 0.02f) * 90f, v * 6f, 90, 6, 191);
            float ring = 0.5f + 0.5f * Mathf.Sin((u * planks * 2.2f + warp * 0.9f + rand * 5f) * Mathf.PI * 2f);
            float seam = Mathf.Clamp01(Mathf.Min(fu, 1f - fu) / 0.025f);
            float tone = 0.68f + 0.14f * rand + 0.12f * (grain - 0.5f) + 0.07f * (fine - 0.5f) + 0.06f * (ring - 0.5f);
            l = Mathf.Lerp(0.34f, tone, SmoothStep(0f, 1f, seam));
            h = 0.30f + 0.44f * seam + 0.14f * grain + 0.08f * ring;
        }

        static void PatternMetal(float u, float v, out float l, out float h)
        {
            float streak = VNoise(u * 4f, v * 64f, 4, 64, 197);
            float fine = VNoise(u * 12f, v * 128f, 12, 128, 199);
            float macro = Fbm(u, v, 3, 3, 211);
            l = 0.82f + 0.16f * (streak - 0.5f) + 0.08f * (fine - 0.5f) + 0.08f * (macro - 0.5f);
            h = 0.50f + 0.28f * (streak - 0.5f) + 0.14f * (fine - 0.5f) + 0.10f * (macro - 0.5f);
        }

        static void PatternFabric(float u, float v, out float l, out float h)
        {
            float wu = Mathf.Sin(u * Mathf.PI * 2f * 32f);
            float wv = Mathf.Sin(v * Mathf.PI * 2f * 32f);
            float weave = wu * wv;
            float fuzz = VNoise(u * 100f, v * 100f, 100, 100, 223);
            float macro = Fbm(u, v, 4, 3, 227);
            l = 0.74f + 0.16f * weave + 0.10f * (fuzz - 0.5f) + 0.08f * (macro - 0.5f);
            h = 0.50f + 0.30f * weave + 0.14f * (fuzz - 0.5f);
        }

        static void PatternDirt(float u, float v, out float l, out float h)
        {
            float f = Fbm(u, v, 4, 5, 229);
            float pebble = VNoise(u * 48f, v * 48f, 48, 48, 233);
            float fine = VNoise(u * 130f, v * 130f, 130, 130, 239);
            float stone = SmoothStep(0.68f, 0.9f, pebble);
            l = 0.64f + 0.26f * (f - 0.5f) + 0.22f * (stone - 0.15f) + 0.12f * (fine - 0.5f);
            h = 0.44f + 0.30f * (f - 0.5f) + 0.34f * stone + 0.12f * (fine - 0.5f);
        }

        static void PatternPaving(float u, float v, out float l, out float h)
        {
            const int cells = 4;
            float uu = u * cells, vv = v * cells;
            int cx = Mathf.FloorToInt(uu), cy = Mathf.FloorToInt(vv);
            float fu = uu - cx, fv = vv - cy;
            float rand = Hash(Mod(cx, cells), Mod(cy, cells), 241);
            float f = Fbm(u, v, 5, 4, 251);
            float fine = VNoise(u * 120f, v * 120f, 120, 120, 257);
            float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(fu, 1f - fu), Mathf.Min(fv, 1f - fv)) / 0.035f);
            float bevel = SmoothStep(0f, 0.5f, edge);
            float slab = 0.72f + 0.16f * rand + 0.16f * (f - 0.5f) + 0.08f * (fine - 0.5f);
            l = Mathf.Lerp(0.48f, slab, bevel);
            h = 0.22f + 0.52f * bevel + 0.12f * (f - 0.5f) + 0.06f * (fine - 0.5f);
        }

        static void PatternFoliage(float u, float v, out float l, out float h)
        {
            float f = Fbm(u, v, 8, 4, 263);
            float f2 = Fbm(u + 0.37f, v + 0.19f, 16, 3, 269);
            float fine = VNoise(u * 150f, v * 150f, 150, 150, 271);
            float leaf = Mathf.Clamp01((f - 0.35f) * 2.2f);
            l = 0.54f + 0.32f * leaf + 0.16f * (f2 - 0.5f) + 0.08f * (fine - 0.5f);
            h = 0.34f + 0.40f * leaf + 0.18f * (f2 - 0.5f) + 0.10f * (fine - 0.5f);
        }

        static void PatternPaint(float u, float v, out float l, out float h)
        {
            float macro = Fbm(u, v, 4, 3, 277);
            float fine = VNoise(u * 128f, v * 128f, 128, 128, 281);
            float mid = VNoise(u * 24f, v * 24f, 24, 24, 283);
            l = 0.88f + 0.10f * (macro - 0.5f) + 0.06f * (mid - 0.5f) + 0.04f * (fine - 0.5f);
            h = 0.50f + 0.30f * (fine - 0.5f) + 0.20f * (macro - 0.5f);
        }

        // Tyre rubber: matte grain + angled tread blocks.
        static void PatternRubber(float u, float v, out float l, out float h)
        {
            float grain = VNoise(u * 150f, v * 150f, 150, 150, 291);
            float block = Mathf.Abs(Mathf.Sin((u * 7f + v * 9f) * Mathf.PI));
            float groove = SmoothStep(0.72f, 0.94f, block);
            l = 0.52f + 0.14f * (grain - 0.5f) - 0.16f * groove;
            h = 0.62f - 0.36f * groove + 0.12f * (grain - 0.5f);
        }

        // ---------------- noise helpers ----------------

        static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        static int Mod(int a, int m)
        {
            int r = a % m;
            return r < 0 ? r + m : r;
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777216f;
            }
        }

        static float VNoise(float x, float y, int periodX, int periodY, int seed)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float tx = fx * fx * (3f - 2f * fx);
            float ty = fy * fy * (3f - 2f * fy);
            int x0 = Mod(ix, periodX), x1 = Mod(ix + 1, periodX);
            int y0 = Mod(iy, periodY), y1 = Mod(iy + 1, periodY);
            float a = Hash(x0, y0, seed);
            float b = Hash(x1, y0, seed);
            float c = Hash(x0, y1, seed);
            float d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        static float Fbm(float u, float v, int basePeriod, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 1f;
            float total = 0f;
            int period = basePeriod;
            for (int i = 0; i < octaves; i++)
            {
                // Sample periodic noise so every octave tiles at the texture edge.
                float x = u * period;
                float y = v * period;
                sum += VNoise(x, y, period, period, seed + i * 17) * amp;
                total += amp;
                amp *= 0.5f;
                period *= 2;
            }
            return total > 0f ? sum / total : 0f;
        }
    }
}
