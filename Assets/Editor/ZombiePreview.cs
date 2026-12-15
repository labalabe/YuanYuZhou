using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 三种僵尸的外观预览：并排站三个，用正交侧前方视角渲染。
/// Init 是公开的，直接传 null 的玩家/管理器即可——编辑模式下 Update 不跑，
/// 不会因为空引用出问题。
/// </summary>
public static class ZombiePreview
{
    const int W = 1100;
    const int H = 620;

    [MenuItem("Tools/ZombieForest/⑦ 渲染僵尸类型预览")]
    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.36f, 0.32f);

        var keyGo = new GameObject("Key");
        var key = keyGo.AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 0.95f;
        key.color = new Color(1f, 0.95f, 0.84f);
        keyGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

        // 相机先建好
        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.10f, 0.11f, 0.12f);
        cam.transform.position = new Vector3(0.6f, 1.4f, -3.2f);
        cam.transform.LookAt(new Vector3(0f, 0.65f, 0f));

        var types = new[] { ZombieType.Ranger, ZombieType.Lumberjack, ZombieType.Hiker };
        var zombies = new Zombie[types.Length];
        for (int i = 0; i < types.Length; i++)
        {
            var go = new GameObject("Z_" + types[i]);
            var z = go.AddComponent<Zombie>();
            z.Init(null, cam.transform, 1f, 60f, new Vector3((i - 1) * 0.95f, 0f, 0f), types[i]);
            zombies[i] = z;
        }
        // 编辑模式下 Update 不跑，手动让 3D 模型正面（+Z）朝向相机
        for (int i = 0; i < zombies.Length; i++)
            zombies[i].transform.LookAt(new Vector3(cam.transform.position.x,
                zombies[i].transform.position.y, cam.transform.position.z));

        var b = ComputeBounds();
        cam.orthographicSize = Mathf.Max(b.extents.y * 1.25f, b.extents.x / ((float)W / H) * 1.15f);

        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        var path = "E:/unityhud/ZombieForestVR/Builds/Preview/zombie_types_3d.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Debug.Log("[ZombiePreview] saved " + path);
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
