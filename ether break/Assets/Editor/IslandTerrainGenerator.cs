using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// ether break > terrain 씬에 1km x 1km 섬 터레인을 절차적으로 생성한다.
// 배치모드: Unity.exe -batchmode -projectPath "..." -executeMethod IslandTerrainGenerator.Generate
public static class IslandTerrainGenerator
{
    const string ScenePath    = "Assets/Scenes/terrain.unity";
    const string AssetDir     = "Assets/Terrain";
    const string DataPath     = AssetDir + "/IslandTerrainData.asset";
    const string MatPath      = AssetDir + "/IslandTerrainMat.mat";
    const string OceanMatPath = AssetDir + "/OceanMat.mat";
    const string TerrainName  = "Island Terrain";
    const string OceanName    = "Ocean";

    const float SizeMeters  = 1000f;   // 1km x 1km
    const float MaxHeight   = 140f;    // 해발 최대 높이(m)
    const float WaterLevel  = 2.5f;
    const int   HeightRes   = 1025;    // 약 1m 간격
    const int   AlphaRes    = 1024;
    const int   Seed        = 20261210;

    // 항구 부지 (섬 남쪽): 완만하게 바다로 이어지는 경사지
    const float HarborCenterX  = 0.02f;
    const float HarborCenterZ  = -0.78f;
    const float HarborHalfWidth = 0.22f;
    const float HarborHalfDepth = 0.34f;
    const float HarborZIn      = -0.58f;  // 육지 쪽 경사 시작
    const float HarborZOut     = -1.00f;  // 바다 쪽 경사 끝
    const float HarborPlateau  = 7f;      // 부지 높이 (해발 m)
    const float HarborSeabed   = -2f;     // 외곽 수심 (m)

    const string PreviewPath = "C:/Users/Dolce/AppData/Local/Temp/opencode/island_preview.png";

    // 나무/바위 (Terrain tree 오브젝트)
    const string VegDir          = AssetDir + "/Vegetation";
    const string TreeMeshPath    = VegDir + "/TreeMesh.asset";
    const string RockMeshPath    = VegDir + "/RockMesh.asset";
    const string TreeTrunkMatPath= VegDir + "/TreeTrunk.mat";
    const string TreeLeafMatPath = VegDir + "/TreeLeaf.mat";
    const string RockMatPath     = VegDir + "/Rock.mat";
    const string TreePrefabPath  = VegDir + "/Tree.prefab";
    const string RockPrefabPath  = VegDir + "/Rock.prefab";
    const string PalmMeshPath    = VegDir + "/PalmMesh.asset";
    const string PalmPrefabPath  = VegDir + "/Palm.prefab";

    static readonly string[] LayerNames = { "Sand", "Grass" };
    static readonly float[]  LayerTiles = { 9f, 15f };
    static readonly Color[]  LayerBase  = {
        new Color(0.80f, 0.74f, 0.56f),
        new Color(0.30f, 0.47f, 0.20f)
    };

    [MenuItem("Tools/Island Terrain/Generate 1km Island")]
    public static void GenerateFromMenu() => GenerateInternal(false);

    public static void Generate() => GenerateInternal(true);

