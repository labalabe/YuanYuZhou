using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 批处理下渲染手柄模型预览，用于确认朝向与材质。
/// 用法：Unity.exe -batchMode -projectPath <proj> -executeMethod HandPreview.Render -quit
/// </summary>
public static class HandPreview
{
    const int Size = 720;

    public static void Render()
    {
        // 三个候选朝向，选出最自然的一个
        Shoot(new Vector3(-90f, 0f, 0f), "rot_a.png");
        Shoot(new Vector3(-90f, 0f, 90f), "rot_b.png");
        Shoot(new Vector3(0f, 0f, 0f), "rot_c.png");
        Debug.Log("[HandPreview] all done");
    }

    static void Shoot(Vector3 euler, string fileName)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("PreviewCam");
        var cam = camGo.AddComponent<Camera>();
        cam.transform.position = new Vector3(0f, 1.62f, 0.05f);
        cam.transform.LookAt(new Vector3(0f, 1.22f, 0.40f));
        cam.fieldOfView = 70f;
        cam.nearClipPlane = 0.02f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.12f, 0.13f, 0.16f);

        var keyGo = new GameObject("Key");
        var key = keyGo.AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.25f;
        keyGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        var fillGo = new GameObject("Fill");
        var fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.55f;
        fillGo.transform.rotation = Quaternion.Euler(15f, 150f, 0f);

        Spawn("Hands/XRControllerLeft", new Vector3(-0.20f, 1.20f, 0.40f), euler);
        Spawn("Hands/XRControllerRight", new Vector3(0.20f, 1.20f, 0.40f), euler);

        var rt = new RenderTexture(Size, Size, 24);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(Size, Size, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        File.WriteAllBytes("E:/neat/hands_src/" + fileName, tex.EncodeToPNG());
        Debug.Log("[HandPreview] " + fileName + " rot=" + euler);
    }

    static void Spawn(string path, Vector3 pos, Vector3 euler)
    {
        var prefab = Resources.Load<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError("[HandPreview] missing: " + path);
            return;
        }
        var go = (GameObject)Object.Instantiate(prefab);
        go.name = Path.GetFileName(path);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(euler);
        ApplyMaterials(go);
    }

    /// <summary>FBX 没带材质，按部件名给一套深色手柄配色。</summary>
    static void ApplyMaterials(GameObject go)
    {
        var shell = MakeMat(new Color(0.13f, 0.14f, 0.16f), 0.30f, 0.45f);
        var btn = MakeMat(new Color(0.58f, 0.60f, 0.64f), 0.15f, 0.62f);
        var stick = MakeMat(new Color(0.055f, 0.055f, 0.065f), 0.0f, 0.78f);

        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var n = r.gameObject.name;
            if (n.StartsWith("Button") || n == "Trigger" || n == "Bumper")
                r.sharedMaterial = btn;
            else if (n.StartsWith("ThumbStick"))
                r.sharedMaterial = stick;
            else
                r.sharedMaterial = shell;
        }
    }

    static Material MakeMat(Color c, float metallic, float gloss)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Glossiness", gloss);
        return m;
    }
}
