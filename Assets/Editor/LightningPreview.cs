using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 编辑模式预览闪电 / 放电连锁特效：暗色场景里摆几个"僵尸"替身，
/// 触发等离子爆裂与连锁词条的放电，按帧手动推进 LightningFXDriver.Tick 并截图，
/// 输出 Builds/Preview/_lightning_0..5.png（再由脚本拼成 lightning_chain.png）。
/// 菜单：Tools/ZombieForest/⑩ 预览闪电放电特效。
/// </summary>
public static class LightningPreview
{
    const int W = 960, H = 540;

    [MenuItem("Tools/ZombieForest/⑩ 预览闪电放电特效")]
    public static void RenderAll()
    {
        var temp = new List<GameObject>();
        RenderTexture rt = new RenderTexture(W, H, 24);
        rt.antiAliasing = 1;

        try
        {
            var camGo = new GameObject("LightningPreviewCam");
            temp.Add(camGo);
            camGo.transform.position = new Vector3(0.75f, 1.62f, -4.6f);
            camGo.transform.LookAt(new Vector3(0.2f, 0.95f, 0.35f));
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 56f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.055f, 0.068f, 0.09f);
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = rt;

            // 暗色地面（无光照，避免依赖场景灯光）
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            temp.Add(ground);
            ground.name = "Preview Ground";
            ground.transform.position = new Vector3(0f, 0f, 1.5f);
            ground.transform.localScale = new Vector3(4f, 1f, 4f);
            var gcol = ground.GetComponent<Collider>();
            if (gcol != null) Object.DestroyImmediate(gcol);
            ground.GetComponent<Renderer>().sharedMaterial = Unlit(new Color(0.075f, 0.085f, 0.10f));

            // 僵尸替身（胶囊），返回胸口位置
            var spots = new[]
            {
                new Vector3(0.95f, 0f, 0.25f),
                new Vector3(1.55f, 0f, 0.55f),
                new Vector3(-1.05f, 0f, 0.45f),
                new Vector3(-0.30f, 0f, 1.35f),
                new Vector3(-2.05f, 0f, 0.95f),
            };
            var chests = new List<Vector3>();
            for (int i = 0; i < spots.Length; i++)
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                temp.Add(body);
                body.name = "Preview Zombie " + i;
                body.transform.position = spots[i] + Vector3.up * 0.86f;
                body.transform.localScale = new Vector3(0.46f, 0.86f, 0.46f);
                var c = body.GetComponent<Collider>();
                if (c != null) Object.DestroyImmediate(c);
                body.GetComponent<Renderer>().sharedMaterial = Unlit(new Color(0.16f, 0.21f, 0.16f));
                chests.Add(spots[i] + Vector3.up * 1.15f);
            }

            // 枪口（画面右下，模拟第一人称持枪）
            Vector3 muzzle = new Vector3(0.62f, 1.18f, -1.25f);
            Vector3 center = new Vector3(0.05f, 1.05f, 0.10f);
            Vector3 camPos = camGo.transform.position;
            int idx = 0;

            System.Action<int> snap = (i) =>
            {
                RenderTexture.active = rt;
                cam.Render();
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                System.IO.File.WriteAllBytes(
                    "E:/unityhud/ZombieForestVR/Builds/Preview/_lightning_" + i + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            };

            // ---------------- 上排：等离子炮命中 → 爆裂电环 + 放射电花 + 闪电连锁 ----------------
            var blastTargets = new List<Vector3> { chests[0], chests[1], chests[2], chests[3] };
            LightningFX.Arc(muzzle, center, LightningFX.PlasmaColor, 0.085f, 0.13f, 0f, 0f);
            LightningFX.MuzzleArc(muzzle, (center - muzzle).normalized, LightningFX.PlasmaColor, 1.35f);
            LightningFX.PlasmaBlast(center, 1.8f, blastTargets, camPos, LightningFX.PlasmaColor);

            float[] marksA = { 0.045f, 0.115f, 0.195f };
            float t = 0f;
            snap(idx++);
            for (int m = 0; m < marksA.Length; m++)
            {
                while (t < marksA[m])
                {
                    LightningFXDriver.I.Tick(1f / 60f);
                    t += 1f / 60f;
                }
                snap(idx++);
            }
            // 等特效全部结束回收
            for (int i = 0; i < 30; i++) { LightningFXDriver.I.Tick(1f / 60f); t += 1f / 60f; }

            // ---------------- 下排：连锁词条击杀放电 + 待机枪口噼啪电弧 ----------------
            var chainTargets = new List<Vector3> { chests[0], chests[1], chests[3] };
            LightningFX.Chain(chests[2], chainTargets, LightningFX.ChainColor, 0.082f, 0.24f, 0.055f);
            LightningFX.MuzzleArc(muzzle, (center - muzzle).normalized, LightningFX.ChainColor, 0.62f);

            float[] marksB = { 0.055f, 0.135f, 0.225f };
            t = 0f;
            for (int m = 0; m < marksB.Length; m++)
            {
                while (t < marksB[m])
                {
                    if (t > 0.11f && t < 0.11f + 1f / 60f)
                        LightningFX.MuzzleArc(muzzle, (center - muzzle).normalized, LightningFX.ChainColor, 0.62f);
                    LightningFXDriver.I.Tick(1f / 60f);
                    t += 1f / 60f;
                }
                snap(idx++);
            }

            Debug.Log("[LightningPreview] rendered " + idx + " frames");
        }
        finally
        {
            for (int i = 0; i < temp.Count; i++)
                if (temp[i] != null) Object.DestroyImmediate(temp[i]);
            if (LightningFXDriver.I != null)
                Object.DestroyImmediate(LightningFXDriver.I.gameObject);
            RenderTexture.active = null;
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }

    static Material Unlit(Color c)
    {
        var m = new Material(Shader.Find("Unlit/Color"));
        m.color = c;
        return m;
    }
}