    static void GenerateInternal(bool exitWhenDone)
    {
        int exitCode = 1;
        try
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // 재실행 대비: 이전에 생성한 오브젝트/에셋 정리
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == TerrainName || root.name == OceanName)
                    UnityEngine.Object.DestroyImmediate(root);
            }
            DeleteIfExists(DataPath);
            DeleteIfExists(MatPath);
            DeleteIfExists(OceanMatPath);
            for (int i = 0; i < LayerNames.Length; i++)
            {
                DeleteIfExists(LayerAssetPath(i));
                DeleteIfExists(LayerTexturePath(i));
            }
            // 이전 버전의 바위 레이어 정리
            DeleteIfExists(AssetDir + "/Rock.terrainlayer");
            DeleteIfExists(AssetDir + "/Tex_Rock.png");
            // 이전 나무/바위 오브젝트 정리
            if (AssetDatabase.IsValidFolder(VegDir)) AssetDatabase.DeleteAsset(VegDir);

            EnsureFolder(AssetDir);
            EnsureFolder(VegDir);

            // 1) 높이맵 생성
            float[,] heights = BuildHeightmap();

            // 2) 지형 레이어(모래/풀) 텍스처 + TerrainLayer 생성
            TerrainLayer[] layers = BuildTerrainLayers();

            // 2.5) 나무/야자/바위 프리팹 생성
            GameObject treePrefab = BuildTreePrefab();
            GameObject rockPrefab = BuildRockPrefab();
            GameObject palmPrefab = BuildPalmPrefab();

            // 3) TerrainData 구성
            var data = new TerrainData
            {
                heightmapResolution = HeightRes,
                alphamapResolution = AlphaRes,
                baseMapResolution = 1024,
                size = new Vector3(SizeMeters, MaxHeight, SizeMeters)
            };
            // 에셋을 먼저 만든 뒤 높이/레이어/알파맵을 기록해야 알파맵이 직렬화에 포함된다.
            // (생성 전에 SetAlphamaps를 호출하면 메모리상 값은 맞지만 저장 시 유실됨)
            AssetDatabase.CreateAsset(data, DataPath);

            data.SetHeights(0, 0, heights);
            data.terrainLayers = layers;
            data.SetAlphamaps(0, 0, BuildAlphamaps(heights, layers.Length));

            // 3.5) 나무 + 바위 + 야자를 Terrain tree 인스턴스로 배치
            data.treePrototypes = new[]
            {
                new TreePrototype { prefab = treePrefab, bendFactor = 0.15f },
                new TreePrototype { prefab = rockPrefab, bendFactor = 0f },
                new TreePrototype { prefab = palmPrefab, bendFactor = 0.25f }
            };
            var trees = BuildTreeInstances(heights);
            var rocks = BuildRockInstances(heights);
            var palms = BuildPalmInstances(heights);
            var all = new TreeInstance[trees.Length + rocks.Length + palms.Length];
            Array.Copy(trees, 0, all, 0, trees.Length);
            Array.Copy(rocks, 0, all, trees.Length, rocks.Length);
            Array.Copy(palms, 0, all, trees.Length + rocks.Length, palms.Length);
            data.treeInstances = all;

            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(DataPath, ImportAssetOptions.ForceUpdate);

            var savedData = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            int ac = savedData.alphamapResolution;
            var chk = savedData.GetAlphamaps(ac / 2, ac / 2, 1, 1);
            Debug.Log($"[Island] saved alpha check: center=[{chk[0, 0, 0]:F2},{chk[0, 0, 1]:F2}]");
            Debug.Log($"[Island] vegetation: trees={trees.Length}, rocks={rocks.Length}, palms={palms.Length}, total={savedData.treeInstanceCount}");
            data = savedData;

            // 4) URP용 터레인 머티리얼
            Shader terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (terrainShader == null) terrainShader = Shader.Find("Terrain/Lit");
            if (terrainShader == null) throw new Exception("URP Terrain/Lit 셰이더를 찾을 수 없습니다.");
            var terrainMat = new Material(terrainShader) { name = "IslandTerrainMat" };
            AssetDatabase.CreateAsset(terrainMat, MatPath);

            // 5) 터레인 오브젝트 (1km 중앙이 월드 원점이 되도록 배치)
            var terrainGo = new GameObject(TerrainName);
            terrainGo.transform.position = new Vector3(-SizeMeters * 0.5f, 0f, -SizeMeters * 0.5f);
            var terrain = terrainGo.AddComponent<Terrain>();
            terrain.terrainData = data;
            terrain.materialTemplate = terrainMat;
            terrain.heightmapPixelError = 2f;
            terrain.basemapDistance = 1500f;
            terrain.drawInstanced = true;
            terrain.shadowCastingMode = ShadowCastingMode.On;
            terrain.treeDistance = 1200f;
            terrain.treeBillboardDistance = 400f;
            terrain.treeCrossFadeLength = 25f;
            terrain.treeMaximumFullLODCount = 400;
            terrain.detailObjectDistance = 120f;
            terrain.detailObjectDensity = 1f;
            if (!terrainGo.TryGetComponent(out TerrainCollider collider))
                collider = terrainGo.AddComponent<TerrainCollider>();
            collider.terrainData = data;

            // 6) 바다(플레인) - 섬 주변을 물로 채움
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var oceanMat = new Material(lit) { name = "OceanMat" };
            oceanMat.SetColor("_BaseColor", new Color(0.07f, 0.26f, 0.42f, 1f));
            oceanMat.SetFloat("_Smoothness", 0.92f);
            oceanMat.SetFloat("_Metallic", 0.05f);
            AssetDatabase.CreateAsset(oceanMat, OceanMatPath);

            GameObject ocean = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ocean.name = OceanName;
            ocean.transform.position = new Vector3(0f, WaterLevel, 0f);
            ocean.transform.localScale = new Vector3(170f, 1f, 170f); // 1700m x 1700m
            UnityEngine.Object.DestroyImmediate(ocean.GetComponent<Collider>());
            ocean.GetComponent<MeshRenderer>().sharedMaterial = oceanMat;

            // 7) 카메라/라이트를 섬이 잘 보이도록 조정
            var camGo = GameObject.Find("Main Camera");
            if (camGo != null)
            {
                var cam = camGo.GetComponent<Camera>();
                camGo.transform.position = new Vector3(0f, 520f, -830f);
                camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, 20f, 0f) - camGo.transform.position);
                cam.fieldOfView = 45f;
                cam.nearClipPlane = 0.5f;
                cam.farClipPlane = 3000f;
            }
            var lightGo = GameObject.Find("Directional Light");
            if (lightGo != null && lightGo.TryGetComponent(out Light sun))
            {
                lightGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
                sun.intensity = 1.2f;
                sun.shadows = LightShadows.Soft;
            }

            // 8) 저장
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            AssetDatabase.Refresh();

            // 9) 결과 통계
            int land = 0, total = heights.GetLength(0) * heights.GetLength(1);
            float min = 1f, max = 0f;
            double sum = 0;
            foreach (float h in heights)
            {
                if (h < min) min = h;
                if (h > max) max = h;
                sum += h;
                if (h * MaxHeight > WaterLevel) land++;
            }
            Debug.Log($"[Island] scene saved: {saved}");
            Debug.Log($"[Island] size: {SizeMeters}m x {SizeMeters}m, maxHeight: {MaxHeight}m, water: {WaterLevel}m");
            Debug.Log($"[Island] heights min={min * MaxHeight:F1}m max={max * MaxHeight:F1}m avg={sum / total * MaxHeight:F1}m");
            Debug.Log($"[Island] land area: {100.0 * land / total:F1}% ({land} / {total} texels)");
            Debug.Log($"[Island] layers: {string.Join(", ", LayerNames)}, heightmap {HeightRes}, alphamap {AlphaRes}");
            Debug.Log($"[Island] saved vegetation: tree instances={data.treeInstanceCount}, prototypes={data.treePrototypes.Length}");

            // 10) 확인용 미리보기 렌더 (실패해도 생성 결과에는 영향 없음)
            try
            {
                RenderPreview(PreviewPath);
                Debug.Log($"[Island] preview: {PreviewPath}");
            }
            catch (Exception pe)
            {
                Debug.LogWarning($"[Island] preview render skipped: {pe.Message}");
            }

            exitCode = (saved && land > 0) ? 0 : 1;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
        finally
        {
            Debug.Log($"[Island] DONE exit={exitCode}");
            if (exitWhenDone) EditorApplication.Exit(exitCode);
        }
    }

    // ---------------------------------------------------------------- heightmap

    static float[,] BuildHeightmap()
    {
        var rnd = new System.Random(Seed);
        float O() => (float)rnd.NextDouble() * 800f;
        float oA = O(), oB = O(), oC = O(), oD = O(), oE = O(), oF = O(), oG = O(), oH = O();

        var heights = new float[HeightRes, HeightRes];
        for (int y = 0; y < HeightRes; y++)
        {
            float v = y / (HeightRes - 1f);
            for (int x = 0; x < HeightRes; x++)
            {
                float u = x / (HeightRes - 1f);
                float dx = u * 2f - 1f;
                float dz = v * 2f - 1f;
                // 완전한 원형이 되지 않도록 가로로 길쭉하게 (회전 포함)
                float rx = dx * 1.16f + dz * 0.14f;
                float rz = dz * 0.86f - dx * 0.07f;
                float d = Mathf.Sqrt(rx * rx + rz * rz);

                // 각도에 따라 해안선 반경을 크게 흔들어 큰 만/곶을 만든다.
                // (원을 따라 샘플링하므로 이음새 없이 자연스럽게 이어짐)
                float ang = Mathf.Atan2(rz, rx);
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                float coastR = 0.66f
                    + (Fbm(ca * 2.2f + oA, sa * 2.2f + oB, 3) - 0.5f) * 0.22f
                    + (Fbm(ca * 4.8f + oC, sa * 4.8f + oD, 2) - 0.5f) * 0.08f
                    + Mathf.Sin(ang * 3f + oC * 0.02f) * 0.035f
                    + Mathf.Sin(ang * 5f + oD * 0.02f) * 0.022f
                    + Mathf.Sin(ang * 11f + oA * 0.02f) * 0.012f;

                // 중간 주파수 워프로 작은 곶과 만을 더한다.
                float warp = (Fbm(u * 5.5f + oE, v * 5.5f + oF, 3) - 0.5f) * 0.07f
                           + (Fbm(u * 9.0f + oG, v * 9.0f + oH, 3) - 0.5f) * 0.045f
                           + (Fbm(u * 22f + oA, v * 22f + oB, 2) - 0.5f) * 0.020f;

                // 섬 마스크: 해안선을 날카롭게 만들어 암벽 해안 느낌
                float edge = d - (coastR + warp);
                float mask = 1f - SmoothStep(-0.03f, 0.05f, edge);
                mask *= 1f - SmoothStep(0.98f, 1.10f, d); // 맵 경계 쪽은 항상 바다

                // 기복
                float elevation = Fbm(u * 3.1f + oC, v * 3.1f + oD, 5);
                float detail    = Fbm(u * 9.0f + oE, v * 9.0f + oF, 4);
                float ridge     = Ridged(u * 2.2f + oG, v * 2.2f + oH, 4);
                float center    = Mathf.Clamp01(1f - d / 0.66f);
                float mountain  = Mathf.Pow(center, 1.5f) * ridge * 0.65f;

                float h = mask * (0.10f + 0.50f * elevation + 0.10f * detail + mountain);

                // 남쪽 항구 부지: 완만한 경사로 수면까지 이어지게 블렌딩
                float hx = (dx - HarborCenterX) / HarborHalfWidth;
                float hz = (dz - HarborCenterZ) / HarborHalfDepth;
                float harborMask = (1f - SmoothStep(0.55f, 1f, Mathf.Abs(hx)))
                                 * (1f - SmoothStep(0.55f, 1f, Mathf.Abs(hz)));
                if (harborMask > 0.001f)
                {
                    // 해안선이 일직선이 되지 않도록 z를 다중 스케일로 흔든다
                    float shoreWiggle = (Fbm(dx * 3.1f + oA, dz * 1.7f + oB, 3) - 0.5f) * 0.075f;
                    float t = Mathf.InverseLerp(HarborZIn, HarborZOut, dz + shoreWiggle);
                    float target = Mathf.Lerp(HarborPlateau, HarborSeabed, SmoothStep(0f, 1f, t)) / MaxHeight;

                    // 경사면에 자연스러운 요철 (큰 굴곡 + 잔 굴곡, 수중은 약하게)
                    float bumps = (Fbm(dx * 4.5f + oC, dz * 4.5f + oD, 3) - 0.5f) * 0.018f
                                + (Fbm(dx * 12f + oE, dz * 12f + oF, 2) - 0.5f) * 0.008f;
                    target += bumps * Mathf.Lerp(1f, 0.5f, SmoothStep(0.55f, 0.95f, t));

                    h = Mathf.Lerp(h, target, harborMask);
                }

                // 해안 근처 작은 부속 섬/암초
                h = Mathf.Max(h, Islet(dx, dz, 0.84f, 0.72f, 0.042f, 0.085f, oE, oF));
                h = Mathf.Max(h, Islet(dx, dz, -0.86f, 0.38f, 0.026f, 0.060f, oG, oH));
                h = Mathf.Max(h, Islet(dx, dz, 0.55f, -0.74f, 0.020f, 0.050f, oC, oD));
                h = Mathf.Max(h, Islet(dx, dz, -0.50f, -0.78f, 0.016f, 0.042f, oE, oG));

                heights[y, x] = Mathf.Clamp01(h);
            }
        }

        // 가벼운 스무딩(스파이크 제거)
        Smooth(heights, 2);
        return heights;
    }

    // 해안 근처의 작은 부속 섬/암초 (중심 좌표는 -1..1 정규화 공간)
    static float Islet(float dx, float dz, float cx, float cz, float radius, float peak, float sx, float sy)
    {
        float ix = dx - cx, iz = dz - cz;
        float d = Mathf.Sqrt(ix * ix + iz * iz);
        float n = Fbm(dx * 6.5f + sx, dz * 6.5f + sy, 3) - 0.5f;
        float edge = d + n * radius * 1.2f;
        return (1f - SmoothStep(radius * 0.45f, radius, edge)) * peak;
    }

    static void Smooth(float[,] h, int passes)
    {
        int res = h.GetLength(0);
        var tmp = new float[res, res];
        for (int p = 0; p < passes; p++)
        {
            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    float sum = 0f; int n = 0;
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        int yy = y + oy; if (yy < 0 || yy >= res) continue;
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int xx = x + ox; if (xx < 0 || xx >= res) continue;
                            sum += h[yy, xx]; n++;
                        }
                    }
                    tmp[y, x] = sum / n;
                }
            }
            Array.Copy(tmp, h, tmp.Length);
        }
    }

    static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    static float Fbm(float x, float y, int octaves)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * Mathf.PerlinNoise(x, y);
            norm += amp;
            x = x * 2.03f + 17.7f;
            y = y * 2.01f + 9.3f;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    static float Ridged(float x, float y, int octaves)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            float n = 1f - Mathf.Abs(Mathf.PerlinNoise(x, y) * 2f - 1f);
            sum += amp * n * n;
            norm += amp;
            x = x * 2.07f + 5.1f;
            y = y * 1.97f + 13.9f;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    // ---------------------------------------------------------------- splatmap

    static float[,,] BuildAlphamaps(float[,] heights, int layerCount)
    {
        int res = heights.GetLength(0);
        var alpha = new float[AlphaRes, AlphaRes, layerCount];
        float cell = SizeMeters / (res - 1);

        for (int ay = 0; ay < AlphaRes; ay++)
        {
            float v = ay / (AlphaRes - 1f);
            int hy = Mathf.Clamp(Mathf.RoundToInt(v * (res - 1)), 0, res - 1);
            for (int ax = 0; ax < AlphaRes; ax++)
            {
                float u = ax / (AlphaRes - 1f);
                int hx = Mathf.Clamp(Mathf.RoundToInt(u * (res - 1)), 0, res - 1);

                float h = heights[hy, hx];
                float worldH = h * MaxHeight;

                float n1 = SeamlessNoise(u * 4f, v * 4f, 1f, Seed + 11) - 0.5f;
                float n3 = SeamlessNoise(u * 17f, v * 17f, 1f, Seed + 37) - 0.5f;

                // 모래/풀 경계가 일직선이 되지 않도록 높이를 다중 스케일로 흔든다
                float shoreWobble = n1 * 2.6f + n3 * 1.0f;
                float sand  = 1f - SmoothStep(4f, 10f, worldH + shoreWobble);
                sand = Mathf.Clamp01(sand + n1 * 0.18f);
                float grass = 1f - sand;

                alpha[ay, ax, 0] = sand;
                alpha[ay, ax, 1] = grass;
            }
        }
        return alpha;
    }

    // ---------------------------------------------------------------- layers

    static TerrainLayer[] BuildTerrainLayers()
    {
        var layers = new TerrainLayer[LayerNames.Length];
        for (int i = 0; i < LayerNames.Length; i++)
        {
            Texture2D tex = BuildLayerTexture(i);
            string texPath = LayerTexturePath(i);
            File.WriteAllBytes(AbsolutePath(texPath), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();

            var layer = new TerrainLayer
            {
                diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath),
                tileSize = new Vector2(LayerTiles[i], LayerTiles[i]),
                metallic = 0f,
                smoothness = 0.04f
            };
            AssetDatabase.CreateAsset(layer, LayerAssetPath(i));
            layers[i] = layer;
        }
        return layers;
    }

    static Texture2D BuildLayerTexture(int index)
    {
        const int s = 256;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, true, false);
        var px = new Color32[s * s];
        Color baseColor = LayerBase[index];
        int seed = Seed + index * 101;

        for (int y = 0; y < s; y++)
        {
            float v = y / (float)s;
            for (int x = 0; x < s; x++)
            {
                float u = x / (float)s;
                float n = SeamlessNoise(u, v, 6f, seed);
                float fine = SeamlessNoise(u, v, 24f, seed + 7);

                Color c = baseColor;
                if (index == 0) // 모래: 밝은 톤 + 알갱이
                {
                    c = Color.Lerp(baseColor * 0.92f, baseColor * 1.12f, n);
                    c *= 0.94f + fine * 0.12f;
                }
                else if (index == 1) // 풀: 두 가지 녹색 + 얼룩
                {
                    Color dark = new Color(0.20f, 0.36f, 0.14f);
                    c = Color.Lerp(dark, baseColor * 1.25f, n * 0.75f + fine * 0.25f);
                    if (SeamlessNoise(u, v, 12f, seed + 31) < 0.32f) c *= 0.85f;
                }
                else // 바위: 회색 + 균열
                {
                    float ridge = 1f - Mathf.Abs(SeamlessNoise(u, v, 10f, seed + 5) * 2f - 1f);
                    c = Color.Lerp(baseColor * 0.7f, baseColor * 1.15f, ridge);
                    c *= 0.9f + fine * 0.18f;
                    if (SeamlessNoise(u, v, 18f, seed + 41) < 0.22f) c *= 0.6f; // crack
                }
                c.a = 1f;
                px[y * s + x] = c;
            }
        }
        tex.SetPixels32(px);
        tex.Apply(true, false);
        return tex;
    }

    // 확인용 미리보기 렌더 (씬을 변경하지 않음)
    static void RenderPreview(string absolutePath)
    {
        var cam = Camera.main;
        if (cam == null) throw new Exception("Main Camera를 찾을 수 없습니다.");

        const int width = 1600, height = 900;
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "IslandPreviewRT" };
        rt.Create();

        var request = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest
        {
            destination = rt
        };
        if (!RenderPipeline.SupportsRenderRequest(cam, request))
            throw new Exception("URP RenderRequest를 지원하지 않습니다.");
        RenderPipeline.SubmitRenderRequest(cam, request);

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        RenderTexture.active = previous;

        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath));
        File.WriteAllBytes(absolutePath, tex.EncodeToPNG());

        UnityEngine.Object.DestroyImmediate(tex);
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
    }

    // u,v를 [0,1]로 받아 타일링되는 Perlin 노이즈
    static float SeamlessNoise(float u, float v, float freq, int seed)
    {
        float x = u * freq, y = v * freq;
        // 시드 오프셋은 작게 유지해야 float 정밀도 손실로 단색이 되지 않는다.
        float sx = (seed % 257) * 3.17f + 1.3f;
        float sy = (seed % 191) * 5.71f + 2.9f;
        float n00 = Mathf.PerlinNoise(sx + x, sy + y);
        float n10 = Mathf.PerlinNoise(sx + x - freq, sy + y);
        float n01 = Mathf.PerlinNoise(sx + x, sy + y - freq);
        float n11 = Mathf.PerlinNoise(sx + x - freq, sy + y - freq);
        return (1 - u) * (1 - v) * n00 + u * (1 - v) * n10 + (1 - u) * v * n01 + u * v * n11;
    }

    // ---------------------------------------------------------------- vegetation

    static GameObject BuildTreePrefab()
    {
        Mesh mesh = BuildTreeMesh();
        AssetDatabase.CreateAsset(mesh, TreeMeshPath);

        Material trunkMat = MakeLitMaterial(TreeTrunkMatPath, new Color(0.25f, 0.17f, 0.10f), 0.12f);
        Material leafMat  = MakeLitMaterial(TreeLeafMatPath,  new Color(0.17f, 0.36f, 0.13f), 0.18f);

        var go = new GameObject("Tree");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { trunkMat, leafMat };
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, TreePrefabPath);
        UnityEngine.Object.DestroyImmediate(go);
        return prefab;
    }

    static GameObject BuildPalmPrefab()
    {
        Mesh mesh = BuildPalmMesh();
        AssetDatabase.CreateAsset(mesh, PalmMeshPath);

        Material trunkMat = AssetDatabase.LoadAssetAtPath<Material>(TreeTrunkMatPath);
        Material leafMat  = AssetDatabase.LoadAssetAtPath<Material>(TreeLeafMatPath);
        if (trunkMat == null) trunkMat = MakeLitMaterial(TreeTrunkMatPath, new Color(0.25f, 0.17f, 0.10f), 0.12f);
        if (leafMat == null)  leafMat  = MakeLitMaterial(TreeLeafMatPath,  new Color(0.17f, 0.36f, 0.13f), 0.18f);

        var go = new GameObject("Palm");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { trunkMat, leafMat };
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, PalmPrefabPath);
        UnityEngine.Object.DestroyImmediate(go);
        return prefab;
    }

    static GameObject BuildRockPrefab()
    {
        Mesh mesh = BuildRockMesh();
        AssetDatabase.CreateAsset(mesh, RockMeshPath);
        Material rockMat = MakeLitMaterial(RockMatPath, new Color(0.44f, 0.44f, 0.45f), 0.22f);

        var go = new GameObject("Rock");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = rockMat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, RockPrefabPath);
        UnityEngine.Object.DestroyImmediate(go);
        return prefab;
    }

    static Material MakeLitMaterial(string path, Color color, float smoothness)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var mat = new Material(sh) { name = Path.GetFileNameWithoutExtension(path) };
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // 줄기(원기둥) + 잎(3개의 뭉치)로 구성된 저폴리 나무 메시
    static Mesh BuildTreeMesh()
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var trunkTris = new List<int>();
        var leafTris = new List<int>();

        // 줄기
        const int seg = 7;
        const float y0 = 0f, y1 = 3.6f, r0 = 0.30f, r1 = 0.14f;
        int tb = verts.Count;
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
            verts.Add(new Vector3(ca * r0, y0, sa * r0));
            uvs.Add(new Vector2(i / (float)seg, 0f));
            verts.Add(new Vector3(ca * r1, y1, sa * r1));
            uvs.Add(new Vector2(i / (float)seg, 1f));
        }
        for (int i = 0; i < seg; i++)
        {
            int a = tb + i * 2;
            trunkTris.Add(a);     trunkTris.Add(a + 2); trunkTris.Add(a + 1);
            trunkTris.Add(a + 1); trunkTris.Add(a + 2); trunkTris.Add(a + 3);
        }

        // 잎 뭉치
        AddBlob(verts, uvs, leafTris, new Vector3(0f, 4.7f, 0f), new Vector3(2.3f, 1.8f, 2.3f), 5, 8, 0.34f, 11);
        AddBlob(verts, uvs, leafTris, new Vector3(1.0f, 5.7f, 0.4f), new Vector3(1.5f, 1.3f, 1.5f), 4, 7, 0.34f, 23);
        AddBlob(verts, uvs, leafTris, new Vector3(-0.9f, 5.9f, -0.5f), new Vector3(1.4f, 1.2f, 1.4f), 4, 7, 0.34f, 37);

        var mesh = new Mesh { name = "TreeMesh" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(trunkTris, 0);
        mesh.SetTriangles(leafTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // 살짝 휜 줄기 + 8개의 잎으로 구성된 야자수 메시
    static Mesh BuildPalmMesh()
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var trunkTris = new List<int>();
        var leafTris = new List<int>();

        // 줄기 (위로 갈수록 가늘고 한쪽으로 휜다)
        const int segs = 7, sides = 6;
        const float height = 7.2f;
        int tb = verts.Count;
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            float cx = 0.85f * t * t;
            float cy = height * t;
            float r = Mathf.Lerp(0.26f, 0.12f, t);
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                verts.Add(new Vector3(cx + Mathf.Cos(a) * r, cy, Mathf.Sin(a) * r));
                uvs.Add(new Vector2(s / (float)sides, t));
            }
        }
        for (int i = 0; i < segs; i++)
        {
            for (int s = 0; s < sides; s++)
            {
                int a = tb + i * (sides + 1) + s;
                int b = a + 1;
                int c = a + (sides + 1);
                int d = c + 1;
                trunkTris.Add(a); trunkTris.Add(c); trunkTris.Add(b);
                trunkTris.Add(b); trunkTris.Add(c); trunkTris.Add(d);
            }
        }

        // 잎 (줄기 끝에서 사방으로 뻗어 처진다)
        var crown = new Vector3(0.85f, height, 0f);
        for (int f = 0; f < 8; f++)
        {
            float ang = f / 8f * Mathf.PI * 2f + 0.2f;
            var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            AddPalmFrond(verts, uvs, leafTris, crown, dir, 2.9f, 0.60f, f);
        }

        var mesh = new Mesh { name = "PalmMesh" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(trunkTris, 0);
        mesh.SetTriangles(leafTris, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static void AddPalmFrond(List<Vector3> verts, List<Vector2> uvs, List<int> tris,
                             Vector3 origin, Vector3 dir, float len, float width, int seed)
    {
        // 잎 양면이 보이도록 앞/뒤 정점을 따로 만든다.
        for (int side = 0; side < 2; side++)
        {
            int baseIdx = verts.Count;
            const int rows = 5;
            for (int r = 0; r <= rows; r++)
            {
                float t = r / (float)rows;
                float w = width * (1f - t * 0.85f) + 0.02f;
                float droop = 0.30f * Mathf.Sin(t * Mathf.PI) - 1.35f * t * t;
                Vector3 center = origin + dir * (len * t) + Vector3.up * droop;
                Vector3 sideVec = Vector3.Cross(Vector3.up, dir).normalized;
                // 잎 끝을 살짝 말아 올린다
                float curl = 0.12f * t;
                verts.Add(center - sideVec * w + Vector3.up * curl);
                uvs.Add(new Vector2(0f, t));
                verts.Add(center + sideVec * w + Vector3.up * curl);
                uvs.Add(new Vector2(1f, t));
            }
            for (int r = 0; r < rows; r++)
            {
                int i0 = baseIdx + r * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i2 + 1;
                if (side == 0)
                {
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
                else
                {
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }
        }
    }

    // 바닥이 평평한 저폴리 바위 메시
    static Mesh BuildRockMesh()
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        AddBlob(verts, uvs, tris, Vector3.zero, new Vector3(1.0f, 0.62f, 0.85f), 5, 8, 0.45f, 91);

        // 아랫부분을 잘라 지면에 안정적으로 놓이게 한다
        float minY = float.MaxValue;
        foreach (var v in verts) minY = Mathf.Min(minY, v.y);
        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 v = verts[i];
            v.y = Mathf.Max(v.y - minY, 0f);
            verts[i] = v;
        }

        var mesh = new Mesh { name = "RockMesh" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static void AddBlob(List<Vector3> verts, List<Vector2> uvs, List<int> tris,
                        Vector3 center, Vector3 radii, int rings, int segs, float jitter, int seed)
    {
        int baseIdx = verts.Count;
        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.PI * r / rings;
            float sy = Mathf.Cos(phi);
            float sr = Mathf.Sin(phi);
            for (int s = 0; s <= segs; s++)
            {
                float th = Mathf.PI * 2f * s / segs;
                var dir = new Vector3(sr * Mathf.Cos(th), sy, sr * Mathf.Sin(th));
                float j = 1f + (Hash01(dir, seed) - 0.5f) * jitter;
                verts.Add(center + Vector3.Scale(dir * j, radii));
                uvs.Add(new Vector2(s / (float)segs, 1f - r / (float)rings));
            }
        }
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segs; s++)
            {
                int i0 = baseIdx + r * (segs + 1) + s;
                int i1 = i0 + 1;
                int i2 = i0 + (segs + 1);
                int i3 = i2 + 1;
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                tris.Add(i1); tris.Add(i3); tris.Add(i2);
            }
        }
    }

    static float Hash01(Vector3 dir, int seed)
    {
        float n = Mathf.Sin(dir.x * 127.1f + dir.y * 311.7f + dir.z * 74.7f + seed * 0.371f) * 43758.5453f;
        return n - Mathf.Floor(n);
    }

    static TreeInstance[] BuildRockInstances(float[,] heights)
    {
        var rnd = new System.Random(Seed + 4242);
        var list = new List<TreeInstance>();

        const int grid = 512; // 약 2m 간격
        for (int gy = 0; gy < grid; gy++)
        {
            for (int gx = 0; gx < grid; gx++)
            {
                float u = (gx + 0.5f) / grid;
                float v = (gy + 0.5f) / grid;
                float hWorld = SampleHeight(heights, u, v) * MaxHeight;
                if (hWorld < WaterLevel + 0.5f) continue;

                float dx = u * 2f - 1f, dz = v * 2f - 1f;
                if (InHarbor(dx, dz, 0.06f, 0.04f)) continue;

                float slope = SlopeAt(heights, u, v);
                float cluster = Fbm(u * 7f + 5.2f, v * 7f + 9.1f, 3);
                float shore = Mathf.Clamp01(1f - Mathf.Abs(hWorld - 5.5f) / 9f);
                float steep = SmoothStep(0.35f, 0.9f, slope);

                float p = (cluster - 0.50f) * 0.48f + shore * 0.060f + steep * 0.12f;
                if (p <= 0f) continue;
                if (rnd.NextDouble() > p) continue;

                int count = 1 + rnd.Next(2);
                for (int i = 0; i < count; i++)
                {
                    float ru = Mathf.Clamp01(u + ((float)rnd.NextDouble() - 0.5f) / grid);
                    float rv = Mathf.Clamp01(v + ((float)rnd.NextDouble() - 0.5f) / grid);
                    bool big = rnd.NextDouble() < 0.10;
                    float w = big ? 1.0f + (float)rnd.NextDouble() * 0.9f
                                  : 0.42f + (float)rnd.NextDouble() * 0.55f;
                    list.Add(new TreeInstance
                    {
                        position = new Vector3(ru, SampleHeight(heights, ru, rv), rv),
                        widthScale = w,
                        heightScale = w * (0.62f + (float)rnd.NextDouble() * 0.5f),
                        rotation = (float)rnd.NextDouble() * Mathf.PI * 2f,
                        color = Color.Lerp(new Color(0.90f, 0.90f, 0.92f), Color.white, (float)rnd.NextDouble()),
                        lightmapColor = Color.white,
                        prototypeIndex = 1
                    });
                }
            }
        }
        return list.ToArray();
    }
    static TreeInstance[] BuildTreeInstances(float[,] heights)
    {
        var rnd = new System.Random(Seed + 777);
        var list = new List<TreeInstance>();

        const int grid = 300; // 약 3.3m 간격 (빽빽한 숲)
        for (int gy = 0; gy < grid; gy++)
        {
            for (int gx = 0; gx < grid; gx++)
            {
                float u = (gx + 0.15f + (float)rnd.NextDouble() * 0.7f) / grid;
                float v = (gy + 0.15f + (float)rnd.NextDouble() * 0.7f) / grid;
                float hWorld = SampleHeight(heights, u, v) * MaxHeight;
                if (hWorld < 7f || hWorld > 98f) continue;

                float dx = u * 2f - 1f, dz = v * 2f - 1f;
                if (InHarbor(dx, dz, 0.10f, 0.08f)) continue;

                float slope = SlopeAt(heights, u, v);
                if (slope > 0.68f) continue;

                // 모래/물가에는 나무를 심지 않는다 (스플랫과 같은 기준)
                float n1 = SeamlessNoise(u * 4f, v * 4f, 1f, Seed + 11) - 0.5f;
                float n3 = SeamlessNoise(u * 17f, v * 17f, 1f, Seed + 37) - 0.5f;
                float sand = Mathf.Clamp01(1f - SmoothStep(4f, 10f, hWorld + n1 * 2.6f + n3) + n1 * 0.18f);
                if (sand > 0.45f) continue;

                // 숲/빈터를 나누는 큰 스케일 마스크
                float grove = Fbm(u * 5.5f + 37.4f, v * 5.5f + 81.2f, 3);
                if (grove < 0.43f) continue;

                // 작은 공터(숲틈)를 드문드문 만든다
                float gap = Fbm(u * 13f + 3.3f, v * 13f + 7.7f, 2);
                if (gap < 0.36f) continue;

                // 고도가 높을수록 드물게
                float altFade = Mathf.InverseLerp(100f, 80f, hWorld);
                if (rnd.NextDouble() > altFade * 0.96f) continue;

                float ws = 0.75f + (float)rnd.NextDouble() * 0.55f;
                float hs = 0.80f + (float)rnd.NextDouble() * 0.65f;
                if (rnd.NextDouble() < 0.07f) { ws *= 1.25f; hs *= 1.30f; } // 큰 나무
                var t = new TreeInstance
                {
                    position = new Vector3(u, SampleHeight(heights, u, v), v),
                    widthScale = ws,
                    heightScale = hs,
                    rotation = (float)rnd.NextDouble() * Mathf.PI * 2f,
                    color = Color.Lerp(new Color(0.82f, 0.92f, 0.80f), new Color(1f, 1f, 0.90f), (float)rnd.NextDouble()),
                    lightmapColor = Color.white,
                    prototypeIndex = 0
                };
                list.Add(t);
            }
        }
        return list.ToArray();
    }

    static TreeInstance[] BuildPalmInstances(float[,] heights)
    {
        var rnd = new System.Random(Seed + 9090);
        var list = new List<TreeInstance>();

        const int grid = 360; // 약 2.8m 간격
        for (int gy = 0; gy < grid; gy++)
        {
            for (int gx = 0; gx < grid; gx++)
            {
                float u = (gx + 0.2f + (float)rnd.NextDouble() * 0.6f) / grid;
                float v = (gy + 0.2f + (float)rnd.NextDouble() * 0.6f) / grid;
                float hWorld = SampleHeight(heights, u, v) * MaxHeight;
                if (hWorld < 2.6f || hWorld > 11f) continue;

                float dx = u * 2f - 1f, dz = v * 2f - 1f;
                if (InHarbor(dx, dz, 0.10f, 0.08f)) continue;

                float slope = SlopeAt(heights, u, v);
                if (slope > 1.60f) continue;

                float n1 = SeamlessNoise(u * 4f, v * 4f, 1f, Seed + 11) - 0.5f;
                float n3 = SeamlessNoise(u * 17f, v * 17f, 1f, Seed + 37) - 0.5f;
                float sand = Mathf.Clamp01(1f - SmoothStep(4f, 10f, hWorld + n1 * 2.6f + n3) + n1 * 0.18f);
                if (sand < 0.12f) continue;

                // 군락 단위로 모여 자라게
                float cluster = Fbm(u * 8.0f + 12.7f, v * 8.0f + 4.1f, 2);
                if (cluster < 0.44f) continue;
                if (rnd.NextDouble() > 0.5f) continue;

                float ws = 0.75f + (float)rnd.NextDouble() * 0.40f;
                float hs = 0.80f + (float)rnd.NextDouble() * 0.50f;
                list.Add(new TreeInstance
                {
                    position = new Vector3(u, SampleHeight(heights, u, v), v),
                    widthScale = ws,
                    heightScale = hs,
                    rotation = (float)rnd.NextDouble() * Mathf.PI * 2f,
                    color = Color.Lerp(new Color(0.88f, 0.95f, 0.82f), Color.white, (float)rnd.NextDouble()),
                    lightmapColor = Color.white,
                    prototypeIndex = 2
                });
            }
        }
        return list.ToArray();
    }

    static float SampleHeight(float[,] heights, float u, float v)
    {
        int res = heights.GetLength(0);
        float fx = Mathf.Clamp01(u) * (res - 1);
        float fy = Mathf.Clamp01(v) * (res - 1);
        int x0 = (int)fx, y0 = (int)fy;
        int x1 = Mathf.Min(x0 + 1, res - 1), y1 = Mathf.Min(y0 + 1, res - 1);
        float tx = fx - x0, ty = fy - y0;
        float a = Mathf.Lerp(heights[y0, x0], heights[y0, x1], tx);
        float b = Mathf.Lerp(heights[y1, x0], heights[y1, x1], tx);
        return Mathf.Lerp(a, b, ty);
    }

    static float SlopeAt(float[,] heights, float u, float v)
    {
        int res = heights.GetLength(0);
        int x = Mathf.Clamp(Mathf.RoundToInt(u * (res - 1)), 1, res - 2);
        int y = Mathf.Clamp(Mathf.RoundToInt(v * (res - 1)), 1, res - 2);
        float cell = SizeMeters / (res - 1);
        float dhx = (heights[y, x + 1] - heights[y, x - 1]) * MaxHeight / (2f * cell);
        float dhz = (heights[y + 1, x] - heights[y - 1, x]) * MaxHeight / (2f * cell);
        return Mathf.Sqrt(dhx * dhx + dhz * dhz);
    }

    static bool InHarbor(float dx, float dz, float padW, float padD)
    {
        return Mathf.Abs(dx - HarborCenterX) < HarborHalfWidth + padW
            && dz < HarborZIn + padD
            && dz > HarborZOut - padD;
    }

    // ---------------------------------------------------------------- utils

    static string LayerAssetPath(int i) => $"{AssetDir}/{LayerNames[i]}.terrainlayer";
    static string LayerTexturePath(int i) => $"{AssetDir}/Tex_{LayerNames[i]}.png";

    static string AbsolutePath(string assetPath) =>
        Path.Combine(Directory.GetCurrentDirectory(), assetPath.Replace('/', Path.DirectorySeparatorChar));

    static void DeleteIfExists(string path)
    {
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
            AssetDatabase.DeleteAsset(path);
    }

    static void EnsureFolder(string path)
    {
        Directory.CreateDirectory(path);
        AssetDatabase.Refresh();
    }
}
