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
/// 批量植被：为每株草/树创建真实的 MeshRenderer GameObject（材质已开启 GPU Instancing，
/// Unity 自动合并成少量实例化 DrawCall，DrawCall 数量与旧方案一致）。
///
/// 为什么不再用 Graphics.DrawMeshInstanced：
/// PICO 真机是 Vulkan + XR 双眼渲染（真机日志 single pass: false，即 Multi Pass）。
/// 立即模式（Graphics.DrawMesh*）绘制在 XR 多通道下有兼容问题——只在第一个通道提交，
/// 导致真机整个森林消失，而编辑器单相机预览却完全正常（这正是之前「编辑器有树、真机没树」的原因）。
/// 真实 MeshRenderer 走 Unity 标准渲染管线：双眼都画、视锥剔除按每个物体世界包围盒计算，
/// 既避开 bounds 误剔除，也彻底绕开 XR 通道的立即模式问题。
/// </summary>
public class InstancedFoliage : MonoBehaviour
{
    /// <summary>Add 一批实例：每个矩阵生成一个静态 MeshRenderer。</summary>
    public void Add(Mesh mesh, Material mat, List<Matrix4x4> matrices)
    {
        if (mesh == null || mat == null || matrices == null || matrices.Count == 0) return;

        for (int i = 0; i < matrices.Count; i++)
        {
            Matrix4x4 m = matrices[i];
            var go = new GameObject("Foliage");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(m.m03, m.m13, m.m23);
            go.transform.localRotation = m.rotation;
            go.transform.localScale = m.lossyScale;
            go.isStatic = true;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
    }

    // 编辑模式预览工具会手动调一次；现在用真实 MeshRenderer，无需手动绘制。
    public void DrawNow() { }
}
