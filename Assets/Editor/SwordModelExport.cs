using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 把 sword_pack.fbx 里拆成 100 多个零件（Relay A / Relay B 两套镜像）的剑
/// 合并成一个可直接 Resources.Load 的网格资产，供左手持握。
///
/// FBX 导入后 root 带 (270,0,0) 旋转和 100 倍缩放，且剑是沿 X 横放的
/// （握把在 +X，刀尖在 -X）。这里统一转成「+Y 为刃方向、握把尾在 y=0」的
/// 剑局部坐标，并按颜色族分 4 个 submesh：glow / blade / metal / grip。
/// </summary>
public static class SwordModelExport
{
    const string Src = "Assets/SourceModels/sword_pack.fbx";
    const string Dst = "Assets/Resources/Weapons/sword_model.asset";

    [MenuItem("Tools/ZombieForest/⑪ 导出左手剑模型")]
    public static void Export()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Src);
        if (prefab == null) { Debug.LogError("[SwordModel] 找不到 " + Src); return; }

        var inst = Object.Instantiate(prefab);
        try
        {
            // world -> 剑局部：绕 Z -90°（worldX -> -Y, worldY -> X）+ 平移
            // 让握把尾落在 y≈0，刀尖到 y≈0.956，X/Z 居中
            const float cy = 0.2686f;   // Relay A 世界包围盒 Y 中心
            const float cx = 0.4780f;   // Relay A 世界 X 最大（握把尾）
            const float cz = -0.0007f;  // Relay A 世界 Z 中心
            var M = Matrix4x4.TRS(new Vector3(-cy, cx, -cz),
                                  Quaternion.Euler(0f, 0f, -90f), Vector3.one);

            var verts = new List<Vector3>[4];
            var norms = new List<Vector3>[4];
            var uvs = new List<Vector2>[4];
            var tris = new List<int>[4];
            for (int g = 0; g < 4; g++)
            {
                verts[g] = new List<Vector3>();
                norms[g] = new List<Vector3>();
                uvs[g] = new List<Vector2>();
                tris[g] = new List<int>();
            }

            int parts = 0, totalTris = 0;
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith("Relay A")) continue;
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var r = mf.GetComponent<Renderer>();
                int group = GroupOf(r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "");

                var X = M * mf.transform.localToWorldMatrix;
                int baseIdx = verts[group].Count;
                var mv = mesh.vertices;
                var mn = mesh.normals;
                var mu = mesh.uv;
                for (int i = 0; i < mv.Length; i++)
                {
                    verts[group].Add(X.MultiplyPoint3x4(mv[i]));
                    norms[group].Add(i < mn.Length ? X.MultiplyVector(mn[i]).normalized : Vector3.up);
                    uvs[group].Add(i < mu.Length ? mu[i] : Vector2.zero);
                }
                var mt = mesh.triangles;
                for (int i = 0; i < mt.Length; i++) tris[group].Add(baseIdx + mt[i]);
                parts++;
                totalTris += mt.Length / 3;
            }

            var outMesh = new Mesh();
            outMesh.name = "SwordModel";
            // 先凑齐顶点数组：各 submesh 用全局索引，顶点总数不能超 65535
            var allV = new List<Vector3>();
            var allN = new List<Vector3>();
            var allU = new List<Vector2>();
            for (int g = 0; g < 4; g++)
            {
                allV.AddRange(verts[g]);
                allN.AddRange(norms[g]);
                allU.AddRange(uvs[g]);
            }
            outMesh.indexFormat = allV.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            outMesh.SetVertices(allV);
            outMesh.SetNormals(allN);
            outMesh.SetUVs(0, allU);
            outMesh.subMeshCount = 4;
            int off = 0;
            for (int g = 0; g < 4; g++)
            {
                var t = new int[tris[g].Count];
                for (int i = 0; i < t.Length; i++) t[i] = tris[g][i] + off;
                outMesh.SetTriangles(t, g);
                off += verts[g].Count;
            }
            outMesh.RecalculateBounds();

            if (!AssetDatabase.IsValidFolder("Assets/Resources/Weapons"))
                AssetDatabase.CreateFolder("Assets/Resources", "Weapons");
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(Dst);
            if (old != null) AssetDatabase.DeleteAsset(Dst);
            AssetDatabase.CreateAsset(outMesh, Dst);
            AssetDatabase.SaveAssets();

            Debug.Log(string.Format(
                "[SwordModel] parts={0} tris={1} verts={2} submeshes={3} bounds center={4} size={5} -> {6}",
                parts, totalTris, allV.Count, outMesh.subMeshCount,
                outMesh.bounds.center.ToString("F3"), outMesh.bounds.size.ToString("F3"), Dst));
            for (int g = 0; g < 4; g++)
                Debug.Log("[SwordModel] group " + g + " verts=" + verts[g].Count + " tris=" + tris[g].Count / 3);
        }
        finally
        {
            Object.DestroyImmediate(inst);
        }
    }

    /// <summary>FBX 材质名 -> 4 个颜色族。名字里的 " | " 被 Unity 换成 " _ "。</summary>
    static int GroupOf(string n)
    {
        if (n.Contains("luminous") || n.Contains("Ion edge") || n.Contains("Ion filament"))
            return 0; // 发光：刀脊 / 离子刃
        if (n.Contains("polished") || n.Contains("smoked") || n.Contains("satin"))
            return 1; // 刀身：抛光刃口 / 烟熏合金 / 钛
        if (n.Contains("phosphate") || n.Contains("Receiver"))
            return 2; // 框架：磷化处理的机匣
        return 3;     // 握把 / 铜导体 / 橄榄绑带 / 电容
    }
}
