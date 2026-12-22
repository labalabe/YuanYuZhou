using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 植被资源：把 Resources/Foliage 里的贴图做成「交叉面片」卡片。
///
/// 为什么用面片而不是建模：这些素材是渲染图（草是 4x4 图集、树是三视图），
/// 本身没有网格。做成十字交叉面片（0°/90°，正反双面共 4 个 quad），
/// 从任何角度都能看到，是 VR 里最省的植被做法——一个 6 面片卡片只有 8 个三角形。
/// </summary>
public static class Foliage
{
    public static Texture2D[] Grass { get; private set; }
    public static Texture2D TreeFront { get; private set; }
    public static Texture2D TreeSide { get; private set; }
    public static Texture2D Ground { get; private set; }

    static bool _loaded;
    static readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();
    static readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>();

    public static int GrassCount { get { return Grass == null ? 0 : Grass.Length; } }

    public static void Load()
    {
        // 静态引用失效时重新加载（例如编辑器里先跑过森林预览、未重载域直接进 Play，
        // 此时 _loaded 仍为 true 但贴图引用已失效，会导致整个森林退化成空地）
        if (_loaded && Grass != null && Grass.Length > 0 && Ground != null && TreeFront != null) return;
        _loaded = true;

        var all = Resources.LoadAll<Texture2D>("Foliage");
        var grass = new List<Texture2D>();
        foreach (var t in all)
        {
            if (t == null) continue;
            if (t.name.StartsWith("grass_")) grass.Add(t);
            else if (t.name == "tree_front") TreeFront = t;
            else if (t.name == "tree_side") TreeSide = t;
            else if (t.name == "ground") Ground = t;
        }
        grass.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        Grass = grass.ToArray();

        if (Grass.Length == 0 || TreeFront == null)
            Debug.LogWarning("[Foliage] 植被贴图缺失，森林会退化为空。检查 Resources/Foliage。");
    }

    /// <summary>Alpha Cutout 材质：Standard 的透明模式需要手动设混合参数和关键字。</summary>
    public static Material Cutout(Texture2D tex)
    {
        return Cutout(tex, Color.white);
    }

    /// <summary>
    /// 带色调的裁切材质。素材里的枯草偏白，直接铺在深绿地表上会显得像积雪，
    /// 所以草统一压暗并偏暖，和秋季色调统一。
    /// </summary>
    public static Material Cutout(Texture2D tex, Color tint)
    {
        if (tex == null) return null;
        string key = tex.name + "#" + tint.r.ToString("F2") + tint.g.ToString("F2") + tint.b.ToString("F2");
        Material m;
        if (_mats.TryGetValue(key, out m) && m != null) return m;

        m = new Material(Shader.Find("Standard"));
        m.mainTexture = tex;
        m.color = tint;
        m.SetFloat("_Glossiness", 0f);
        m.SetFloat("_Mode", 1f);
        m.SetOverrideTag("RenderType", "TransparentCutout");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
        m.SetInt("_ZWrite", 1);
        m.EnableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        m.SetFloat("_Cutoff", 0.45f);
        m.enableInstancing = true;

        _mats[key] = m;
        return m;
    }

    /// <summary>
    /// 不受光照的裁切材质，专给武器卡片用。
    /// 武器卡会跟着手旋转，法线也跟着转，用受光材质会一会儿亮一会儿全黑；
    /// 用 Unlit 直接显示设定稿原色，既稳定又最接近概念图。
    /// </summary>
    public static Material CutoutUnlit(Texture2D tex)
    {
        if (tex == null) return null;
        string key = tex.name + "#unlit";
        Material m;
        if (_mats.TryGetValue(key, out m) && m != null) return m;

        var shader = Shader.Find("Unlit/Transparent Cutout");
        if (shader == null) shader = Shader.Find("Standard");

        m = new Material(shader);
        m.mainTexture = tex;
        m.color = Color.white;
        m.SetFloat("_Cutoff", 0.45f);
        if (shader.name == "Standard")
        {
            m.SetFloat("_Mode", 1f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }

        _mats[key] = m;
        return m;
    }

    /// <summary>
    /// 单片卡片：高度 1、宽度按贴图比例、pivot 在脚底、正面朝 +Z，正反双面。
    /// 给僵尸这种"始终面向玩家"的敌人用——十字卡片在中角度会看到两片重影，
    /// 单片 + 每帧朝向相机才是干净的 Doom 式精灵。
    /// </summary>
    public static Mesh CardFacing(Texture2D tex)
    {
        if (tex == null) return null;
        string key = tex.name + "#facing";
        Mesh mesh;
        if (_meshes.TryGetValue(key, out mesh) && mesh != null) return mesh;

        float w = (float)tex.width / tex.height;
        var verts = new List<Vector3>(8);
        var uvs = new List<Vector2>(8);
        var normals = new List<Vector3>(8);
        var tris = new List<int>(12);

        for (int side = 0; side < 2; side++)
        {
            int b = verts.Count;
            verts.Add(new Vector3(-w * 0.5f, 0f, 0f));
            verts.Add(new Vector3(-w * 0.5f, 1f, 0f));
            verts.Add(new Vector3(w * 0.5f, 1f, 0f));
            verts.Add(new Vector3(w * 0.5f, 0f, 0f));
            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(1f, 0f));
            for (int k = 0; k < 4; k++) normals.Add(Vector3.up);   // 朝上打光，避免背光发黑

            if (side == 0)
            {
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
            else
            {
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            }
        }

        mesh = new Mesh { name = key };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        _meshes[key] = mesh;
        return mesh;
    }

    /// <summary>
    /// 单位高度的交叉面片：高度 1，宽度按贴图比例，四边朝上打光（避免背面发黑）。
    /// 用单位高度是为了让调用方直接按「树高多少米」缩放矩阵。
    /// </summary>
    public static Mesh Card(Texture2D tex)
    {
        if (tex == null) return null;
        Mesh mesh;
        if (_meshes.TryGetValue(tex.name, out mesh) && mesh != null) return mesh;

        float w = (float)tex.width / tex.height;   // 高度固定 1
        var verts = new List<Vector3>(16);
        var uvs = new List<Vector2>(16);
        var tris = new List<int>(24);
        var normals = new List<Vector3>(16);

        for (int plane = 0; plane < 2; plane++)
        {
            Quaternion rot = Quaternion.Euler(0f, plane * 90f, 0f);
            for (int side = 0; side < 2; side++)     // 正反两面，双面可见
            {
                int b = verts.Count;
                Vector3 bl = rot * new Vector3(-w * 0.5f, 0f, 0f);
                Vector3 br = rot * new Vector3(w * 0.5f, 0f, 0f);
                Vector3 tl = rot * new Vector3(-w * 0.5f, 1f, 0f);
                Vector3 tr = rot * new Vector3(w * 0.5f, 1f, 0f);
                verts.Add(bl); verts.Add(tl); verts.Add(tr); verts.Add(br);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(1f, 0f));
                for (int k = 0; k < 4; k++) normals.Add(Vector3.up);

                if (side == 0)
                {
                    tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
                }
                else
                {
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                    tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
                }
            }
        }

        mesh = new Mesh { name = "Card_" + tex.name };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        _meshes[tex.name] = mesh;
        return mesh;
    }
}

