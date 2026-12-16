using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DrivingSim.EditorTools
{
    /// <summary>
    /// Menu "DrivingSim/Build World": generates the whole simulation scene.
    ///  - terrain from a procedural height map (hills, mountains at the border), textured (ambientCG, CC0)
    ///  - closed road loop of ~5.5 km (mesh with asphalt, gravel shoulders and lane markings)
    ///  - suburb, city, busy section, forests, rocks, street lights, signs (Kenney, CC0)
    ///  - the team's car (Assets/Models/car.fbx) with controller, visuals, audio, mirrors
    ///  - parked and moving traffic, camera rig, scenario, HUD, replay
    /// Running it again rebuilds everything from scratch (same seed = same world).
    /// </summary>
    public static class WorldBuilder
    {
        const string Gen = "Assets/Generated/World";
        const string Kenney = "Assets/ThirdParty/Kenney";
        const string AmbientCG = "Assets/ThirdParty/ambientCG";
        const string ScenePath = "Assets/Scenes/DrivingWorld.unity";
        const string CarModelPath = "Assets/Models/car.fbx";

        // Map size. The assignment asks for >= 5 km of road for the final version:
        // for that use TerrainSize = 2600, RoadRadius = 860 (gives ~5.9 km) and HeightRes = 1025.
        const float TerrainSize = 2600f;
        const float RoadRadius = 860f;   // mean radius of the road loop (~5.9 km of road)
        const float TerrainHeight = 160f;
        const int HeightRes = 1025;
        const int AlphaRes = 1024;

        static readonly float Area = Mathf.Min(1f, TerrainSize * TerrainSize / (2600f * 2600f) * 1.6f); // object counts relative to the big map
        const float RoadHalf = 4f;       // asphalt half width (2 lanes x 3.6 m + margins)
        const float ShoulderHalf = 5.5f; // gravel shoulder outer edge
        const float LaneWidth = 3.6f;
        const float TargetSpacing = 2f;

        // zones along the road, set from the road length (fractions of the loop)
        static Vector2 SuburbZone, CityZone;

        static System.Random rng;
        static Terrain terrain;
        static Vector3[] road;
        static float spacing;
        static float[] distMap;   // distance of each heightmap cell to the road
        static float[] sMap;      // road distance of the closest point
        static readonly Dictionary<GameObject, Bounds> boundsCache = new Dictionary<GameObject, Bounds>();
        static readonly Dictionary<GameObject, bool> flipCache = new Dictionary<GameObject, bool>();

        enum Fit { Height, MaxXZ }
        enum Col { None, Box, Trunk }

        [MenuItem("DrivingSim/Build World", priority = 0)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try { BuildInternal(); }
            finally { EditorUtility.ClearProgressBar(); }
        }

        /// <summary>Command line: Unity.exe -batchmode -projectPath . -executeMethod DrivingSim.EditorTools.WorldBuilder.BuildBatch -quit</summary>
        public static void BuildBatch()
        {
            try
            {
                BuildInternal();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static void Progress(string msg, float p) => EditorUtility.DisplayProgressBar("DrivingSim - Build World", msg, p);

        static void BuildInternal()
        {
            rng = new System.Random(20261216);
            boundsCache.Clear();
            flipCache.Clear();

            Progress("Priprema asseta", 0.02f);
            PrepareImporters();
            if (AssetDatabase.IsValidFolder(Gen)) AssetDatabase.DeleteAsset(Gen);
            EnsureFolder(Gen);
            EnsureFolder(Gen + "/Materials");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            Progress("Cesta", 0.05f);
            road = GenerateRoadLoop(out spacing);
            float length = road.Length * spacing;
            Debug.Log($"[DrivingSim] Road loop length: {length:0} m ({road.Length} points, spacing {spacing:0.000} m)");
            SuburbZone = new Vector2(0.10f, 0.24f) * length;
            CityZone = new Vector2(0.38f, 0.52f) * length;

            Progress("Teren", 0.1f);
            terrain = BuildTerrain();

            Progress("Mesh ceste", 0.35f);
            var roadPath = BuildRoadObject();

            var env = new GameObject("Environment").transform;
            Progress("Naselje", 0.4f);
            BuildSuburb(env);
            Progress("Grad", 0.45f);
            BuildCity(env);
            Progress("Zahtjevna dionica i znakovi", 0.5f);
            BuildRoadside(env);
            Progress("Suma i kamenje", 0.55f);
            BuildNature(env);

            Progress("Auto", 0.8f);
            var player = BuildPlayer(roadPath);

            Progress("Kamera, HUD", 0.92f);
            BuildManagers(player);

            Progress("Spremanje scene", 0.97f);
            EnsureFolder("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[DrivingSim] World built and saved to " + ScenePath + ". Press Play!");
        }

        // ------------------------------------------------------------------ assets

        static void PrepareImporters()
        {
            if (AssetImporter.GetAtPath(CarModelPath) is ModelImporter mi && (mi.importCameras || mi.importLights))
            {
                mi.importCameras = false;
                mi.importLights = false;
                mi.SaveAndReimport();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { AmbientCG }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("_NormalGL")) continue;
                if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.SaveAndReimport();
                }
            }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        static GameObject Model(string kit, string name)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{Kenney}/{kit}/{name}.fbx");
            if (go == null) Debug.LogWarning($"[DrivingSim] Missing model {kit}/{name}.fbx");
            return go;
        }

        static GameObject[] Models(string kit, params string[] names)
        {
            var list = new List<GameObject>();
            foreach (var n in names) { var m = Model(kit, n); if (m) list.Add(m); }
            return list.ToArray();
        }

        static Texture2D Tex(string set, string kind) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{AmbientCG}/{set}/{set}_{kind}.jpg");

        static Shader LitShader()
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            return sh != null ? sh : Shader.Find("Standard");
        }

        static Material SaveMat(Material m, string name)
        {
            AssetDatabase.CreateAsset(m, $"{Gen}/Materials/{name}.mat");
            return m;
        }

        static Material Lit(string name, Color color, Texture2D albedo = null, Texture2D normal = null, float smoothness = 0.2f)
        {
            var m = new Material(LitShader());
            m.SetColor("_BaseColor", color);
            m.SetColor("_Color", color);
            if (albedo) { m.SetTexture("_BaseMap", albedo); m.SetTexture("_MainTex", albedo); }
            if (normal) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_Smoothness", smoothness);
            return SaveMat(m, name);
        }

        static Material Emissive(string name, Color baseColor, Color emission)
        {
            var m = new Material(LitShader());
            m.SetColor("_BaseColor", baseColor);
            m.SetColor("_Color", baseColor);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return SaveMat(m, name);
        }

        static float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        static T Pick<T>(T[] arr) => arr == null || arr.Length == 0 ? default : arr[rng.Next(arr.Length)];

        // ------------------------------------------------------------------ road + height

        static Vector3[] GenerateRoadLoop(out float outSpacing)
        {
            const int dense = 40000;
            const float R0 = RoadRadius;
            bool big = RoadRadius > 600f;
            var pts = new Vector3[dense];
            for (int i = 0; i < dense; i++)
            {
                float th = i / (float)dense * Mathf.PI * 2f;
                // low harmonics give the overall shape, higher ones give curves (min radius ~120 m, length ~5.9 km)
                float r = R0 * (1f + 0.12f * Mathf.Sin(2f * th + 0.6f) + 0.07f * Mathf.Sin(3f * th + 2.1f) + 0.035f * Mathf.Sin(5f * th + 4.0f)
                                   + 0.04f * Mathf.Sin(8f * th + 1.3f) + 0.02f * Mathf.Sin(13f * th + 0.4f)
                                   + (big ? 0.012f * Mathf.Sin(21f * th + 2.2f) + 0.006f * Mathf.Sin(31f * th + 5.1f) : 0f));
                pts[i] = new Vector3(r * Mathf.Cos(th), 0f, r * Mathf.Sin(th));
            }
            // arc-length resampling
            var cum = new float[dense + 1];
            for (int i = 0; i < dense; i++) cum[i + 1] = cum[i] + Vector3.Distance(pts[i], pts[(i + 1) % dense]);
            float L = cum[dense];
            int n = Mathf.RoundToInt(L / TargetSpacing);
            outSpacing = L / n;
            var res = new Vector3[n];
            int j = 0;
            for (int k = 0; k < n; k++)
            {
                float s = k * outSpacing;
                while (j < dense - 1 && cum[j + 1] < s) j++;
                float t = Mathf.InverseLerp(cum[j], cum[j + 1], s);
                res[k] = Vector3.Lerp(pts[j], pts[(j + 1) % dense], t);
            }
            // road elevation = smoothed terrain height (limits the grade)
            var y = new float[n];
            for (int k = 0; k < n; k++) y[k] = BaseHeight(res[k].x, res[k].z);
            for (int pass = 0; pass < 4; pass++) y = CircularSmooth(y, 45);
            for (int k = 0; k < n; k++) res[k].y = y[k];
            return res;
        }

        static float[] CircularSmooth(float[] a, int radius)
        {
            int n = a.Length;
            var o = new float[n];
            float sum = 0f;
            for (int k = -radius; k <= radius; k++) sum += a[((k % n) + n) % n];
            for (int i = 0; i < n; i++)
            {
                o[i] = sum / (2 * radius + 1);
                sum += a[(i + radius + 1) % n] - a[((i - radius) % n + n) % n];
            }
            return o;
        }

        static float Fbm(float x, float z, int octaves)
        {
            float amp = 1f, freq = 1f, sum = 0f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Mathf.PerlinNoise(x * freq + 31.7f + i * 13.1f, z * freq + 17.3f + i * 7.7f);
                norm += amp;
                amp *= 0.5f;
                freq *= 2f;
            }
            return sum / norm;
        }

        /// <summary>Natural terrain height (before the road is cut in), world units.</summary>
        static float BaseHeight(float x, float z)
        {
            float k = TerrainSize / 2600f;           // feature scale relative to the big map
            float half = TerrainSize * 0.5f;
            float h = 8f + 26f * k * Fbm(x / (560f * k), z / (560f * k), 4) + 4f * Fbm(x / 130f + 5f, z / 130f + 9f, 3);
            float r = Mathf.Sqrt(x * x + z * z);
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(half * 0.84f, half, r));
            h += edge * (TerrainHeight * 0.3f + TerrainHeight * 0.3f * Fbm(x / 220f, z / 220f, 3));
            return Mathf.Clamp(h, 1f, TerrainHeight - 1f);
        }

        static bool IsTown(float s) =>
            (s > SuburbZone.x - 40f && s < SuburbZone.y + 40f) || (s > CityZone.x - 40f && s < CityZone.y + 40f);

        static Terrain BuildTerrain()
        {
            float half = TerrainSize * 0.5f;
            float cell = TerrainSize / (HeightRes - 1);
            int N = HeightRes * HeightRes;
            var baseH = new float[N];
            distMap = new float[N];
            sMap = new float[N];
            var roadY = new float[N];
            var flatW = new float[N];
            var blendW = new float[N];
            for (int i = 0; i < N; i++) distMap[i] = float.MaxValue;

            for (int zi = 0; zi < HeightRes; zi++)
                for (int xi = 0; xi < HeightRes; xi++)
                    baseH[zi * HeightRes + xi] = BaseHeight(-half + xi * cell, -half + zi * cell);

            // stamp the road corridor into the height map
            int n = road.Length;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = road[i], b = road[(i + 1) % n];
                float s = i * spacing;
                bool town = IsTown(s);
                float flat = town ? 55f : 8.5f;
                float blend = town ? 35f : 26f;
                float R = flat + blend;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - R + half) / cell));
                int x1 = Mathf.Min(HeightRes - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + R + half) / cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z) - R + half) / cell));
                int z1 = Mathf.Min(HeightRes - 1, Mathf.CeilToInt((Mathf.Max(a.z, b.z) + R + half) / cell));
                Vector2 ab = new Vector2(b.x - a.x, b.z - a.z);
                float abLen2 = Mathf.Max(1e-6f, ab.sqrMagnitude);
                for (int zi = z0; zi <= z1; zi++)
                    for (int xi = x0; xi <= x1; xi++)
                    {
                        float px = -half + xi * cell, pz = -half + zi * cell;
                        Vector2 ap = new Vector2(px - a.x, pz - a.z);
                        float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / abLen2);
                        float dx = ap.x - ab.x * t, dz = ap.y - ab.y * t;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        int idx = zi * HeightRes + xi;
                        if (d < distMap[idx])
                        {
                            distMap[idx] = d;
                            sMap[idx] = (i + t) * spacing;
                            roadY[idx] = Mathf.Lerp(a.y, b.y, t);
                            flatW[idx] = flat;
                            blendW[idx] = blend;
                        }
                    }
            }

            var heights = new float[HeightRes, HeightRes];
            for (int zi = 0; zi < HeightRes; zi++)
                for (int xi = 0; xi < HeightRes; xi++)
                {
                    int idx = zi * HeightRes + xi;
                    float h = baseH[idx];
                    float d = distMap[idx];
                    if (d < float.MaxValue)
                    {
                        float target = roadY[idx] - 0.3f;
                        if (d <= flatW[idx]) h = target;
                        else if (d < flatW[idx] + blendW[idx])
                        {
                            float k = Mathf.SmoothStep(0f, 1f, (d - flatW[idx]) / blendW[idx]);
                            h = Mathf.Lerp(target, h, k);
                        }
                    }
                    heights[zi, xi] = Mathf.Clamp01(h / TerrainHeight);
                }

            var td = new TerrainData();
            td.heightmapResolution = HeightRes;
            td.alphamapResolution = AlphaRes;
            td.baseMapResolution = 1024;
            td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            td.SetHeights(0, 0, heights);

            var grass = MakeLayer("Grass", "Grass004", 7f);
            var dirt = MakeLayer("Dirt", "Ground037", 9f);
            var gravel = MakeLayer("Gravel", "Gravel022", 4f);
            td.terrainLayers = new[] { grass, dirt, gravel };

            var alpha = new float[AlphaRes, AlphaRes, 3];
            for (int az = 0; az < AlphaRes; az++)
                for (int ax = 0; ax < AlphaRes; ax++)
                {
                    float u = ax / (float)(AlphaRes - 1), v = az / (float)(AlphaRes - 1);
                    int hi = Mathf.RoundToInt(v * (HeightRes - 1)) * HeightRes + Mathf.RoundToInt(u * (HeightRes - 1));
                    float d = distMap[hi];
                    float steep = td.GetSteepness(u, v);
                    float wGravel = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(7f, 10f, d));
                    float wDirt = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(22f, 34f, steep));
                    float patch = Mathf.PerlinNoise(u * 40f + 3f, v * 40f + 8f);
                    wDirt = Mathf.Max(wDirt, Mathf.InverseLerp(0.68f, 0.8f, patch) * 0.8f);
                    wDirt *= 1f - wGravel;
                    float wGrass = Mathf.Max(0f, 1f - wGravel - wDirt);
                    alpha[az, ax, 0] = wGrass;
                    alpha[az, ax, 1] = wDirt;
                    alpha[az, ax, 2] = wGravel;
                }
            td.SetAlphamaps(0, 0, alpha);
            AssetDatabase.CreateAsset(td, $"{Gen}/TerrainData.asset");

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.position = new Vector3(-half, 0f, -half);
            var terr = go.GetComponent<Terrain>();
            var terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (terrainShader != null) terr.materialTemplate = SaveMat(new Material(terrainShader), "TerrainLit");
            terr.heightmapPixelError = 3f;
            terr.basemapDistance = 1200f;
            terr.drawInstanced = true;
            go.AddComponent<GroundSurface>().isRoad = false;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return terr;
        }

        static TerrainLayer MakeLayer(string name, string set, float tile)
        {
            var tl = new TerrainLayer
            {
                diffuseTexture = Tex(set, "Color"),
                normalMapTexture = Tex(set, "NormalGL"),
                tileSize = new Vector2(tile, tile)
            };
            AssetDatabase.CreateAsset(tl, $"{Gen}/{name}.terrainlayer");
            return tl;
        }

        static float GroundY(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

        static float DistToRoad(Vector3 p, out float s)
        {
            float half = TerrainSize * 0.5f, cell = TerrainSize / (HeightRes - 1);
            int xi = Mathf.Clamp(Mathf.RoundToInt((p.x + half) / cell), 0, HeightRes - 1);
            int zi = Mathf.Clamp(Mathf.RoundToInt((p.z + half) / cell), 0, HeightRes - 1);
            int idx = zi * HeightRes + xi;
            s = sMap[idx];
            return distMap[idx];
        }

        // ------------------------------------------------------------------ road mesh

        static Vector3 Tangent(int i)
        {
            int n = road.Length;
            Vector3 t = road[(i + 1) % n] - road[(i - 1 + n) % n];
            t.y = 0f;
            return t.normalized;
        }

        static Vector3 RightOf(int i) => Vector3.Cross(Vector3.up, Tangent(i)).normalized;

        static void Quad(List<int> tris, int l0, int r0, int l1, int r1)
        {
            tris.Add(l0); tris.Add(l1); tris.Add(r1);
            tris.Add(l0); tris.Add(r1); tris.Add(r0);
        }

        static RoadPath BuildRoadObject()
        {
            int n = road.Length;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var asphalt = new List<int>();
            var gravel = new List<int>();
            Vector3 down = Vector3.up * 0.35f;
            for (int k = 0; k <= n; k++)
            {
                int i = k % n;
                Vector3 p = road[i];
                Vector3 r = RightOf(i);
                float v = k * spacing / 8f;
                verts.Add(p - r * ShoulderHalf - down); uvs.Add(new Vector2(0f, v * 2f));
                verts.Add(p - r * RoadHalf); uvs.Add(new Vector2(0.4f, v * 2f));
                verts.Add(p - r * RoadHalf); uvs.Add(new Vector2(0f, v));
                verts.Add(p + r * RoadHalf); uvs.Add(new Vector2(1f, v));
                verts.Add(p + r * RoadHalf); uvs.Add(new Vector2(0f, v * 2f));
                verts.Add(p + r * ShoulderHalf - down); uvs.Add(new Vector2(0.4f, v * 2f));
                if (k == n) break;
                int b0 = k * 6, b1 = (k + 1) * 6;
                Quad(gravel, b0 + 0, b0 + 1, b1 + 0, b1 + 1);
                Quad(asphalt, b0 + 2, b0 + 3, b1 + 2, b1 + 3);
                Quad(gravel, b0 + 4, b0 + 5, b1 + 4, b1 + 5);
            }
            var mesh = new Mesh { name = "RoadMesh", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(asphalt, 0);
            mesh.SetTriangles(gravel, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{Gen}/RoadMesh.asset");

            var asphaltMat = Lit("Asphalt", Color.white, Tex("Asphalt026C", "Color"), Tex("Asphalt026C", "NormalGL"), 0.25f);
            var gravelMat = Lit("Gravel", Color.white, Tex("Gravel022", "Color"), Tex("Gravel022", "NormalGL"), 0.1f);

            var go = new GameObject("Road");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { asphaltMat, gravelMat };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<GroundSurface>().isRoad = true;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);

            var path = go.AddComponent<RoadPath>();
            path.points = road;
            path.spacing = spacing;
            path.roadWidth = RoadHalf * 2f;
            path.laneWidth = LaneWidth;
            path.suburbZone = SuburbZone;
            path.cityZone = CityZone;

            BuildMarkings(go.transform);
            return path;
        }

        static void BuildMarkings(Transform parent)
        {
            int n = road.Length;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            Vector3 lift = Vector3.up * 0.03f;
            void Strip(int i, float lateral, float width)
            {
                int j = (i + 1) % n;
                Vector3 ri = RightOf(i), rj = RightOf(j);
                int b = verts.Count;
                verts.Add(road[i] + ri * (lateral - width * 0.5f) + lift);
                verts.Add(road[i] + ri * (lateral + width * 0.5f) + lift);
                verts.Add(road[j] + rj * (lateral - width * 0.5f) + lift);
                verts.Add(road[j] + rj * (lateral + width * 0.5f) + lift);
                Quad(tris, b, b + 1, b + 2, b + 3);
            }
            for (int i = 0; i < n; i++)
            {
                float s = i * spacing;
                Strip(i, -(RoadHalf - 0.25f), 0.15f);
                Strip(i, RoadHalf - 0.25f, 0.15f);
                bool solid = Curvature(i) > 0.0055f;
                if (solid || (s % 12f) < 4f) Strip(i, 0f, 0.14f);
            }
            var mesh = new Mesh { name = "RoadMarkings", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{Gen}/RoadMarkings.asset");
            var go = new GameObject("Markings");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Lit("RoadMarking", new Color(0.95f, 0.95f, 0.92f), null, null, 0.3f);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>Heading change per metre around point i (1/radius).</summary>
        static float Curvature(int i)
        {
            int n = road.Length;
            int w = Mathf.Max(1, Mathf.RoundToInt(20f / spacing));
            Vector3 a = Tangent((i - w + n) % n), b = Tangent((i + w) % n);
            return Vector3.Angle(a, b) * Mathf.Deg2Rad / (2f * w * spacing);
        }

        // ------------------------------------------------------------------ placement helpers

        static void RoadFrame(float s, out Vector3 p, out Vector3 t, out Vector3 r)
        {
            int n = road.Length;
            float f = Mathf.Repeat(s, n * spacing) / spacing;
            int i = Mathf.FloorToInt(f) % n;
            p = Vector3.Lerp(road[i], road[(i + 1) % n], f - Mathf.Floor(f));
            t = Tangent(i);
            r = RightOf(i);
        }

        static float YawOf(Vector3 dir) => Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        /// <summary>Bounds of a prefab at the origin; for cars also whether it faces -Z.</summary>
        static Bounds PrefabBounds(GameObject prefab, bool orientCar, out bool flip)
        {
            if (boundsCache.TryGetValue(prefab, out Bounds cached)) { flip = flipCache[prefab]; return cached; }
            var holder = new GameObject("tmp");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder.transform);
            Bounds b = RendererBounds(holder);
            flip = false;
            if (orientCar)
            {
                Transform front = null;
                foreach (var t in inst.GetComponentsInChildren<Transform>())
                    if (t.name.ToLower().Contains("front")) { front = t; break; }
                bool longX = b.size.x > b.size.z;
                if (front != null && !longX && front.position.z < b.center.z)
                {
                    flip = true;
                    inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * inst.transform.localRotation;
                    b = RendererBounds(holder);
                }
            }
            Object.DestroyImmediate(holder);
            boundsCache[prefab] = b;
            flipCache[prefab] = flip;
            return b;
        }

        /// <summary>
        /// Instantiates a model scaled to a real-world size (relative object sizes matter,
        /// see task 1) inside a holder object standing on the ground.
        /// </summary>
        static GameObject Place(GameObject prefab, Vector3 ground, float yaw, float size, Fit fit, Transform parent, Col col, bool isCar = false, bool isStatic = true)
        {
            if (prefab == null) return null;
            Bounds b = PrefabBounds(prefab, isCar, out bool flip);
            float measured = fit == Fit.Height ? b.size.y : Mathf.Max(b.size.x, b.size.z);
            float scale = size / Mathf.Max(0.001f, measured);

            var holder = new GameObject(prefab.name);
            holder.transform.SetParent(parent, false);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder.transform);
            if (flip) inst.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * inst.transform.localRotation;
            holder.transform.localScale = Vector3.one * scale;
            holder.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            holder.transform.position = ground - Vector3.up * (b.min.y * scale);

            if (col == Col.Box)
            {
                var bc = holder.AddComponent<BoxCollider>();
                bc.center = b.center;
                bc.size = b.size;
            }
            else if (col == Col.Trunk)
            {
                var cc = holder.AddComponent<CapsuleCollider>();
                cc.direction = 1;
                cc.radius = Mathf.Max(0.25f / scale, 0.09f * Mathf.Min(b.size.x, b.size.z));
                cc.height = b.size.y * 0.6f;
                cc.center = new Vector3(b.center.x, b.min.y + cc.height * 0.5f, b.center.z);
            }
            if (isStatic)
                foreach (var t in holder.GetComponentsInChildren<Transform>())
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            return holder;
        }

        /// <summary>Ground position at road distance s and lateral offset; lowest of the footprint corners.</summary>
        static Vector3 SidePoint(float s, float lateral, float footprint = 0f)
        {
            RoadFrame(s, out Vector3 p, out Vector3 t, out Vector3 r);
            Vector3 q = p + r * lateral;
            float y = GroundY(q);
            if (footprint > 0f)
            {
                float h = footprint * 0.5f;
                y = Mathf.Min(y, GroundY(q + t * h + r * h), GroundY(q - t * h + r * h), GroundY(q + t * h - r * h), GroundY(q - t * h - r * h));
                y -= 0.2f;
            }
            q.y = y;
            return q;
        }

        // ------------------------------------------------------------------ environment

        static readonly string[] CarNames = { "sedan", "suv", "taxi", "police", "van", "hatchback-sports", "sedan-sports", "suv-luxury", "delivery", "truck", "ambulance", "garbage-truck", "firetruck", "truck-flat", "delivery-flat" };

        static float CarLength(string name)
        {
            switch (name)
            {
                case "van": return 5.0f;
                case "delivery": case "delivery-flat": return 5.6f;
                case "ambulance": return 5.9f;
                case "truck": case "truck-flat": return 7.2f;
                case "garbage-truck": return 7.8f;
                case "firetruck": return 8.4f;
                case "hatchback-sports": return 4.1f;
                case "suv-luxury": return 4.9f;
                default: return 4.5f;
            }
        }

        static GameObject[] PassengerCars() => Models("KenneyCarKit", "sedan", "suv", "taxi", "hatchback-sports", "sedan-sports", "suv-luxury", "van", "police");

        static void ParkedCar(Transform parent, float s, int side)
        {
            var models = PassengerCars();
            var m = Pick(models);
            if (m == null) return;
            RoadFrame(s, out _, out Vector3 t, out _);
            Vector3 pos = SidePoint(s, side * 7.0f);
            float yaw = YawOf(side > 0 ? t : -t) + Rand(-4f, 4f);
            var go = Place(m, pos, yaw, CarLength(m.name), Fit.MaxXZ, parent, Col.Box, true);
            if (go) go.name = "Parked_" + m.name;
        }

        static void StreetLight(Transform parent, GameObject model, float s, int side, float lateral)
        {
            RoadFrame(s, out _, out _, out Vector3 r);
            // the lamp arm of the Kenney model points to -Z -> make +Z point away from the road
            Place(model, SidePoint(s, side * lateral), YawOf(r * side), 7.5f, Fit.Height, parent, Col.Trunk);
        }

        static void BuildSuburb(Transform env)
        {
            var parent = new GameObject("Suburb").transform;
            parent.SetParent(env, false);
            var houses = Models("KenneyCitySuburban", "building-type-a", "building-type-b", "building-type-c", "building-type-d", "building-type-e",
                "building-type-f", "building-type-g", "building-type-h", "building-type-i", "building-type-j", "building-type-k", "building-type-l",
                "building-type-m", "building-type-n", "building-type-o", "building-type-p", "building-type-q", "building-type-r", "building-type-s",
                "building-type-t", "building-type-u");
            var trees = Models("KenneyCitySuburban", "tree-large", "tree-small");
            var lamp = Model("KenneyCityRoads", "light-curved");
            var planter = Model("KenneyCitySuburban", "planter");
            if (houses.Length == 0) return;

            for (int side = -1; side <= 1; side += 2)
            {
                float s = SuburbZone.x + Rand(0f, 10f);
                while (s < SuburbZone.y)
                {
                    float foot = Rand(11f, 14f);
                    float lat = side * (22f + Rand(0f, 4f));
                    RoadFrame(s, out _, out _, out Vector3 r);
                    Place(Pick(houses), SidePoint(s, lat, foot), YawOf(-r * side), foot, Fit.MaxXZ, parent, Col.Box);
                    if (rng.NextDouble() < 0.7 && trees.Length > 0)
                        Place(Pick(trees), SidePoint(s + foot * 0.5f + 3f, side * Rand(13f, 16f)), Rand(0f, 360f), Rand(5f, 8f), Fit.Height, parent, Col.Trunk);
                    if (rng.NextDouble() < 0.3 && planter)
                        Place(planter, SidePoint(s + 2f, side * 11f), YawOf(r), 1.2f, Fit.MaxXZ, parent, Col.Box);
                    s += foot + Rand(8f, 14f);
                }
            }
            for (float s = SuburbZone.x; s < SuburbZone.y; s += 40f)
                StreetLight(parent, lamp, s, ((int)(s / 40f) % 2 == 0) ? 1 : -1, 6.8f);
            for (float s = SuburbZone.x + 20f; s < SuburbZone.y; s += Rand(25f, 45f))
                if (rng.NextDouble() < 0.6) ParkedCar(parent, s, rng.NextDouble() < 0.7 ? 1 : -1);
        }

        static void BuildCity(Transform env)
        {
            var parent = new GameObject("City").transform;
            parent.SetParent(env, false);
            var buildings = Models("KenneyCityCommercial", "building-a", "building-b", "building-c", "building-d", "building-e", "building-f",
                "building-g", "building-h", "building-i", "building-j", "building-k", "building-l", "building-m", "building-n");
            var towers = Models("KenneyCityCommercial", "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-c", "building-skyscraper-d", "building-skyscraper-e");
            var low = Models("KenneyCityCommercial", "low-detail-building-a", "low-detail-building-b", "low-detail-building-c", "low-detail-building-d",
                "low-detail-building-e", "low-detail-building-f", "low-detail-building-g", "low-detail-building-h", "low-detail-building-wide-a", "low-detail-building-wide-b");
            var lamp = Model("KenneyCityRoads", "light-square");
            var dumpster = Model("KenneyCityRoads", "dumpster");
            var trafficLight = Model("KenneyCityRoads", "traffic-light");
            if (buildings.Length == 0) return;

            for (int side = -1; side <= 1; side += 2)
            {
                float s = CityZone.x;
                while (s < CityZone.y)
                {
                    float foot = Rand(15f, 20f);
                    RoadFrame(s, out _, out _, out Vector3 r);
                    Place(Pick(buildings), SidePoint(s, side * (24f + foot * 0.3f), foot), YawOf(-r * side), foot, Fit.MaxXZ, parent, Col.Box);
                    if (rng.NextDouble() < 0.35 && towers.Length > 0)
                        Place(Pick(towers), SidePoint(s, side * Rand(52f, 60f), 20f), YawOf(-r * side), Rand(45f, 75f), Fit.Height, parent, Col.Box);
                    else if (low.Length > 0)
                        Place(Pick(low), SidePoint(s, side * Rand(50f, 58f), 18f), YawOf(-r * side), Rand(16f, 22f), Fit.MaxXZ, parent, Col.Box);
                    if (rng.NextDouble() < 0.25 && dumpster)
                        Place(dumpster, SidePoint(s + foot * 0.5f + 1.5f, side * 12f), YawOf(r), 2.0f, Fit.MaxXZ, parent, Col.Box);
                    s += foot + Rand(3f, 7f);
                }
            }
            for (float s = CityZone.x; s < CityZone.y; s += 30f)
            {
                StreetLight(parent, lamp, s, 1, 6.8f);
                StreetLight(parent, lamp, s + 15f, -1, 6.8f);
            }
            if (trafficLight)
            {
                float sl = Mathf.Lerp(CityZone.x, CityZone.y, 0.45f);
                RoadFrame(sl, out _, out Vector3 t, out _);
                Place(trafficLight, SidePoint(sl, 6.5f), YawOf(-t), 4.5f, Fit.Height, parent, Col.Trunk);
                Place(trafficLight, SidePoint(sl + 10f, -6.5f), YawOf(t), 4.5f, Fit.Height, parent, Col.Trunk);
            }
            for (float s = CityZone.x + 10f; s < CityZone.y; s += Rand(20f, 35f))
                if (rng.NextDouble() < 0.7) ParkedCar(parent, s, rng.NextDouble() < 0.5 ? 1 : -1);
        }

        static void Sign(Transform parent, GameObject model, float s, int side, float height = 2.8f)
        {
            if (model == null) return;
            RoadFrame(s, out _, out Vector3 t, out _);
            // sign faces the traffic that drives in the "side" lane direction
            Place(model, SidePoint(s, side * 6.6f), YawOf(side > 0 ? -t : t), height, Fit.Height, parent, Col.Trunk);
        }

        static void BuildRoadside(Transform env)
        {
            var parent = new GameObject("Roadside").transform;
            parent.SetParent(env, false);
            var pole = Model("KenneyCityRoads", "electricity-pole");
            var warn = Model("KenneyCityRoads", "road-sign-warning");
            var street = Model("KenneyCityRoads", "road-sign-street");
            var stop = Model("KenneyCityRoads", "road-sign-stop");
            float L = road.Length * spacing;

            // town entry / exit signs
            foreach (var z in new[] { SuburbZone, CityZone })
            {
                Sign(parent, street, z.x - 30f, 1);
                Sign(parent, street, z.y + 30f, -1);
            }
            Sign(parent, stop, Mathf.Lerp(CityZone.x, CityZone.y, 0.45f) - 10f, 1);

            // curve warnings
            float lastWarn = -1000f;
            int n = road.Length;
            for (int i = 0; i < n; i++)
            {
                float s = i * spacing;
                if (s - lastWarn < 250f || IsTown(s)) continue;
                if (Curvature(i) > 0.006f)
                {
                    Sign(parent, warn, s - 70f, 1);
                    Sign(parent, warn, s + 70f, -1);
                    lastWarn = s;
                }
            }

            // electricity poles along the rural road
            for (float s = 0f; s < L; s += 55f)
                if (!IsTown(s)) Place(pole, SidePoint(s, -13f), YawOf(RoadDir(s)), 9f, Fit.Height, parent, Col.Trunk);
        }

        static Vector3 RoadDir(float s) { RoadFrame(s, out _, out Vector3 t, out _); return t; }
        static Vector3 RoadRight(float s) { RoadFrame(s, out _, out _, out Vector3 r); return r; }

        static void BuildNature(Transform env)
        {
            var parent = new GameObject("Nature").transform;
            parent.SetParent(env, false);
            var trees = Models("KenneyNatureKit", "tree_default", "tree_oak", "tree_pineTallA", "tree_pineTallB", "tree_pineRoundA", "tree_pineRoundC",
                "tree_detailed", "tree_fat", "tree_simple", "tree_tall", "tree_cone", "tree_plateau", "tree_default_dark", "tree_oak_dark",
                "tree_detailed_dark", "tree_tall_dark", "tree_default_fall", "tree_oak_fall");
            var rocks = Models("KenneyNatureKit", "rock_largeA", "rock_largeB", "rock_largeC", "rock_tallA", "rock_tallB", "rock_smallA", "rock_smallC");
            var bushes = Models("KenneyNatureKit", "plant_bush", "plant_bushLarge", "plant_bushDetailed");
            var stumps = Models("KenneyNatureKit", "stump_round");
            float lim = TerrainSize * 0.5f - 40f;
            int placedTrees = 0;

            int maxTrees = Mathf.RoundToInt(3200f * Area);
            int attempts = maxTrees * 3;
            for (int i = 0; i < attempts && placedTrees < maxTrees; i++)
            {
                if (i % 500 == 0) Progress($"Drvece {placedTrees}", 0.55f + 0.25f * i / (float)attempts);
                var p = new Vector3(Rand(-lim, lim), 0f, Rand(-lim, lim));
                float d = DistToRoad(p, out float s);
                if (d < 17f) continue;
                if (IsTown(s) && d < 95f) continue;
                float forest = Mathf.PerlinNoise(p.x / 260f + 11f, p.z / 260f + 4f);
                if (forest < 0.48f && rng.NextDouble() > 0.12) continue;
                Vector2 uv = new Vector2((p.x + TerrainSize * 0.5f) / TerrainSize, (p.z + TerrainSize * 0.5f) / TerrainSize);
                if (terrain.terrainData.GetSteepness(uv.x, uv.y) > 33f) continue;
                p.y = GroundY(p) - 0.15f;
                Place(Pick(trees), p, Rand(0f, 360f), Rand(6f, 14f), Fit.Height, parent, Col.Trunk);
                placedTrees++;
            }
            for (int i = 0; i < 700f * Area; i++)
            {
                var p = new Vector3(Rand(-lim, lim), 0f, Rand(-lim, lim));
                float d = DistToRoad(p, out float s);
                if (d < 9f || (IsTown(s) && d < 70f)) continue;
                p.y = GroundY(p);
                Place(Pick(bushes), p, Rand(0f, 360f), Rand(0.8f, 1.8f), Fit.Height, parent, Col.None);
            }
            for (int i = 0; i < 260f * Area; i++)
            {
                var p = new Vector3(Rand(-lim, lim), 0f, Rand(-lim, lim));
                float d = DistToRoad(p, out float s);
                if (d < 14f || (IsTown(s) && d < 90f)) continue;
                p.y = GroundY(p) - 0.3f;
                Place(Pick(rocks), p, Rand(0f, 360f), Rand(1.2f, 5f), Fit.MaxXZ, parent, Col.Box);
            }
            for (int i = 0; i < 80f * Area; i++)
            {
                var p = new Vector3(Rand(-lim, lim), 0f, Rand(-lim, lim));
                if (DistToRoad(p, out _) < 12f) continue;
                p.y = GroundY(p);
                Place(Pick(stumps), p, Rand(0f, 360f), 0.7f, Fit.MaxXZ, parent, Col.Box);
            }
            Debug.Log($"[DrivingSim] Trees placed: {placedTrees}");
        }

        // ------------------------------------------------------------------ player car

        static Transform FindChild(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (string.Equals(t.name, name, System.StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        static Bounds BoundsOf(Transform t)
        {
            var r = t.GetComponent<Renderer>();
            return r != null ? r.bounds : new Bounds(t.position, Vector3.zero);
        }

        static GameObject BuildPlayer(RoadPath path)
        {
            var root = new GameObject("PlayerCar");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarModelPath);
            if (prefab == null)
            {
                Debug.LogError("[DrivingSim] " + CarModelPath + " not found - using a box as the car.");
                prefab = null;
            }

            GameObject visual;
            if (prefab != null) visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(visual.GetComponent<Collider>());
                visual.transform.SetParent(root.transform, false);
                visual.transform.localScale = new Vector3(1.8f, 1.4f, 4.5f);
            }
            visual.name = "Visual";
            foreach (var c in visual.GetComponentsInChildren<Camera>(true)) c.enabled = false;
            foreach (var l in visual.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            Transform vt = visual.transform;
            Transform body = FindChild(vt, "Body");
            Transform steering = FindChild(vt, "Steering_wheel");
            Transform glass = FindChild(vt, "Glass");
            Bounds bodyB = body != null ? BoundsOf(body) : RendererBounds(visual);

            // 1) rotate so that the front of the model points to +Z
            bool longX = bodyB.size.x >= bodyB.size.z;
            float frontSign = 1f;
            if (steering != null)
            {
                Vector3 d = steering.position - bodyB.center;
                frontSign = Mathf.Sign(longX ? d.x : d.z);
            }
            else
            {
                foreach (var t in vt.GetComponentsInChildren<Transform>())
                    if (t.name.ToLower().Contains("front"))
                    {
                        Vector3 d = t.position - bodyB.center;
                        frontSign = Mathf.Sign(longX ? d.x : d.z);
                        break;
                    }
            }
            Vector3 modelFwd = longX ? new Vector3(frontSign, 0f, 0f) : new Vector3(0f, 0f, frontSign);
            float angle = Mathf.Atan2(modelFwd.x, modelFwd.z) * Mathf.Rad2Deg;
            vt.rotation = Quaternion.Euler(0f, -angle, 0f) * vt.rotation;

            // 2) scale to a real car length (4.5 m)
            bodyB = body != null ? BoundsOf(body) : RendererBounds(visual);
            float scale = 4.5f / Mathf.Max(0.01f, bodyB.size.z);
            vt.localScale *= scale;

            // 3) centre it and put the wheels on the ground (y = 0)
            bodyB = body != null ? BoundsOf(body) : RendererBounds(visual);
            var wheels = new List<Transform>();
            foreach (var t in vt.GetComponentsInChildren<Transform>())
                if (t.name.ToLower().StartsWith("wheel") && t.GetComponent<Renderer>() != null) wheels.Add(t);
            float minY = bodyB.min.y;
            foreach (var w in wheels) minY = Mathf.Min(minY, BoundsOf(w).min.y);
            vt.position += new Vector3(-bodyB.center.x, -minY, -bodyB.center.z);
            bodyB = body != null ? BoundsOf(body) : RendererBounds(visual);
            Bounds all = RendererBounds(visual);
            Debug.Log($"[DrivingSim] Player car: model scale {scale:0.000}, size {all.size}, front was {(longX ? "X" : "Z")}{(frontSign > 0 ? "+" : "-")}");

            // wheels
            var front = new List<Transform>();
            var rear = new List<Transform>();
            float wheelRadius = 0.34f, frontZ = 0f, rearZ = 0f, trackW = 1.6f;
            if (wheels.Count > 0)
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                foreach (var w in wheels)
                {
                    Bounds wb = BoundsOf(w);
                    wheelRadius = wb.size.y * 0.5f;
                    if (wb.center.z > 0f) { front.Add(w); frontZ += wb.center.z; } else { rear.Add(w); rearZ += wb.center.z; }
                    minX = Mathf.Min(minX, wb.center.x);
                    maxX = Mathf.Max(maxX, wb.center.x);
                }
                if (front.Count > 0) frontZ /= front.Count;
                if (rear.Count > 0) rearZ /= rear.Count;
                trackW = Mathf.Max(1f, maxX - minX);
            }
            float wheelBase = front.Count > 0 && rear.Count > 0 ? Mathf.Max(1.5f, frontZ - rearZ) : 2.7f;

            // signals and lights
            var leftSig = new List<Renderer>();
            var rightSig = new List<Renderer>();
            var headR = new List<Renderer>();
            var tailR = new List<Renderer>();
            foreach (var r in visual.GetComponentsInChildren<Renderer>())
            {
                string nm = r.name.ToLower();
                if (nm.StartsWith("signal")) (r.bounds.center.x < 0f ? leftSig : rightSig).Add(r);
                else if (nm.StartsWith("light")) (r.bounds.center.z > 0f ? headR : tailR).Add(r);
            }
            var spots = new List<Light>();
            foreach (var hr in headR)
            {
                var lgo = new GameObject("HeadlightSpot");
                lgo.transform.SetParent(root.transform, false);
                lgo.transform.position = hr.bounds.center + Vector3.forward * 0.2f;
                lgo.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 80f;
                l.spotAngle = 75f;
                l.innerSpotAngle = 35f;
                l.intensity = 6f;
                l.color = new Color(1f, 0.96f, 0.85f);
                l.shadows = LightShadows.None;
                l.enabled = false;
            }
            foreach (var l in root.GetComponentsInChildren<Light>(true)) if (l.name == "HeadlightSpot") spots.Add(l);
            if (headR.Count == 0)
            {
                // no light meshes in the model: two spots at the front corners
                for (int k = -1; k <= 1; k += 2)
                {
                    var lgo = new GameObject("HeadlightSpot");
                    lgo.transform.SetParent(root.transform, false);
                    lgo.transform.localPosition = new Vector3(k * all.size.x * 0.35f, all.size.y * 0.4f, all.max.z);
                    lgo.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
                    var l = lgo.AddComponent<Light>();
                    l.type = LightType.Spot; l.range = 80f; l.spotAngle = 75f; l.intensity = 6f; l.enabled = false;
                    spots.Add(l);
                }
            }

            // physics: kinematic body + trigger (collisions are handled by CarController)
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = all.center + Vector3.up * 0.15f;
            box.size = new Vector3(all.size.x * 0.95f, Mathf.Max(0.5f, all.size.y - 0.3f), all.size.z * 0.97f);

            var ctrl = root.AddComponent<CarController>();
            ctrl.road = path;
            ctrl.wheelBase = wheelBase;
            ctrl.track = trackW;
            ctrl.gearbox.wheelRadius = Mathf.Clamp(wheelRadius, 0.25f, 0.45f);

            var vis = root.AddComponent<CarVisuals>();
            vis.car = ctrl;
            vis.frontWheels = front.ToArray();
            vis.rearWheels = rear.ToArray();
            vis.wheelRadius = wheelRadius;
            vis.leftSignals = leftSig.ToArray();
            vis.rightSignals = rightSig.ToArray();
            vis.headLightRenderers = headR.ToArray();
            vis.tailLightRenderers = tailR.ToArray();
            vis.headLights = spots.ToArray();
            vis.signalOnMaterial = Emissive("SignalOn", new Color(1f, 0.6f, 0.1f), new Color(1f, 0.55f, 0.05f) * 4f);
            vis.headLightOnMaterial = Emissive("HeadlightOn", new Color(1f, 1f, 0.9f), new Color(1f, 0.95f, 0.8f) * 3f);
            vis.tailLightOnMaterial = Emissive("TaillightOn", new Color(0.9f, 0.05f, 0.05f), new Color(1f, 0.05f, 0.02f) * 3f);

            // start position: right lane, 60 m along the road
            RoadFrame(60f, out Vector3 p, out Vector3 tan, out Vector3 right);
            root.transform.SetPositionAndRotation(p + right * LaneWidth * 0.5f, Quaternion.Euler(0f, YawOf(tan), 0f));

            Debug.Log($"[DrivingSim] wheels front {front.Count} rear {rear.Count}, wheelbase {wheelBase:0.00} m, track {trackW:0.00} m, " +
                      $"signals L{leftSig.Count}/R{rightSig.Count}, lights head {headR.Count} tail {tailR.Count}");
            return root;
        }

        // ------------------------------------------------------------------ camera, light, HUD

        static void BuildManagers(GameObject player)
        {
            var camGO = GameObject.FindWithTag("MainCamera");
            if (camGO == null) { camGO = new GameObject("Main Camera"); camGO.tag = "MainCamera"; camGO.AddComponent<Camera>(); camGO.AddComponent<AudioListener>(); }
            var cam = camGO.GetComponent<Camera>();
            cam.farClipPlane = 1500f;
            var rig = camGO.AddComponent<CameraRig>();
            rig.target = player.transform;
            camGO.transform.position = player.transform.position - player.transform.forward * 8f + Vector3.up * 3f;
            camGO.transform.LookAt(player.transform.position + Vector3.up);

            var sunGO = GameObject.Find("Directional Light");
            Light sun = sunGO != null ? sunGO.GetComponent<Light>() : null;
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
                sun.intensity = 1.25f;
                sun.shadows = LightShadows.Soft;
            }

            // light distance haze
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0015f;
            RenderSettings.fogColor = new Color(0.72f, 0.78f, 0.84f);

            var hud = new GameObject("HUD").AddComponent<HUD>();
            hud.car = player.GetComponent<CarController>();
        }

        static void AddSceneToBuild(string path)
        {
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(path, true) };
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path != path) list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
