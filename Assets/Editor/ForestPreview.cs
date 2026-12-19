using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 森林外观预览：在编辑模式下跑一遍 ForestBuilder，然后手动触发一次实例化绘制，
/// 用相机渲成 PNG（带落日天空盒、雾和暖色光照）。改植被/地表后先看这张图，比打包装机快得多。
/// </summary>
public static class ForestPreview
{
    const int W = 1280;
    const int H = 720;

    static string PreviewPath(string fileName)
    {
        string dir = Path.Combine(Application.dataPath, "../Builds/Preview");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, fileName);
    }

    static Camera MakeCamera(Vector3 pos, Vector3 lookAt, float fov)
    {
        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 300f;
        // 天空盒/雾/光照都用 ForestBuilder.SetupEnvironment 设好的，预览才和游戏内一致
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.transform.position = pos;
        cam.transform.LookAt(lookAt);
        return cam;
    }

    static void Capture(Camera cam, string path)
    {
        var inst = Object.FindObjectOfType<InstancedFoliage>();
        if (inst != null) inst.DrawNow();

        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();
        // 植被是 DrawMeshInstanced 画的，需要再补一帧让相机把它也画进去
        if (inst != null) inst.DrawNow();
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        File.WriteAllBytes(path, tex.EncodeToPNG());
        Debug.Log("[ForestPreview] saved " + path);
    }

    [MenuItem("Tools/ZombieForest/⑥ 渲染森林预览")]
    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        ForestBuilder.Build();

        // 站在空地中央，顺着林道往落日方向看（VR 玩家眼高 1.6m）
        var cam = MakeCamera(new Vector3(0f, 1.65f, -1.5f), new Vector3(0.4f, 2.4f, 12f), 70f);
        Capture(cam, PreviewPath("forest_sunset.png"));
    }

    /// <summary>
    /// 远景机位：站得高一点、往林子深处看，用来做封面 / 结束页的背景块。
    /// 与 Render() 用同一套 ForestBuilder 与光照，只是机位不同。
    /// </summary>
    [MenuItem("Tools/ZombieForest/⑥b 渲染森林远景")]
    public static void RenderWide()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        ForestBuilder.Build();

        var cam = MakeCamera(new Vector3(-1.6f, 2.4f, -3.2f), new Vector3(0.6f, 2.8f, 18f), 62f);
        Capture(cam, PreviewPath("forest_sunset_wide.png"));
    }
}
