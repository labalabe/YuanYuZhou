using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>检查合并后的左手剑网格：三视图 + 4 组材质上色。</summary>
public static class SwordModelPreview
{
    const int W = 700, H = 700;

    [MenuItem("Tools/ZombieForest/⑫ 检查左手剑模型")]
    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var mesh = Resources.Load<Mesh>("Weapons/sword_model");
        if (mesh == null) { Debug.LogError("[SwordModel] 没有 sword_model.asset"); return; }

        var go = new GameObject("SwordModel");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = SwordWeapon.SwordMaterials(Perks.IsEnergyBlade, Perks.IsRiftBlade);

        var b = mesh.bounds;
        Debug.Log("[SwordModel] bounds center=" + b.center.ToString("F3") +
                  " size=" + b.size.ToString("F3") + " tris=" + (mesh.triangles.Length / 3) +
                  " submeshes=" + mesh.subMeshCount);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.32f, 0.36f, 0.36f);
        var keyGo = new GameObject("Key");
        var key = keyGo.AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.15f;
        keyGo.transform.rotation = Quaternion.Euler(35f, 30f, 0f);

        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.14f, 0.15f, 0.17f);
        cam.orthographicSize = Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * 1.12f;

        string[] names = { "side_posX", "front_negZ", "top_posY" };
        Vector3[] dirs = { Vector3.right, Vector3.back, Vector3.up };
        for (int i = 0; i < 3; i++)
        {
            cam.transform.position = b.center + dirs[i] * 2f;
            cam.transform.LookAt(b.center);
            Save(cam, "E:/neat/hands_src/sword_model_" + names[i] + ".png");
        }

        // 第一视角：完全复刻游戏里的挂法，看玩家低头时左手到底长什么样
        var hand = new GameObject("Left Hand");
        hand.transform.position = new Vector3(-0.26f, -0.38f, 0.34f);
        var root = new GameObject("Sword");
        root.transform.SetParent(hand.transform, false);
        root.transform.localPosition = new Vector3(0f, 0f, 0.12f);
        root.transform.localRotation = Quaternion.Euler(68f, 0f, 0f);
        var held = new GameObject("Sword Model");
        held.transform.SetParent(root.transform, false);
        held.AddComponent<MeshFilter>().sharedMesh = mesh;
        held.AddComponent<MeshRenderer>().sharedMaterials = SwordWeapon.SwordMaterials(false, false);
        float s = 0.82f / b.size.y;
        held.transform.localScale = Vector3.one * s;
        held.transform.localPosition = new Vector3(0f, -0.12f * s, 0f);

        var eye = new GameObject("Eye");
        var eyeCam = eye.AddComponent<Camera>();
        eyeCam.clearFlags = CameraClearFlags.SolidColor;
        eyeCam.backgroundColor = new Color(0.10f, 0.12f, 0.13f);
        eyeCam.fieldOfView = 70f;
        eyeCam.nearClipPlane = 0.03f;
        eye.transform.position = Vector3.zero;
        eye.transform.rotation = Quaternion.Euler(20f, 0f, 0f); // 略微低头看手
        Save(eyeCam, "E:/neat/hands_src/sword_model_inhand.png");

        Debug.Log("[SwordModel] saved 4 views");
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
}