/// <summary>
/// 批量绘制植被。树和草都是静态的，每帧用 DrawMeshInstanced 一次性提交，
/// 130 棵树 + 1600 丛草只占十几到二十个 DrawCall，且没有 GameObject 开销。
/// </summary>
public class InstancedFoliage : MonoBehaviour
{
    class Batch
    {
        public Mesh Mesh;
        public Material Mat;
        public Matrix4x4[] Matrices;
    }

    const int MaxPerCall = 1023;
    readonly List<Batch> _batches = new List<Batch>();
    // 每个原始 mesh 对应一份「包围盒已扩展」的绘制副本，避免污染 Resources 里的资产 mesh。
    readonly Dictionary<Mesh, Mesh> _instancedMeshes = new Dictionary<Mesh, Mesh>();

    public void Add(Mesh mesh, Material mat, List<Matrix4x4> matrices)
    {
        if (mesh == null || mat == null || matrices == null || matrices.Count == 0) return;

        // 关键：Unity 2022 的 Graphics.DrawMeshInstanced 没有 bounds 重载，视锥剔除只看 mesh.bounds。
        // 松树原始 mesh 的 bounds 只有约 1m 高，但实例被放大到 9~13m 并散布在 88×88m 的地图上，
        // 用原 bounds 会让整批树在相机看向别处时被误剔除（真机表现就是「树没加载出来」）。
        // 这里给该 mesh 建一份副本并把副本 bounds 扩展为覆盖全部实例的包围盒，再用副本绘制。
        Mesh drawMesh;
        if (!_instancedMeshes.TryGetValue(mesh, out drawMesh) || drawMesh == null)
        {
            drawMesh = Instantiate(mesh);
            drawMesh.name = mesh.name + "_InstancedBounds";
            drawMesh.bounds = new Bounds(Vector3.zero, Vector3.zero);
            _instancedMeshes[mesh] = drawMesh;
        }
        Bounds cur = drawMesh.bounds;
        cur.Encapsulate(ComputeBounds(mesh, matrices));
        drawMesh.bounds = cur;

        for (int start = 0; start < matrices.Count; start += MaxPerCall)
        {
            int n = Mathf.Min(MaxPerCall, matrices.Count - start);
            var arr = new Matrix4x4[n];
            matrices.CopyTo(start, arr, 0, n);
            _batches.Add(new Batch { Mesh = drawMesh, Mat = mat, Matrices = arr });
        }
    }

    /// <summary>
    /// 按每个实例矩阵变换 mesh.bounds 再合并，得到真正覆盖整批实例的包围盒；
    /// 末尾 Expand 留余量，避免 VR 头部快速转动时边缘树被闪剔。
    /// </summary>
    static Bounds ComputeBounds(Mesh mesh, List<Matrix4x4> mats)
    {
        Bounds local = mesh.bounds;
        var b = new Bounds(mats[0].MultiplyPoint3x4(local.center), Vector3.zero);
        for (int i = 0; i < mats.Count; i++)
        {
            Vector3 c = mats[i].MultiplyPoint3x4(local.center);
            Vector3 e = mats[i].MultiplyVector(local.extents);
            e = new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
            b.Encapsulate(new Bounds(c, e * 2f));
        }
        b.Expand(2f);
        return b;
    }

    void Update()
    {
        DrawNow();
    }

    /// <summary>编辑器预览工具会手动调一次，因为编辑模式下 Update 不会跑。</summary>
    public void DrawNow()
    {
        for (int i = 0; i < _batches.Count; i++)
        {
            var b = _batches[i];
            Graphics.DrawMeshInstanced(b.Mesh, 0, b.Mat, b.Matrices, b.Matrices.Length);
        }
    }
}
