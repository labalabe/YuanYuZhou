using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 渲染 HUD / 横幅 的预览图，用来确认两件事：
/// 1) 中文字体有没有正确加载（不出现方块）
/// 2) 文字朝向对不对（不是镜像）
/// 复用 ZombieGameManager 里的字号与旋转参数，所以结论可以直接适用于游戏内。
/// </summary>
public static class UiPreview
{
    // 接近 Pico 单眼画面的宽高比（约 0.95），预览构图才和头显里一致
    const int W = 900;
    const int H = 950;

    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.transform.position = new Vector3(0f, 1.6f, 0f);
        cam.transform.rotation = Quaternion.identity;   // 朝 +Z，与游戏内一致
        cam.fieldOfView = 90f;
        cam.nearClipPlane = 0.05f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.07f, 0.09f, 0.10f);

        // HUD：位置/字号/旋转/对齐与 ZombieGameManager.CreateText 保持一致
        MakeText(cam.transform, "HUD", new Vector3(-0.92f, 0.86f, 1.25f), 64, 0.015f,
            "生命 100/100   第 1 层/3\n分数 4360   弹药 30/30\n词条 2   0:47",
            Color.white, TextAnchor.UpperLeft);

        // 横幅
        MakeText(cam.transform, "Banner", new Vector3(1.20f, -1.02f, 1.6f), 80, 0.019f,
            "营地\n选择一张", new Color(1f, 0.85f, 0.3f), TextAnchor.LowerRight);

        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        var outPath = "E:/neat/hands_src/ui_preview.png";
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Debug.Log("[UiPreview] saved " + outPath);
    }

    static void MakeText(Transform cam, string name, Vector3 pos, int fontSize, float charSize,
                         string text, Color color, TextAnchor anchor)
    {
        var go = new GameObject(name);
        go.transform.SetParent(cam, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.identity;   // 与游戏内相同（identity）
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.text = text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = anchor;
        tm.alignment = anchor == TextAnchor.UpperLeft ? TextAlignment.Left
                     : anchor == TextAnchor.LowerRight ? TextAlignment.Right
                     : TextAlignment.Center;
        tm.color = color;
    }
}
