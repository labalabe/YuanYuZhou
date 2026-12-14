using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 武器进化外观预览：同一件武器在「原始 / 进化 A / 进化 B」三种状态下的对比图。
/// 武器构建方法是私有的，这里用反射调用，避免为了预览在运行时代码里开口子。
/// 注意：Perks 是静态状态，渲染前每个状态都要 Reset，否则会串档。
/// </summary>
public static class WeaponPreview
{
    // 枪是竖排（三把叠起来），用偏方的画幅；刀是横排，用宽画幅

    [MenuItem("Tools/ZombieForest/⑤ 渲染武器进化预览")]
    public static void Render()
    {
        RenderSet(true, "E:/neat/hands_src/weapons_gun.png", 900, 760);
        RenderSet(false, "E:/neat/hands_src/weapons_sword.png", 1100, 620);
        Perks.Reset();
        Debug.Log("[WeaponPreview] done");
    }

    static void RenderSet(bool gun, string outPath, int W, int H)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.07f, 0.08f, 0.10f);
        cam.orthographic = true;   // 正交：三件武器等比例并排，方便比较轮廓

        // 环境光对齐游戏内 ForestBuilder.SetupEnvironment 的设定，否则深色贴图会显得发黑
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.30f, 0.36f, 0.32f);

        var keyGo = new GameObject("Key");
        var key = keyGo.AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.05f;
        keyGo.transform.rotation = Quaternion.Euler(30f, -35f, 0f);

        var rimGo = new GameObject("Rim");
        var rim = rimGo.AddComponent<Light>();
        rim.type = LightType.Directional;
        rim.intensity = 0.5f;
        rim.color = new Color(0.7f, 0.85f, 1f);
        rimGo.transform.rotation = Quaternion.Euler(15f, 150f, 0f);

        for (int i = 0; i < 3; i++)
        {
            Perks.Reset();
            if (gun)
            {
                if (i == 1) Perks.Add(PerkId.GunOvercharge);
                if (i == 2) Perks.Add(PerkId.GunPlasma);
            }
            else
            {
                if (i == 1) Perks.Add(PerkId.SwordEnergy);
                if (i == 2) Perks.Add(PerkId.SwordRift);
            }

            var handGo = new GameObject("Hand" + i);
            var hand = handGo.transform;
            if (gun)
            {
                // 竖排；并把枪身自带的 -8° 持握俯仰抵消掉，侧视时是水平的产品图
                hand.position = new Vector3(0f, 1.40f + (1 - i) * 0.28f, 0.16f);
                hand.rotation = Quaternion.Euler(8f, 0f, 0f);
            }
            else
            {
                hand.position = new Vector3((i - 1) * 0.62f, 1.34f, 0f);
                // 抵消 _swordRoot 的 68° 持握俯仰，侧视时剑身竖直不缩短
                hand.rotation = Quaternion.Euler(-68f, 0f, 0f);
            }

            if (gun)
            {
                var r = handGo.AddComponent<RifleWeapon>();
                r.Hand = hand;
                Invoke(r, "ApplyKindStats");
                Invoke(r, "BuildRifle");
            }
            else
            {
                var s = handGo.AddComponent<SwordWeapon>();
                s.Hand = hand;
                Invoke(s, "ApplyKind");
                Invoke(s, "BuildSword");
            }
        }

        // 按实际包围盒取景：手调坐标总会偏，这里让三件武器自动铺满画面
        var b = ComputeBounds();
        Vector3 dir = gun ? Vector3.right : Vector3.back;
        cam.transform.position = b.center + dir * 2f;
        cam.transform.LookAt(b.center);
        float aspect = (float)W / H;
        cam.orthographicSize = Mathf.Max(b.extents.y, b.extents.z / aspect, b.extents.x / aspect) * 1.12f;

        var rt = new RenderTexture(W, H, 24);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Debug.Log("[WeaponPreview] saved " + outPath);
    }

    /// <summary>场景中所有渲染体的合并包围盒，用来取景。</summary>
    static Bounds ComputeBounds()
    {
        var renderers = Object.FindObjectsOfType<Renderer>();
        bool has = false;
        var b = new Bounds(Vector3.zero, Vector3.zero);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] is TrailRenderer || renderers[i] is LineRenderer) continue;
            if (!has) { b = renderers[i].bounds; has = true; }
            else b.Encapsulate(renderers[i].bounds);
        }
        return b;
    }

    static void Invoke(object target, string method)
    {
        var m = target.GetType().GetMethod(method,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (m == null)
        {
            Debug.LogWarning("[WeaponPreview] 找不到方法 " + method);
            return;
        }
        m.Invoke(target, null);
    }
}
