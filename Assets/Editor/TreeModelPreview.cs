using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 检查导入的松树模型：渲三个正交视角，日志里打印包围盒。
/// 输出到 Builds/Preview/pine_tree_{front,side,top}.png。
/// </summary>
public static class TreeModelPreview
{
    const int W = 700;
    const int H = 700;

    [MenuItem("Tools/ZombieForest/⑧ 检查树模型")]
    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var prefab = Resources.Load<GameObject>("Tree/pine_tree");
        if (prefab == null)
        {
            Debug.LogError("[TreeModel] 没找到 Resources/Tree/pine_tree");
            return;
        }

        var inst = Object.Instantiate(prefab);
        inst.transform.position = Vector3.zero;
        inst.transform.rotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;

        var albedo = Resources.Load<Texture2D>("Tree/pine_albedo");
        var mat = new Material(Shader.Find("Standard"));
        if (albedo != null)
        {
            mat.mainTexture = albedo;
            mat.color = new Color(0.96f, 0.95f, 0.90f);
            mat.SetFloat("_Glossiness", 0.04f);
        }
        else
        {
            mat.color = new Color(0.42f, 0.44f, 0.26f);
        }
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        var b = ComputeBounds();
        var meshFilter = inst.GetComponentInChildren<MeshFilter>();
        int tris = meshFilter != null && meshFilter.sharedMesh != null
            ? meshFilter.sharedMesh.triangles.Length / 3 : -1;
        Debug.Log(string.Format("[TreeModel] bounds center={0} size={1} tris={2}",
            b.center.ToString("F3"), b.size.ToString("F3"), tris));

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.42f, 0.34f);

        var keyGo = new GameObject("Key");
        var key = keyGo.AddComponent<Light>();
        key.type = LightType.Directional;
        key.color = new Color(1f, 0.78f, 0.52f);
        key.intensity = 1.15f;
        keyGo.transform.rotation = Quaternion.Euler(35f, 150f, 0f);

        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.93f, 0.72f, 0.55f);
        cam.orthographicSize = Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * 1.15f;

        string[] names = { "front_negZ", "side_posX", "top_posY" };
        Vector3[] dirs =
        {
            new Vector3(0f, 0f, -1f),
            new Vector3(1f, 0f, 0f),
            new Vector3(0f, 1f, 0f),
        };

        string dir = Path.Combine(Application.dataPath, "../Builds/Preview");
        Directory.CreateDirectory(dir);
        for (int i = 0; i < 3; i++)
        {
            cam.transform.position = b.center + dirs[i] * (b.extents.magnitude * 3f + 2f);
            cam.transform.LookAt(b.center);
            Save(cam, Path.Combine(dir, "pine_tree_" + names[i] + ".png"));
        }

        Debug.Log("[TreeModel] saved 3 views");
    }

    static void Save(Camera cam, string path)
    {
        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
    }

    static Bounds ComputeBounds()
    {
        var renderers = Object.FindObjectsOfType<Renderer>();
        bool has = false;
        var b = new Bounds(Vector3.zero, Vector3.zero);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (!has) { b = renderers[i].bounds; has = true; }
            else b.Encapsulate(renderers[i].bounds);
        }
        return b;
    }
}
