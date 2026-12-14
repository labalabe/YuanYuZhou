using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Procedural forest with rolling hills, detailed trees and a shared terrain-height
/// function. All trees share a handful of meshes/materials with GPU instancing, so a
/// 60x60m forest stays under ~10 draw calls on Snapdragon XR2.
/// </summary>
public static class ForestBuilder
{
    public const float HalfSize = 30f;
    public static readonly List<Vector3> TreePositions = new List<Vector3>();
    // Blocking rocks: (x, z, y, blockingRadius). Only rocks big enough to matter.
    public static readonly List<Vector4> RockObstacles = new List<Vector4>();

    static Material _bark, _broadLeaf, _broadLeafAlt, _coniferLeaf, _bushMat, _rockMat;
    static Material _grassLow, _grassMid, _hillTop, _distantHill;
    static Mesh _trunkMesh, _broadCrownMesh, _coniferCrownMesh, _blobMesh, _rockMesh, _hillMesh;

    // 树模型（Resources/Tree/hero_tree_single.obj，高度已归一化到 1.0）
    static GameObject _treePrefab;
    static Material[] _treeMats;

    // 面片植被的实例矩阵：树按「正面/侧面」两批，草按 16 张贴图分桶
    static readonly List<Matrix4x4> _treeFront = new List<Matrix4x4>();
    static readonly List<Matrix4x4> _treeSide = new List<Matrix4x4>();
    static List<Matrix4x4>[] _grassInst;

    public static void Build()
    {
        TreePositions.Clear();
        RockObstacles.Clear();

        Foliage.Load();
        _treeFront.Clear();
        _treeSide.Clear();
        _grassInst = new List<Matrix4x4>[Mathf.Max(1, Foliage.GrassCount)];
        for (int i = 0; i < _grassInst.Length; i++) _grassInst[i] = new List<Matrix4x4>();

        SetupEnvironment();
        CreateSharedAssets();
        BuildGround();
        BuildGroundCover();
        BuildTrees();
        BuildBushesAndRocks();
        BuildDistantHills();
        FlushFoliage();
    }

    // ---------------------------------------------------------------- terrain
    // Flat in the middle (no VR motion sickness while fighting), rolling hills outside.
    static float Hill(float x, float z, float cx, float cz, float sigma, float amp)
    {
        float dx = x - cx, dz = z - cz;
        return amp * Mathf.Exp(-(dx * dx + dz * dz) / (2f * sigma * sigma));
    }

