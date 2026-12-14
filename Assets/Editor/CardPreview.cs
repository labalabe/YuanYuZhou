using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>批处理渲染三张强化卡牌的预览图。</summary>
public static class CardPreview
{
    const int Size = 900;

    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.transform.position = new Vector3(0f, 1.62f, 0f);
        cam.transform.LookAt(new Vector3(0f, 1.50f, 1.10f));
        cam.fieldOfView = 70f;
        cam.nearClipPlane = 0.02f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.06f, 0.07f, 0.10f);

        var keyGo = new GameObject("Key");
        var key = keyGo.AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.1f;
        keyGo.transform.rotation = Quaternion.Euler(35f, -25f, 0f);

        var head = new GameObject("Head").transform;
        head.position = cam.transform.position;
        head.rotation = Quaternion.identity;

        var uiGo = new GameObject("CardUI");
        var ui = uiGo.AddComponent<PerkChoiceUI>();
        ui.Head = head;
        ui.LeftHand = null;
        ui.RightHand = null;

        // 固定取三档各一张，顺便验证最长文案是否放得下
        var sample = new System.Collections.Generic.List<Perks.Def>();
        foreach (var id in new[] { PerkId.Pierce, PerkId.AmmoRegen, PerkId.GunOvercharge })
            foreach (var d in Perks.All)
                if (d.Id == id) sample.Add(d);
        ui.ShowPerks(sample);

        var rt = new RenderTexture(Size, Size, 24);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(Size, Size, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        var outPath = "E:/neat/hands_src/card_preview.png";
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Debug.Log("[CardPreview] saved " + outPath);
    }
}
