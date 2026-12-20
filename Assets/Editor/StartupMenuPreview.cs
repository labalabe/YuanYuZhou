using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 启动菜单改版预览：模式选择 / 联机 / 房间码 / 连接失败 四页出图。只用于编辑器，不参与打包。
/// </summary>
public static class StartupMenuPreview
{
    const int W = 900;
    const int H = 950;

    public static void RenderAll()
    {
        string[] pages = { "Mode", "Coop", "Code", "Failed" };
        string[] files = { "startup_menu_v2.png", "startup_coop_v2.png", "startup_code_v2.png", "startup_failed_v2.png" };
        for (int i = 0; i < pages.Length; i++) RenderPage(pages[i], files[i]);
        Debug.Log("[StartupMenuPreview] done");
    }

    static void RenderPage(string pageName, string file)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.transform.position = new Vector3(0f, 1.6f, 0f);
        cam.transform.rotation = Quaternion.identity;
        cam.fieldOfView = 90f;
        cam.nearClipPlane = 0.05f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.055f, 0.065f, 0.095f);

        var go = new GameObject("StartupMenu");
        var menu = go.AddComponent<StartupMenu>();
        menu.Head = cam.transform;
        var t = typeof(StartupMenu);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        // 编辑模式不跑 Start，手动反射调用搭建面板
        t.GetMethod("Start", flags).Invoke(menu, null);
        // 切到目标页面（Show 是私有方法，Page 是私有嵌套枚举）
        var pageType = t.GetNestedType("Page", BindingFlags.NonPublic);
        object pageVal = Enum.Parse(pageType, pageName);
        t.GetMethod("Show", flags).Invoke(menu, new object[] { pageVal });

        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        string dir = "E:/unityhud/ZombieForestVR/Builds/Preview/";
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(dir + file, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
    }
}
