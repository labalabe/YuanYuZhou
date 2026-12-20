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
    /// <summary>地形半边长（米）。2026-12-19 从 30 扩到 44：可探索面积约 2.1 倍。</summary>
    public const float HalfSize = 44f;
    /// <summary>玩家可走到的最远坐标（距边界留 2m 缓冲，防止走出地形）。</summary>
    public const float MoveLimit = HalfSize - 2f;
    public static readonly List<Vector3> TreePositions = new List<Vector3>();
    // Blocking rocks: (x, z, y, blockingRadius). Only rocks big enough to matter.
    public static readonly List<Vector4> RockObstacles = new List<Vector4>();

    static Material _bark, _broadLeaf, _broadLeafAlt, _coniferLeaf, _bushMat, _rockMat, _mossMat;
    static Material _grassLow, _grassMid, _hillTop, _distantHill;
    static Mesh _trunkMesh, _broadCrownMesh, _coniferCrownMesh, _blobMesh, _rockMesh, _hillMesh;

    // 树模型（Resources/Tree/pine_tree.obj：用户提供的松树模型减面到 2400 面，高度归一化为 1.0）
    static GameObject _treePrefab;
    static Mesh _treeMesh;
    static Material[] _treeMats, _treeMatsAlt;

    // 树改用 GPU Instancing 渲染（每棵树只留一个树干碰撞体），矩阵按主/金两种材质分批
    static readonly List<Matrix4x4> _treeMainInst = new List<Matrix4x4>();
    static readonly List<Matrix4x4> _treeAltInst = new List<Matrix4x4>();

    // 面片植被的实例矩阵：树按「正面/侧面」两批，草按 16 张贴图分桶，灌木单独一批（绿色蕨类）
    static readonly List<Matrix4x4> _treeFront = new List<Matrix4x4>();
    static readonly List<Matrix4x4> _treeSide = new List<Matrix4x4>();
    static List<Matrix4x4>[] _grassInst;
    static List<Matrix4x4>[] _bushInst;

    // ---- 落日松林调色板（参考图：暖橙落日、扁平插画风） ----
    static readonly Color FogColor = new Color(0.93f, 0.68f, 0.50f);
    static readonly Color AmbientColor = new Color(0.35f, 0.29f, 0.30f);
    static readonly Color SunTint = new Color(1.00f, 0.75f, 0.50f);

    // 草丛/灌木在落日光下的色调（偏绿，避免整个画面发橙）
    static readonly Color GrassTint = new Color(0.54f, 0.81f, 0.45f);
    static readonly Color BushTint = new Color(0.46f, 0.80f, 0.40f);

    public static void Build()
    {
        TreePositions.Clear();
        RockObstacles.Clear();

        Foliage.Load();
        _treeFront.Clear();
        _treeSide.Clear();
        _treeMainInst.Clear();
        _treeAltInst.Clear();
        _grassInst = new List<Matrix4x4>[Mathf.Max(1, Foliage.GrassCount)];
        for (int i = 0; i < _grassInst.Length; i++) _grassInst[i] = new List<Matrix4x4>();
        _bushInst = new List<Matrix4x4>[Mathf.Max(1, Foliage.GrassCount)];
        for (int i = 0; i < _bushInst.Length; i++) _bushInst[i] = new List<Matrix4x4>();

        SetupEnvironment();
        CreateSharedAssets();
        BuildGround();
        BuildDirtPath();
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
        // 内圈丘陵（半径 30m 内，原样保留）
        h += Hill(x, z, -20f, -18f, 9f, 3.4f);
        h += Hill(x, z, 21f, -14f, 10f, 4.2f);
        h += Hill(x, z, -22f, 19f, 9f, 3.1f);
        h += Hill(x, z, 18f, 21f, 11f, 3.8f);
        h += Hill(x, z, 0f, -27f, 10f, 2.6f);
        // 外圈丘陵（扩图新增，44m 边界内的起伏）
        h += Hill(x, z, -36f, -27f, 13f, 4.4f);
        h += Hill(x, z, 38f, -25f, 14f, 4.8f);
        h += Hill(x, z, -37f, 29f, 13f, 4.0f);
        h += Hill(x, z, 34f, 35f, 15f, 4.6f);
        h += Hill(x, z, -3f, 42f, 13f, 3.2f);
        h += Hill(x, z, 2f, -43f, 14f, 3.6f);
        h += 0.30f * (Mathf.Sin(x * 0.28f) * Mathf.Cos(z * 0.31f) + 1f);
        return h * blend;
    }

    static void SetupEnvironment()
    {
        // 暖桃色雾霭：远处树干逐层淡进落日余晖里，扁平插画式的空气透视
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.0135f;
        RenderSettings.fogColor = FogColor;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = AmbientColor;

        var lightGo = new GameObject("Sun Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = SunTint;
        light.intensity = 1.35f;
        light.shadows = LightShadows.None;
        // 太阳低悬在林道尽头（正前方偏左），和参考图一样逆光穿过树干
        lightGo.transform.rotation = Quaternion.Euler(14f, 168f, 0f);
        RenderSettings.sun = light;

        // 自定义落日天空盒（方向由 -light.forward 推出，保证天空太阳和打光方向一致）
        var skyShader = Shader.Find("ZombieForest/SunsetSky");
        if (skyShader != null)
        {
            Vector3 toSun = -lightGo.transform.forward;
            var sky = new Material(skyShader);
            sky.SetVector("_SunDir", new Vector4(toSun.x, toSun.y, toSun.z, 0f));
            sky.SetColor("_HorizonColor", new Color(1.00f, 0.87f, 0.62f));
            sky.SetColor("_MidColor", new Color(0.98f, 0.69f, 0.50f));
            sky.SetColor("_TopColor", new Color(0.76f, 0.45f, 0.45f));
            sky.SetColor("_GroundColor", new Color(0.58f, 0.39f, 0.32f));
            sky.SetColor("_GlowColor", new Color(1.00f, 0.95f, 0.78f));
            sky.SetFloat("_SunSize", 0.06f);
            sky.SetFloat("_GlowPower", 4.5f);
            sky.SetFloat("_GlowStrength", 0.90f);
            RenderSettings.skybox = sky;
        }
        else
        {
            // 兜底：内置程序化天空盒调成落日色
            var fallbackShader = Shader.Find("Skybox/Procedural");
            if (fallbackShader != null)
            {
                var sky = new Material(fallbackShader);
                sky.SetFloat("_SunSize", 0.06f);
                sky.SetFloat("_AtmosphereThickness", 1.35f);
                sky.SetColor("_SkyTint", new Color(1.0f, 0.62f, 0.45f));
                sky.SetColor("_GroundColor", new Color(0.60f, 0.40f, 0.31f));
                sky.SetFloat("_Exposure", 1.5f);
                RenderSettings.skybox = sky;
            }
            Debug.LogWarning("[ForestBuilder] 未找到 ZombieForest/SunsetSky，使用兜底天空。");
        }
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

    static Material PineMaterial(Color tint)
    {
        var albedo = Resources.Load<Texture2D>("Tree/pine_albedo");
        var m = new Material(Shader.Find("Standard"));
        m.mainTexture = albedo;
        m.color = tint;
        m.SetFloat("_Glossiness", 0.04f);
        m.SetFloat("_Metallic", 0f);
        m.enableInstancing = true;
        return m;
    }

    static void CreateSharedAssets()
    {
        // 树模型：用户提供的松树模型（Resources/Tree/pine_tree.obj：base.obj 减面 2400 面，高度归一化为 1.0）
        _treePrefab = Resources.Load<GameObject>("Tree/pine_tree");
        _treeMesh = null;
        if (_treePrefab != null)
        {
            var mf = _treePrefab.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) _treeMesh = mf.sharedMesh;
            int subs = (_treeMesh != null) ? _treeMesh.subMeshCount : 1;
            _treeMats = new Material[subs];
            _treeMatsAlt = new Material[subs];
            var main = PineMaterial(new Color(0.97f, 1.00f, 0.97f));   // 松树：深绿针叶+暖棕树干
            var alt = PineMaterial(new Color(1.00f, 0.88f, 0.70f));    // 偏金黄的松树：打破重复感、拉开层次
            for (int i = 0; i < subs; i++) { _treeMats[i] = main; _treeMatsAlt[i] = alt; }
        }
        else
        {
            Debug.LogWarning("[ForestBuilder] 缺少树模型（Tree/pine_tree），树回退为面片卡片。");
        }

        _bark = Mat(new Color(0.30f, 0.20f, 0.15f));
        _broadLeaf = Mat(new Color(0.23f, 0.36f, 0.18f));
        _broadLeafAlt = Mat(new Color(0.32f, 0.42f, 0.20f));
        _coniferLeaf = Mat(new Color(0.14f, 0.28f, 0.17f));
        _bushMat = Mat(new Color(0.22f, 0.34f, 0.16f));
        _rockMat = Mat(new Color(0.46f, 0.43f, 0.39f));
        _mossMat = Mat(new Color(0.40f, 0.48f, 0.22f));
        if (Foliage.Ground != null)
        {
            // 地表：暖色插画风苔地 + 泥土斑块（Resources/Foliage/ground.png）；三层色调区分低地/坡地/山顶
            _grassLow = GroundMat(new Color(0.88f, 0.86f, 0.78f), 14f);
            _grassMid = GroundMat(new Color(1.00f, 0.96f, 0.86f), 12f);
            _hillTop = GroundMat(new Color(0.96f, 0.88f, 0.74f), 9f);
        }
        else
        {
            _grassLow = Mat(new Color(0.34f, 0.38f, 0.20f));
            _grassMid = Mat(new Color(0.28f, 0.34f, 0.18f));
            _hillTop = Mat(new Color(0.40f, 0.40f, 0.24f));
        }
        _distantHill = Mat(new Color(0.46f, 0.30f, 0.32f));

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
        _rockMesh = SplitRockMoss(_rockMesh);
        _hillMesh = Sphere(10, 6);
    }

    /// <summary>把岩石网格按面朝上程度拆成两个子网格：朝上的面铺苔藓，其余是岩石。</summary>
    static Mesh SplitRockMoss(Mesh src)
    {
        var normals = src.normals;
        var tris = src.triangles;
        var stone = new List<int>(tris.Length);
        var moss = new List<int>(tris.Length / 2);
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            float ny = (normals[tris[i]].y + normals[tris[i + 1]].y + normals[tris[i + 2]].y) / 3f;
            var dst = ny > 0.28f ? moss : stone;
            dst.Add(tris[i]); dst.Add(tris[i + 1]); dst.Add(tris[i + 2]);
        }
        var mesh = Object.Instantiate(src);
        mesh.name = "MossyRock";
        mesh.subMeshCount = 2;
        mesh.SetTriangles(stone, 0);
        mesh.SetTriangles(moss, 1);
        mesh.RecalculateBounds();
        return mesh;
    }

    // ---------------------------------------------------------------- ground
    static void BuildGround()
    {
        // 88×88m 地形（原 60×60m）：88 段网格，格距约 1m
        const int N = 88;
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
                var list = h < 0.85f ? low : (h < 2.4f ? mid : high);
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

    // ---------------------------------------------------------------- 林间小路
    /// <summary>小路中心线 x(z)：从林间空地蜿蜒伸向落日方向（+Z）。</summary>
    static float PathCenterX(float z)
    {
        return 2.6f * Mathf.Sin(z * 0.105f) + 0.9f * Mathf.Sin(z * 0.23f);
    }

    static float PathHalfWidth(float z)
    {
        return 1.55f + 0.45f * Mathf.Sin(z * 0.37f + 0.6f);
    }

    static bool OnPath(float x, float z, float margin)
    {
        return Mathf.Abs(x - PathCenterX(z)) < PathHalfWidth(z) + margin;
    }

    /// <summary>
    /// 参考图里那条暖土色林道：沿地形铺一条软边半透明土路带。
    /// 只有视觉，不参与碰撞（角色依旧踩在地形高度上）。
    /// </summary>
    static void BuildDirtPath()
    {
        var tex = Resources.Load<Texture2D>("Foliage/path");
        if (tex == null) return;

        const float zMin = -HalfSize + 1f, zMax = HalfSize - 1f;
        const int segs = 150;
        var verts = new List<Vector3>((segs + 1) * 2);
        var uvs = new List<Vector2>((segs + 1) * 2);
        var normals = new List<Vector3>((segs + 1) * 2);
        var tris = new List<int>(segs * 6);

        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            float z = Mathf.Lerp(zMin, zMax, t);
            float x = PathCenterX(z);
            float halfW = PathHalfWidth(z);
            // 路径切向 (dx/dz, 1)，水平法线 = (1, 0, -dx/dz)
            float dxdz = 2.6f * 0.105f * Mathf.Cos(z * 0.105f) + 0.9f * 0.23f * Mathf.Cos(z * 0.23f);
            Vector3 side = new Vector3(1f, 0f, -dxdz).normalized;
            Vector3 c = new Vector3(x, 0f, z);
            Vector3 l = c - side * halfW;
            Vector3 r = c + side * halfW;
            l.y = TerrainHeight(l.x, l.z) + 0.03f;
            r.y = TerrainHeight(r.x, r.z) + 0.03f;

            verts.Add(l); verts.Add(r);
            uvs.Add(new Vector2(0f, t * 24f)); uvs.Add(new Vector2(1f, t * 24f));
            normals.Add(Vector3.up); normals.Add(Vector3.up);
            if (i < segs)
            {
                int b = i * 2;
                // 顶点顺序：左_i → 左_{i+1} → 右_i，法线朝上（朝下会被背面剔除掉、整条路看不见）
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
            }
        }

        var mesh = new Mesh { name = "Dirt Path" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        var mat = new Material(Shader.Find("Standard"));
        mat.mainTexture = tex;
        mat.color = new Color(1.00f, 0.93f, 0.84f);
        mat.SetFloat("_Glossiness", 0f);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Mode", 2f);                    // Fade：路边缘靠贴图 alpha 柔和过渡
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;

        var go = new GameObject("Dirt Path");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    // ---------------------------------------------------------------- trees
    static void BuildTrees()
    {
        // 扩图后 88×88m：树从 130 增到 230 棵（150 棵林内随机 + 80 棵边界环）
        for (int i = 0; i < 230; i++)
        {
            Vector3 pos;
            if (i < 150)
            {
                int guard = 0;
                do
                {
                    pos = new Vector3(Random.Range(-HalfSize + 2f, HalfSize - 2f), 0f,
                                      Random.Range(-HalfSize + 2f, HalfSize - 2f));
                } while ((pos.magnitude < 7f || OnPath(pos.x, pos.z, 1.0f)) && ++guard < 80);
                if (pos.magnitude < 7f || OnPath(pos.x, pos.z, 1.0f)) continue;
            }
            else
            {
                float a = (i - 150) / 80f * Mathf.PI * 2f;
                pos = new Vector3(Mathf.Cos(a) * (HalfSize - 1.5f), 0f,
                                  Mathf.Sin(a) * (HalfSize - 1.5f));
                if (OnPath(pos.x, pos.z, 1.0f)) continue;
            }
            TreePositions.Add(pos);
            CreateTree(pos, Random.Range(0.85f, 1.35f), i % 3 != 0, i % 4 == 0);
        }
    }

    /// <summary>
    /// 树用真实 3D 模型（Resources/Tree/pine_tree，模型高度归一化为 1），
    /// 所以缩放值直接就是米制高度。每棵树带一个树干胶囊碰撞体，玩家和僵尸都撞得到。
    /// 模型缺失时退回交叉面片卡片。
    /// </summary>
    static void CreateTree(Vector3 hPos, float scale, bool broadleaf, bool altColor)
    {
        // 参考图是高大松林：树高 9~13m 再乘 0.85~1.35 的个体差异
        float height = Random.Range(9.0f, 13.0f) * scale;
        float widthMul = Random.Range(0.82f, 1.15f);
        float yaw = Random.Range(0f, 360f);
        var pos = new Vector3(hPos.x, TerrainHeight(hPos.x, hPos.z) - 0.05f, hPos.z);

        // 优化：树用 GPU Instancing 批量绘制（2 个批次代替 200+ 个 MeshRenderer / draw call），
        // 每棵树只保留一个树干胶囊碰撞体。
        if (_treeMesh != null && _treeMesh.subMeshCount == 1 && _treeMats != null && _treeMats[0] != null)
        {
            var treeMtx = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f),
                                        new Vector3(height * widthMul, height, height * widthMul));
            if (altColor) _treeAltInst.Add(treeMtx);
            else _treeMainInst.Add(treeMtx);

            var colGo = new GameObject("Tree Trunk Collider");
            colGo.transform.position = pos;
            var cc = colGo.AddComponent<CapsuleCollider>();
            cc.radius = 0.036f * height;      // 世界半径 ≈ 0.036 × 树高（约 0.3~0.6m）
            cc.height = 0.55f * height;       // 世界高度 ≈ 0.55 × 树高
            cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
            return;
        }

        if (_treePrefab != null)
        {
            var go = Object.Instantiate(_treePrefab, pos, Quaternion.Euler(0f, yaw, 0f));
            go.name = altColor ? "Pine Tree (Gold)" : "Pine Tree";
            go.transform.localScale = new Vector3(height * widthMul, height, height * widthMul);

            var renderers = go.GetComponentsInChildren<MeshRenderer>();
            var mats = (altColor && _treeMatsAlt != null) ? _treeMatsAlt : _treeMats;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (mats != null) renderers[i].sharedMaterials = mats;
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
            }

            // 碰撞体积：树干胶囊。挂在未缩放的子节点上，局部尺寸直接按"占树高比例"写
            var colGo = new GameObject("Trunk Collider");
            colGo.transform.SetParent(go.transform, false);
            var cc = colGo.AddComponent<CapsuleCollider>();
            cc.radius = 0.036f;            // 世界半径 ≈ 0.036 × 树高（约 0.3~0.6m）
            cc.height = 0.55f;             // 世界高度 ≈ 0.55 × 树高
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
        capsule.radius = 0.042f * height;
        capsule.height = 0.55f * height;
        capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
    }

    // ---------------------------------------------------------------- detail
    static readonly int[] BushSprites = { 1, 3, 5, 8, 10, 12, 15 };

    static void BuildBushesAndRocks()
    {
        // 灌木：用蕨类/阔叶草贴图放大并染成绿色，形成参考图前景的绿色蕨丛
        for (int i = 0; i < 190; i++)
        {
            float x = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            float z = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            if (x * x + z * z < 16f) continue;
            if (OnPath(x, z, 0.45f)) continue;
            AddBushCard(x, z, Random.Range(0.85f, 1.65f));
        }

        // 岩石优化：视觉部分全部合并成 1 个网格（2 个 submesh：岩石 + 顶部苔藓），
        // 只有够大的石头保留独立碰撞体（纯碰撞、无渲染），避免 70+ 个 MeshRenderer 的 draw call。
        var rockMtx = new List<Matrix4x4>(75);
        for (int i = 0; i < 75; i++)
        {
            float x = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            float z = Random.Range(-HalfSize + 1f, HalfSize - 1f);
            if (OnPath(x, z, 0.7f)) continue;
            // 复活点篝火空地：清掉这块区域的石头，用固定的篝火模型替换掉原来的石头
            float dx = x - CampScene.SpotX, dz = z - CampScene.SpotZ;
            if (dx * dx + dz * dz < CampScene.ClearRadius * CampScene.ClearRadius) continue;
            float s = Random.Range(0.42f, 1.10f);
            Vector3 pos = new Vector3(x, TerrainHeight(x, z) + 0.45f * s, z);
            Quaternion rot = Quaternion.Euler(Random.Range(-16f, 16f),
                                              Random.Range(0f, 360f), Random.Range(-16f, 16f));
            Vector3 sc = new Vector3(s * Random.Range(0.85f, 1.15f),
                                     s * Random.Range(0.8f, 1.1f),
                                     s * Random.Range(0.85f, 1.15f));
            rockMtx.Add(Matrix4x4.TRS(pos, rot, sc));

            if (s > 0.55f)
            {
                // Solid rocks the player can bump into and zombies must walk around.
                var colGo = new GameObject("Rock Collider");
                colGo.transform.position = pos;
                var col = colGo.AddComponent<SphereCollider>();
                col.center = Vector3.zero;
                col.radius = 1.0f * s; // 世界半径 ≈ s
                RockObstacles.Add(new Vector4(x, z, pos.y, 0.85f * s));
            }
        }

        if (rockMtx.Count > 0)
        {
            var mesh = CombineMultiSub(_rockMesh, rockMtx);
            if (mesh != null)
            {
                var go = new GameObject("Rocks Merged");
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                // 两个子网格：岩石 + 顶部苔藓
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { _rockMat, _mossMat };
            }
        }
    }

    /// <summary>把同一网格的所有子网格按变换批量合并成一个多子网格网格（如 70 块岩石 → 1 个 MeshRenderer）。</summary>
    static Mesh CombineMultiSub(Mesh src, List<Matrix4x4> xforms)
    {
        if (src == null || xforms == null || xforms.Count == 0) return null;
        int subs = src.subMeshCount;
        if (subs == 1) return Combine(src.name + " Merged", src, xforms.ToArray());

        var finalCi = new CombineInstance[subs];
        for (int s = 0; s < subs; s++)
        {
            var subCi = new CombineInstance[xforms.Count];
            for (int i = 0; i < xforms.Count; i++)
                subCi[i] = new CombineInstance { mesh = src, subMeshIndex = s, transform = xforms[i] };
            var part = new Mesh { name = src.name + "_sub" + s };
            part.indexFormat = IndexFormat.UInt32;
            part.CombineMeshes(subCi, true, true);
            finalCi[s] = new CombineInstance { mesh = part, subMeshIndex = 0, transform = Matrix4x4.identity };
        }
        var m = new Mesh { name = src.name + " Merged" };
        m.indexFormat = IndexFormat.UInt32;
        m.CombineMeshes(finalCi, false, true);
        m.RecalculateBounds();
        return m;
    }

    // ---------------------------------------------------------------- ground cover
    /// <summary>
    /// 地表草丛：撒一片小面片。贴图只负责地面的颜色，真正的"草"靠这些卡片，
    /// 近处才有层次，远处靠雾和地表贴图糊过去。
    /// </summary>
    static void BuildGroundCover()
    {
        const int n = 3000;
        for (int i = 0; i < n; i++)
        {
            float x = Random.Range(-HalfSize + 0.5f, HalfSize - 0.5f);
            float z = Random.Range(-HalfSize + 0.5f, HalfSize - 0.5f);
            if (OnPath(x, z, -0.3f)) continue;      // 保留林道中央的土路清晰可见
            AddGrassCard(x, z, Random.Range(0.42f, 0.95f));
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

    static void AddBushCard(float x, float z, float height)
    {
        if (Foliage.GrassCount == 0 || _bushInst == null) return;
        int t = BushSprites[Random.Range(0, BushSprites.Length)] % Foliage.GrassCount;
        var m = Matrix4x4.TRS(new Vector3(x, TerrainHeight(x, z), z),
                              Quaternion.Euler(0f, Random.Range(0f, 360f), 0f),
                              Vector3.one * height);
        _bushInst[t].Add(m);
    }

    static void FlushFoliage()
    {
        var go = new GameObject("Foliage Instanced");
        var inst = go.AddComponent<InstancedFoliage>();

        // 树：同一个网格按主色 / 金色分两批 instanced 绘制（单 submesh，每批最多 1023 棵）
        if (_treeMesh != null && _treeMesh.subMeshCount == 1 && _treeMats != null && _treeMats.Length > 0
            && _treeMats[0] != null)
        {
            inst.Add(_treeMesh, _treeMats[0], _treeMainInst);
            inst.Add(_treeMesh, _treeMatsAlt[0], _treeAltInst);
        }

        if (Foliage.TreeFront != null)
            inst.Add(Foliage.Card(Foliage.TreeFront), Foliage.Cutout(Foliage.TreeFront, TreeTint), _treeFront);
        if (Foliage.TreeSide != null)
            inst.Add(Foliage.Card(Foliage.TreeSide), Foliage.Cutout(Foliage.TreeSide, TreeTint), _treeSide);

        for (int i = 0; i < Foliage.GrassCount && i < _grassInst.Length; i++)
            inst.Add(Foliage.Card(Foliage.Grass[i]), Foliage.Cutout(Foliage.Grass[i], GrassTint), _grassInst[i]);

        if (_bushInst != null)
        {
            for (int i = 0; i < Foliage.GrassCount && i < _bushInst.Length; i++)
                inst.Add(Foliage.Card(Foliage.Grass[i]), Foliage.Cutout(Foliage.Grass[i], BushTint), _bushInst[i]);
        }
    }

    static readonly Color TreeTint = new Color(0.94f, 0.95f, 0.90f);

    static Material GroundMat(Color tint, float tiles)
    {
        var m = new Material(Shader.Find("Standard"));
        m.mainTexture = Foliage.Ground;
        m.mainTextureScale = new Vector2(tiles, tiles);
        m.color = tint;
        m.SetFloat("_Glossiness", 0.02f);
        return m;
    }

    static void BuildDistantHills()
    {
        // 扩图后远山整体外移；两圈剪影合并成一个网格（1 个 draw call）
        var xfs = new List<Matrix4x4>(24);
        for (int ring = 1; ring >= 0; ring--)
        {
            int count = ring == 0 ? 10 : 8;
            float baseDist = ring == 0 ? 68f : 98f;
            float baseY = ring == 0 ? -4.5f : -6.5f;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count + 0.2f + ring * 0.35f;
                float dist = baseDist + (i % 3) * (ring == 0 ? 5f : 7f);
                float x = Mathf.Cos(a) * dist, z = Mathf.Sin(a) * dist;
                float sx = (ring == 0 ? 26f : 36f) + (i % 3) * 5f;
                float sy = (ring == 0 ? 10f : 14f) + (i % 4) * 2.2f;
                xfs.Add(Matrix4x4.TRS(new Vector3(x, baseY, z), Quaternion.identity,
                                      new Vector3(sx, sy, sx)));
            }
        }

        var mesh = Combine("Distant Hills", _hillMesh, xfs.ToArray());
        var go = new GameObject("Distant Hills");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = _distantHill;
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
