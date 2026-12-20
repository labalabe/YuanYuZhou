using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 隐藏关卡预览：启动菜单（去掉隐藏关卡卡）+ 双生 BOSS 血量条的三种状态（满血/半血/濒死）。
/// 只用于编辑器出图，不参与打包。
/// </summary>
public static class BossGatePreview
{
    const int W = 900;
    const int H = 950;

    static string Out(string name)
    {
        string dir = "E:/unityhud/ZombieForestVR/Builds/Preview/";
        Directory.CreateDirectory(dir);
        return dir + name;
    }

    public static void RenderAll()
    {
        RenderMenu();
        // 两只 BOSS 总血量 = 60 × 60 × 2 = 7200
        RenderBar("boss_health_bar_full.png", 7200f, 7200f);
        RenderBar("boss_health_bar_half.png", 3600f, 7200f);
        RenderBar("boss_health_bar_low.png", 900f, 7200f);
        RenderBackpack("backpack_icon.png", false);
        RenderBackpack("backpack_open.png", true);
        Debug.Log("[BossGatePreview] done");
    }

    static Camera NewCam()
    {
        // 每次新建空场景，自动清掉上一次预览留下的世界物体
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.transform.position = new Vector3(0f, 1.6f, 0f);
        cam.transform.rotation = Quaternion.identity;   // 朝 +Z，与游戏内相机一致
        cam.fieldOfView = 90f;
        cam.nearClipPlane = 0.05f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.055f, 0.065f, 0.095f);
        return cam;
    }

    static void RenderMenu()
    {
        var cam = NewCam();
        var go = new GameObject("StartupMenu");
        var menu = go.AddComponent<StartupMenu>();
        menu.Head = cam.transform;
        // 编辑模式不跑 Start，手动反射调用搭建面板
        typeof(StartupMenu).GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(menu, null);
        Render(cam, "boss_gate_menu.png");
    }

    static void RenderBar(string file, float remaining, float total)
    {
        var cam = NewCam();
        var bar = BossHealthBar.Create(cam.transform);
        bar.Set(remaining, total);
        Render(cam, file);
    }

    static void RenderBackpack(string file, bool expanded)
    {
        var cam = NewCam();
        cam.fieldOfView = 120f;   // 背包偏左，广角才能把图标+展开面板一起拍全
        var go = new GameObject("Backpack");
        var bp = go.AddComponent<BackpackUI>();
        bp.Head = cam.transform;
        bp.Show();
        // 编辑模式不跑 Update/Layout，反射摆位；展开时再 Toggle 搭出面板
        typeof(BackpackUI).GetMethod("Layout", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(bp, null);
        if (expanded) bp.Toggle();
        Render(cam, file);
    }

    static void Render(Camera cam, string file)
    {
        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        File.WriteAllBytes(Out(file), tex.EncodeToPNG());
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Debug.Log("[BossGatePreview] saved " + Out(file));
    }
}