    public static float TerrainHeight(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((r - 9f) / 16f));
        float h = 0f;
        h += Hill(x, z, -20f, -18f, 9f, 3.4f);
        h += Hill(x, z, 21f, -14f, 10f, 4.2f);
        h += Hill(x, z, -22f, 19f, 9f, 3.1f);
        h += Hill(x, z, 18f, 21f, 11f, 3.8f);
        h += Hill(x, z, 0f, -27f, 10f, 2.6f);
        h += 0.30f * (Mathf.Sin(x * 0.28f) * Mathf.Cos(z * 0.31f) + 1f);
        return h * blend;
    }

    static void SetupEnvironment()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.013f;
        RenderSettings.fogColor = new Color(0.56f, 0.68f, 0.62f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.36f, 0.32f);

        var lightGo = new GameObject("Sun Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.95f, 0.84f);
        light.intensity = 0.95f;
        light.shadows = LightShadows.None;
        lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
    }

    // ---------------------------------------------------------------- meshes
    static Material Mat(Color color)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = color;
        m.enableInstancing = true;
        return m;
    }

    static Mesh FinishMesh(string name, List<Vector3> v, List<int> t)
    {
        var mesh = new Mesh { name = name };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// Low-poly UV sphere, radius 1, centred at origin.
    static Mesh Sphere(int lon, int lat)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int j = 0; j <= lat; j++)
        {
            float phi = j / (float)lat * Mathf.PI;
            float sy = Mathf.Cos(phi), r = Mathf.Sin(phi);
            for (int i = 0; i <= lon; i++)
            {
                float a = i / (float)lon * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * r, sy, Mathf.Sin(a) * r));
            }
        }
        int row = lon + 1;
        for (int j = 0; j < lat; j++)
            for (int i = 0; i < lon; i++)
            {
                int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
                t.Add(a); t.Add(b); t.Add(c);
                t.Add(b); t.Add(d); t.Add(c);
            }
        return FinishMesh("LowPolySphere", v, t);
    }

    /// Tapered cylinder from y=0 to y=h (bottom radius r0, top radius r1).
    static Mesh Taper(float r0, float r1, float h, int seg)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            v.Add(new Vector3(Mathf.Cos(a) * r0, 0f, Mathf.Sin(a) * r0));
        }
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            v.Add(new Vector3(Mathf.Cos(a) * r1, h, Mathf.Sin(a) * r1));
        }
        int botC = v.Count; v.Add(Vector3.zero);
        int topC = v.Count; v.Add(new Vector3(0f, h, 0f));
        for (int i = 0; i < seg; i++)
        {
            int n = (i + 1) % seg;
            t.Add(i); t.Add(seg + i); t.Add(n);
            t.Add(n); t.Add(seg + i); t.Add(seg + n);
            t.Add(botC); t.Add(i); t.Add(n);
            t.Add(topC); t.Add(seg + n); t.Add(seg + i);
        }
        return FinishMesh("Taper", v, t);
    }

    /// Cone from y=0 to y=1, radius 1 at the base.
    static Mesh Cone(int seg)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        v.Add(new Vector3(0f, 1f, 0f));
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            v.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
        }
        int botC = v.Count; v.Add(new Vector3(0f, 0f, 0f));
        for (int i = 0; i < seg; i++)
        {
            int n = (i + 1) % seg;
            t.Add(0); t.Add(1 + n); t.Add(1 + i);
            t.Add(botC); t.Add(1 + i); t.Add(1 + n);
        }
        return FinishMesh("Cone", v, t);
    }

    static Mesh Combine(string name, Mesh mesh, Matrix4x4[] xforms)
    {
        var ci = new CombineInstance[xforms.Length];
        for (int i = 0; i < xforms.Length; i++)
        {
            ci[i].mesh = mesh;
            ci[i].transform = xforms[i];
        }
        var m = new Mesh { name = name };
        m.CombineMeshes(ci, true, true);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static void CreateSharedAssets()
    {
        // 树模型：优先用"投影烘焙过 UV"的版本，直接贴设定图；
        // 退而求其次用按高度分成 3 段材质的版本；都没有则回退面片卡片。
        _treePrefab = Resources.Load<GameObject>("Tree/hero_tree_uv");
        bool textured = _treePrefab != null;

        if (_treePrefab == null)
            _treePrefab = Resources.Load<GameObject>("Tree/hero_tree_single");

        if (_treePrefab != null)
        {
            var mf = _treePrefab.GetComponentInChildren<MeshFilter>();
            int subs = (mf != null && mf.sharedMesh != null) ? mf.sharedMesh.subMeshCount : 1;
            _treeMats = new Material[subs];

            var atlas = Resources.Load<Texture2D>("Tree/tree_atlas");
            if (textured && atlas != null)
            {
                // 顶点 UV 是投影烘焙写进 OBJ 的，直接整张图集采样
                var tex = new Material(Shader.Find("Standard"));
                tex.mainTexture = atlas;
                tex.SetFloat("_Glossiness", 0.05f);
                tex.enableInstancing = true;
                for (int i = 0; i < subs; i++) _treeMats[i] = tex;
            }
            else
            {
                var cols = new[]
                {
                    new Color(0.19f, 0.15f, 0.11f),   // 根部：深褐
                    new Color(0.30f, 0.34f, 0.17f),   // 主干：苔绿
                    new Color(0.44f, 0.38f, 0.27f),   // 枝条：枯褐
                };
                for (int i = 0; i < subs; i++)
                    _treeMats[i] = Mat(cols[Mathf.Min(i, cols.Length - 1)]);
            }
        }
        else
        {
            Debug.LogWarning("[ForestBuilder] 缺少树模型，树回退为面片卡片。");
        }

        _bark = Mat(new Color(0.32f, 0.23f, 0.16f));
        _broadLeaf = Mat(new Color(0.20f, 0.44f, 0.22f));
        _broadLeafAlt = Mat(new Color(0.27f, 0.51f, 0.25f));
        _coniferLeaf = Mat(new Color(0.11f, 0.31f, 0.19f));
        _bushMat = Mat(new Color(0.24f, 0.42f, 0.21f));
        _rockMat = Mat(new Color(0.46f, 0.47f, 0.44f));
        if (Foliage.Ground != null)
        {
            // 地表换成可平铺的草地贴图；三层用不同色调区分低地/坡地/山顶
            _grassLow = GroundMat(0.92f, 16f);
            _grassMid = GroundMat(1.00f, 14f);
            _hillTop = GroundMat(0.80f, 10f);
        }
        else
        {
            _grassLow = Mat(new Color(0.30f, 0.44f, 0.26f));
            _grassMid = Mat(new Color(0.24f, 0.38f, 0.22f));
            _hillTop = Mat(new Color(0.36f, 0.42f, 0.28f));
        }
        _distantHill = Mat(new Color(0.30f, 0.42f, 0.36f));

        // Trunk: slightly tapered stem plus three forked branches.
        var trunkForms = new List<Matrix4x4>
        {
            Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1f, 1f, 1f))
        };
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f + 0.4f;
            trunkForms.Add(Matrix4x4.TRS(
                new Vector3(Mathf.Cos(a) * 0.08f, 1.15f + i * 0.28f, Mathf.Sin(a) * 0.08f),
                Quaternion.Euler(Mathf.Cos(a) * 32f, 0f, -Mathf.Sin(a) * 32f),
                new Vector3(0.42f, 0.62f, 0.42f)));
        }
        _trunkMesh = Combine("TreeTrunk", Taper(0.20f, 0.11f, 2.3f, 8), trunkForms.ToArray());

        // Broadleaf crown: 9 overlapping blobs, organically offset and scaled.
        var sphereMesh = Sphere(9, 6);
        var blobForms = new Matrix4x4[9];
        blobForms[0] = Matrix4x4.TRS(new Vector3(0f, 2.55f, 0f), Quaternion.identity, new Vector3(1.15f, 0.95f, 1.15f));
        for (int i = 1; i < 9; i++)
        {
            float a = i * Mathf.PI * 2f / 8f + 0.35f;
            float rad = 0.62f + (i % 3) * 0.16f;
            blobForms[i] = Matrix4x4.TRS(
                new Vector3(Mathf.Cos(a) * rad, 2.25f + (i % 3) * 0.36f, Mathf.Sin(a) * rad),
                Quaternion.Euler(0f, a * 30f, 0f),
                new Vector3(0.80f + (i % 2) * 0.16f, 0.72f, 0.80f + (i % 2) * 0.16f));
        }
        _broadCrownMesh = Combine("BroadleafCrown", sphereMesh, blobForms);

        // Conifer crown: 5 staggered cone layers, narrower towards the top.
        var coneMesh = Cone(9);
        var coneForms = new Matrix4x4[5];
        for (int i = 0; i < 5; i++)
        {
            float s = 1.35f - i * 0.22f;
            coneForms[i] = Matrix4x4.TRS(
                new Vector3(Mathf.Sin(i * 1.7f) * 0.07f, 1.15f + i * 0.72f, Mathf.Cos(i * 1.9f) * 0.07f),
                Quaternion.Euler(0f, i * 27f, 0f),
                new Vector3(s, 1.55f - i * 0.10f, s));
        }
        _coniferCrownMesh = Combine("ConiferCrown", coneMesh, coneForms);

        _blobMesh = sphereMesh;

        // Rock: three irregular offset blobs merged into one chunky mesh with real volume.
        var rockForms = new Matrix4x4[3];
        rockForms[0] = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1f, 0.78f, 1f));
        rockForms[1] = Matrix4x4.TRS(new Vector3(0.55f, 0.10f, 0.30f),
            Quaternion.Euler(12f, 40f, -10f), new Vector3(0.62f, 0.52f, 0.62f));
        rockForms[2] = Matrix4x4.TRS(new Vector3(-0.42f, -0.06f, 0.48f),
            Quaternion.Euler(-14f, 70f, 12f), new Vector3(0.52f, 0.60f, 0.52f));
        _rockMesh = Combine("Rock", Sphere(7, 5), rockForms);
        _hillMesh = Sphere(10, 6);
    }

    // ---------------------------------------------------------------- ground
    static void BuildGround()
    {
        const int N = 64;
        float step = HalfSize * 2f / N;
        var verts = new List<Vector3>((N + 1) * (N + 1));
        var uvs = new List<Vector2>((N + 1) * (N + 1));
        for (int j = 0; j <= N; j++)
            for (int i = 0; i <= N; i++)
            {
                float x = -HalfSize + i * step, z = -HalfSize + j * step;
                verts.Add(new Vector3(x, TerrainHeight(x, z), z));
                uvs.Add(new Vector2(i / (float)N, j / (float)N));
            }

        var low = new List<int>(); var mid = new List<int>(); var high = new List<int>();
        int row = N + 1;
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
                float h = (verts[a].y + verts[b].y + verts[c].y + verts[d].y) * 0.25f;
                var list = h < 0.65f ? low : (h < 1.9f ? mid : high);
                list.Add(a); list.Add(c); list.Add(b);
                list.Add(b); list.Add(c); list.Add(d);
            }

        var mesh = new Mesh { name = "RollingTerrain" };
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = 3;
        mesh.SetTriangles(low, 0);
        mesh.SetTriangles(mid, 1);
        mesh.SetTriangles(high, 2);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject("Forest Terrain");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials =
            new[] { _grassLow, _grassMid, _hillTop };
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    // ---------------------------------------------------------------- trees
    static void BuildTrees()
    {
        for (int i = 0; i < 130; i++)
        {
            Vector3 pos;
            if (i < 96)
            {
                do
                {
                    pos = new Vector3(Random.Range(-HalfSize + 2f, HalfSize - 2f), 0f,
                                      Random.Range(-HalfSize + 2f, HalfSize - 2f));
                } while (pos.magnitude < 7f);
            }
            else
            {
                float a = (i - 96) / 34f * Mathf.PI * 2f;
                pos = new Vector3(Mathf.Cos(a) * (HalfSize - 1.5f), 0f,
                                  Mathf.Sin(a) * (HalfSize - 1.5f));
            }
            TreePositions.Add(pos);
            CreateTree(pos, Random.Range(0.85f, 1.35f), i % 3 != 0, i % 4 == 0);
        }
    }

    /// <summary>
    /// 树用真实 3D 模型（Resources/Tree/hero_tree_single），模型高度归一化为 1，
    /// 所以缩放值直接就是米制高度。每棵树带一个胶囊碰撞体（树干），玩家和僵尸都撞得到。
    /// 模型缺失时退回交叉面片卡片。
    /// </summary>
    static void CreateTree(Vector3 hPos, float scale, bool broadleaf, bool altColor)
    {
        float height = Random.Range(4.6f, 6.4f) * scale;
        float yaw = Random.Range(0f, 360f);
        var pos = new Vector3(hPos.x, TerrainHeight(hPos.x, hPos.z) - 0.06f, hPos.z);

        if (_treePrefab != null)
        {
            var go = Object.Instantiate(_treePrefab, pos, Quaternion.Euler(0f, yaw, 0f));
            go.name = "Dead Tree";
            go.transform.localScale = Vector3.one * height;

            var renderers = go.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (_treeMats != null) renderers[i].sharedMaterials = _treeMats;
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
            }

            // 碰撞体积：树干胶囊（半径随树高，约 0.075H），枝条在高处不挡人
            var cc = go.AddComponent<CapsuleCollider>();
            cc.radius = 0.075f * height;
            cc.height = 0.60f * height;
            cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
            return;
        }

        var mtx = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * height);
        if (altColor) _treeSide.Add(mtx);
        else _treeFront.Add(mtx);

        var card = new GameObject("Tree");
        card.transform.position = pos;
        card.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        var capsule = card.AddComponent<CapsuleCollider>();
        capsule.radius = 0.075f * height;
        capsule.height = 0.60f * height;
        capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
    }

    // ---------------------------------------------------------------- detail
    static void BuildBushesAndRocks()
    {
        // 灌木也用草的面片，只是放大一号——比原来的绿色球体自然得多
        for (int i = 0; i < 110; i++)
        {
            float x = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            float z = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            if (x * x + z * z < 16f) continue;
            AddGrassCard(x, z, Random.Range(0.9f, 1.7f));
        }

        for (int i = 0; i < 45; i++)
        {
            float x = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            float z = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            // Real-volume rocks: chunky irregular mesh sitting on the ground with
            // roughly the bottom third sunk in, most of the mass visible.
            float s = Random.Range(0.35f, 0.95f);
            var rock = new GameObject("Rock");
            rock.transform.position = new Vector3(x, TerrainHeight(x, z) + 0.45f * s, z);
            rock.transform.rotation = Quaternion.Euler(Random.Range(-16f, 16f),
                                                       Random.Range(0f, 360f), Random.Range(-16f, 16f));
            rock.transform.localScale = new Vector3(s * Random.Range(0.85f, 1.15f),
                                                     s * Random.Range(0.8f, 1.1f),
                                                     s * Random.Range(0.85f, 1.15f));
            rock.AddComponent<MeshFilter>().sharedMesh = _rockMesh;
            rock.AddComponent<MeshRenderer>().sharedMaterial = _rockMat;

            if (s > 0.55f)
            {
                // Solid rocks the player can bump into and zombies must walk around.
                var col = rock.AddComponent<SphereCollider>();
                col.center = Vector3.zero;
                col.radius = 0.9f; // local mesh units; world radius ~0.9*s
                RockObstacles.Add(new Vector4(x, z, rock.transform.position.y, 0.85f * s));
            }
        }
    }

    // ---------------------------------------------------------------- ground cover
    /// <summary>
    /// 地表草丛：撒一片小面片。贴图只负责地面的颜色，真正的"草"靠这些卡片，
    /// 近处才有层次，远处靠雾和地表贴图糊过去。
    /// </summary>
    static void BuildGroundCover()
    {
        const int n = 2000;
        for (int i = 0; i < n; i++)
        {
            float x = Random.Range(-HalfSize + 0.5f, HalfSize - 0.5f);
            float z = Random.Range(-HalfSize + 0.5f, HalfSize - 0.5f);
            AddGrassCard(x, z, Random.Range(0.40f, 0.90f));
        }
    }

    static void AddGrassCard(float x, float z, float height)
    {
        if (Foliage.GrassCount == 0) return;
        int t = Random.Range(0, Foliage.GrassCount);
        var m = Matrix4x4.TRS(new Vector3(x, TerrainHeight(x, z), z),
                              Quaternion.Euler(0f, Random.Range(0f, 360f), 0f),
                              Vector3.one * height);
        _grassInst[t].Add(m);
    }

    static void FlushFoliage()
    {
        var go = new GameObject("Foliage Instanced");
        var inst = go.AddComponent<InstancedFoliage>();

        if (Foliage.TreeFront != null)
            inst.Add(Foliage.Card(Foliage.TreeFront), Foliage.Cutout(Foliage.TreeFront, TreeTint), _treeFront);
        if (Foliage.TreeSide != null)
            inst.Add(Foliage.Card(Foliage.TreeSide), Foliage.Cutout(Foliage.TreeSide, TreeTint), _treeSide);

        // 枯草贴图偏白，统一压暗偏暖，否则深绿地表上像积雪
        var grassTint = new Color(0.70f, 0.68f, 0.56f);
        for (int i = 0; i < Foliage.GrassCount && i < _grassInst.Length; i++)
            inst.Add(Foliage.Card(Foliage.Grass[i]), Foliage.Cutout(Foliage.Grass[i], grassTint), _grassInst[i]);
    }

    static readonly Color TreeTint = new Color(0.94f, 0.95f, 0.90f);

    static Material GroundMat(float tint, float tiles)
    {
        var m = new Material(Shader.Find("Standard"));
        m.mainTexture = Foliage.Ground;
        m.mainTextureScale = new Vector2(tiles, tiles);
        m.color = new Color(tint, tint, tint);
        m.SetFloat("_Glossiness", 0.02f);
        return m;
    }

    static void BuildDistantHills()
    {
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 2f / 8f + 0.2f;
            float dist = 44f + (i % 3) * 5f;
            float x = Mathf.Cos(a) * dist, z = Mathf.Sin(a) * dist;
            var hill = new GameObject("Distant Hill");
            hill.transform.position = new Vector3(x, -3.5f, z);
            hill.transform.localScale = new Vector3(15f + (i % 3) * 4f,
                                                     11f + (i % 4) * 2.5f,
                                                     15f + (i % 3) * 4f);
            hill.AddComponent<MeshFilter>().sharedMesh = _hillMesh;
            hill.AddComponent<MeshRenderer>().sharedMaterial = _distantHill;
        }
    }

    public static bool IsBlocked(Vector3 pos)
    {
        for (int i = 0; i < TreePositions.Count; i++)
        {
            float dx = TreePositions[i].x - pos.x;
            float dz = TreePositions[i].z - pos.z;
            if (dx * dx + dz * dz < 2.25f) return true;
        }
        for (int i = 0; i < RockObstacles.Count; i++)
        {
            float r = RockObstacles[i].w;
            float dx = RockObstacles[i].x - pos.x;
            float dz = RockObstacles[i].y - pos.z;
            if (dx * dx + dz * dz < (r + 0.4f) * (r + 0.4f)) return true;
        }
        return false;
    }

    /// Tight clearance test for zombie steering (tree trunks + big rocks).
    /// Generous spawn clearance (IsBlocked) is kept separate so it stays away from
    /// tree canopies while zombies only need to clear the trunks.
    public static bool ObstacleAt(Vector3 pos)
    {
        for (int i = 0; i < TreePositions.Count; i++)
        {
            float dx = TreePositions[i].x - pos.x;
            float dz = TreePositions[i].z - pos.z;
            if (dx * dx + dz * dz < 0.85f * 0.85f) return true;
        }
        for (int i = 0; i < RockObstacles.Count; i++)
        {
            float r = RockObstacles[i].w + 0.25f;
            float dx = RockObstacles[i].x - pos.x;
            float dz = RockObstacles[i].y - pos.z;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }
}
