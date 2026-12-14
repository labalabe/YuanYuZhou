using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 武器面片：用设定稿的三视图代替程序化几何体。
///
/// 素材是渲染图（没有网格），所以只能做平面卡片。卡片朝向按真实观察方式摆放：
/// 枪身一张竖直侧视片（从侧面看）+ 一张水平顶视片（从上方看），
/// 玩家低头看枪时看到顶面、抬枪瞄准时看到侧影，和真实枪械的观感一致。
/// 剑本身就是扁的，一张侧视片就够。
/// </summary>
public static class WeaponCards
{
    static readonly Dictionary<string, Mesh> _cache = new Dictionary<string, Mesh>();

    public static Texture2D Load(string name)
    {
        var t = Resources.Load<Texture2D>("Weapons/" + name);
        if (t == null) Debug.LogWarning("[WeaponCards] 缺少贴图 Weapons/" + name);
        return t;
    }

    /// <summary>
    /// 侧视卡片：长度沿 +Z（枪口方向），高度沿 Y，法线朝 ±X。
    /// flipU 用于枪口在图片左侧的情况——需要把 UV 反过来，否则枪会前后颠倒。
    /// </summary>
    public static Mesh Side(Texture2D tex, float length, bool flipU)
    {
        if (tex == null) return null;
        string key = tex.name + "_side_" + length.ToString("F2") + (flipU ? "_f" : "");
        Mesh cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        float h = length * tex.height / tex.width;
        // 法线朝上：光源在头顶，卡片若用侧向法线会整片发黑
        var mesh = Plane(new Vector3(0f, 0f, 0f), Vector3.up * h, Vector3.forward * length,
                         Vector3.up, flipU);
        mesh.name = key;
        _cache[key] = mesh;
        return mesh;
    }

    /// <summary>顶视卡片：长度沿 +Z，宽度沿 X，法线朝 ±Y。</summary>
    public static Mesh Top(Texture2D tex, float length, bool flipU)
    {
        if (tex == null) return null;
        string key = tex.name + "_top_" + length.ToString("F2") + (flipU ? "_f" : "");
        Mesh cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        float w = length * tex.height / tex.width;
        var mesh = Plane(new Vector3(-w * 0.5f, 0f, 0f), Vector3.right * w, Vector3.forward * length,
                         Vector3.up, flipU);
        mesh.name = key;
        _cache[key] = mesh;
        return mesh;
    }

    /// <summary>剑身卡片：长度沿 +Y，宽度沿 Z，法线朝 ±X。</summary>
    public static Mesh Blade(Texture2D tex, float length, bool flipU)
    {
        if (tex == null) return null;
        string key = tex.name + "_blade_" + length.ToString("F2") + (flipU ? "_f" : "");
        Mesh cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        float w = length * tex.height / tex.width;
        // 剑的贴图里"横向"是剑身长度，所以 a 取宽度方向、b 取长度方向，
        // 这样 u 沿剑身走、v 沿厚度走，图案不会转 90°。
        var mesh = Plane(new Vector3(0f, 0f, -w * 0.5f), Vector3.forward * w, Vector3.up * length,
                         Vector3.up, flipU);
        mesh.name = key;
        _cache[key] = mesh;
        return mesh;
    }

    /// <summary>
    /// 剑身十字卡片：一片朝 ±X、一片朝 ±Z。
    /// 单张卡在玩家正前方看是"一条线"（剑本来就薄），两片交叉才能保证任何角度看得见。
    /// </summary>
    public static Mesh BladeCross(Texture2D tex, float length, bool flipU)
    {
        if (tex == null) return null;
        string key = tex.name + "_bladeX_" + length.ToString("F2") + (flipU ? "_f" : "");
        Mesh cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        float w = length * tex.height / tex.width;
        var upright = Plane(new Vector3(0f, 0f, -w * 0.5f), Vector3.forward * w,
                            Vector3.up * length, Vector3.up, flipU);
        var flat = Plane(new Vector3(-w * 0.5f, 0f, 0f), Vector3.right * w,
                         Vector3.up * length, Vector3.up, flipU);

        var mesh = Combine(new[] { upright, flat }, key);
        _cache[key] = mesh;
        return mesh;
    }

    /// <summary>把多个网格拼成一个（顶点/UV/法线/三角形依次合并）。</summary>
    static Mesh Combine(Mesh[] parts, string name)
    {
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        foreach (var p in parts)
        {
            int offset = verts.Count;
            verts.AddRange(p.vertices);
            uvs.AddRange(p.uv);
            normals.AddRange(p.normals);
            var t = p.triangles;
            for (int i = 0; i < t.Length; i++) tris.Add(t[i] + offset);
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// 以 origin 为角点，向 a、b 两个方向张开一个矩形；双面（正反各一个 quad）。
    /// 法线统一朝 normalHint，避免卡片背面发黑——植被和武器卡都靠这一点保持亮度。
    /// </summary>
    static Mesh Plane(Vector3 origin, Vector3 a, Vector3 b, Vector3 normalHint, bool flipU)
    {
        var verts = new List<Vector3>(8);
        var uvs = new List<Vector2>(8);
        var normals = new List<Vector3>(8);
        var tris = new List<int>(12);

        float u0 = flipU ? 1f : 0f;
        float u1 = flipU ? 0f : 1f;

        for (int side = 0; side < 2; side++)
        {
            int baseIdx = verts.Count;
            verts.Add(origin);
            verts.Add(origin + a);
            verts.Add(origin + a + b);
            verts.Add(origin + b);
            uvs.Add(new Vector2(u0, 0f));
            uvs.Add(new Vector2(u0, 1f));
            uvs.Add(new Vector2(u1, 1f));
            uvs.Add(new Vector2(u1, 0f));
            for (int k = 0; k < 4; k++) normals.Add(normalHint.normalized);

            if (side == 0)
            {
                tris.Add(baseIdx); tris.Add(baseIdx + 1); tris.Add(baseIdx + 2);
                tris.Add(baseIdx); tris.Add(baseIdx + 2); tris.Add(baseIdx + 3);
            }
            else
            {
                tris.Add(baseIdx); tris.Add(baseIdx + 2); tris.Add(baseIdx + 1);
                tris.Add(baseIdx); tris.Add(baseIdx + 3); tris.Add(baseIdx + 2);
            }
        }

        var mesh = new Mesh();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
