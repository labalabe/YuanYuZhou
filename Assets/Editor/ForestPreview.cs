using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 森林外观预览：在编辑模式下跑一遍 ForestBuilder，然后手动触发一次实例化绘制，
/// 用相机渲成 PNG。改植被/地表后先看这张图，比打包装机快得多。
/// </summary>
public static class ForestPreview
{
    const int W = 1280;
    const int H = 720;

    [MenuItem("Tools/ZombieForest/⑥ 渲染森林预览")]
    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        ForestBuilder.Build();

        // 实例化绘制要手动触发（编辑模式下 MonoBehaviour.Update 不跑）
        var inst = Object.FindObjectOfType<InstancedFoliage>();
        if (inst != null) inst.DrawNow();

        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 70f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 300f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.56f, 0.68f, 0.62f);

        // 光照/雾直接用 ForestBuilder.SetupEnvironment 设好的，预览才和游戏内一致
        // 站在中心空地往树多的方向看
        cam.transform.position = new Vector3(0f, 1.6f, 0f);
        cam.transform.LookAt(new Vector3(9f, 1.4f, 11f));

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

        var path = "E:/neat/hands_src/forest_preview.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Debug.Log("[ForestPreview] saved " + path);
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

        var inst = Object.FindObjectOfType<InstancedFoliage>();
        if (inst != null) inst.DrawNow();

        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 400f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.56f, 0.68f, 0.62f);

        cam.transform.position = new Vector3(-2.5f, 2.6f, -3.5f);
        cam.transform.LookAt(new Vector3(15f, 1.6f, 24f));

        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();
        if (inst != null) inst.DrawNow();
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        var path = "E:/neat/hands_src/forest_preview_wide.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Debug.Log("[ForestPreview] saved " + path);
    }
}
