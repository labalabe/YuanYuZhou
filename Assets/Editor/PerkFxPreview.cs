using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 编辑模式预览新词条的战斗特效（爆裂弹 / 烈焰 / 冰霜 / 震荡波 / 湮灭射线）：
/// 暗色场景里摆几个"僵尸"替身，手动 Tick 两个特效驱动器并截图，
/// 输出 Builds/Preview/_perkfx_0..5.png（再拼成 new_perks_fx.png）。
/// 菜单：Tools/ZombieForest/⑪ 预览新词条特效。
/// </summary>
public static class PerkFxPreview
{
    const int W = 960, H = 540;
    static Camera _cam;
    static RenderTexture _rt;
    static string Dir = "E:/unityhud/ZombieForestVR/Builds/Preview/";

    [MenuItem("Tools/ZombieForest/⑪ 预览新词条特效")]
    public static void RenderAll()
    {
        var temp = new List<GameObject>();
        _rt = new RenderTexture(W, H, 24);
        _rt.antiAliasing = 1;

        try
        {
            var camGo = new GameObject("PerkFxCam");
            temp.Add(camGo);
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0.75f, 1.62f, -4.6f);
            camGo.transform.LookAt(new Vector3(0.2f, 0.95f, 0.35f));
            _cam = camGo.AddComponent<Camera>();
            _cam.fieldOfView = 56f;
            _cam.nearClipPlane = 0.05f;
            _cam.farClipPlane = 120f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.055f, 0.068f, 0.09f);
            _cam.allowHDR = false;
            _cam.allowMSAA = false;
            _cam.targetTexture = _rt;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            temp.Add(ground);
            ground.transform.position = new Vector3(0f, 0f, 1.5f);
            ground.transform.localScale = new Vector3(4f, 1f, 4f);
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.GetComponent<Renderer>().sharedMaterial = Unlit(new Color(0.075f, 0.085f, 0.10f));

            var spots = new[]
            {
                new Vector3(0.95f, 0f, 0.25f),
                new Vector3(1.55f, 0f, 0.55f),
                new Vector3(-1.05f, 0f, 0.45f),
                new Vector3(-0.30f, 0f, 1.35f),
            };
            var chests = new List<Vector3>();
            for (int i = 0; i < spots.Length; i++)
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                temp.Add(body);
                body.transform.position = spots[i] + Vector3.up * 0.86f;
                body.transform.localScale = new Vector3(0.46f, 0.86f, 0.46f);
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.GetComponent<Renderer>().sharedMaterial = Unlit(new Color(0.16f, 0.21f, 0.16f));
                chests.Add(spots[i] + Vector3.up * 1.15f);
            }

            Vector3 muzzle = new Vector3(0.62f, 1.18f, -1.25f);
            Vector3 blastCenter = new Vector3(0.45f, 1.05f, 0.55f);
            int idx = 0;

            // 1) 爆裂弹：爆心火球 + 内圈，t=0.06
            ClearFx();
            CombatFX.Explosion(blastCenter, 1.6f, CombatFX.ExplosionColor);
            Advance(0.06f);
            Snap(idx++);

            // 2) 爆裂弹：冲击环扩散 + 火花飞散，t=0.17
            ClearFx();
            CombatFX.Explosion(blastCenter, 1.6f, CombatFX.ExplosionColor);
            Advance(0.17f);
            Snap(idx++);

            // 3) 烈焰附魔：僵尸身上火舌，t=0.055
            ClearFx();
            CombatFX.FlamePuff(chests[2], 1.4f);
            Advance(0.055f);
            Snap(idx++);

            // 4) 冰霜弹：冰环 + 冰屑，t=0.05
            ClearFx();
            CombatFX.FrostBurst(chests[0], 1.25f);
            Advance(0.05f);
            Snap(idx++);

            // 5) 震荡波：双层金色冲击环，t=0.12
            ClearFx();
            Vector3 swCenter = new Vector3(0.3f, 1.0f, 0.6f);
            CombatFX.ShockRing(swCenter, 3.2f, CombatFX.ShockColor, 0.13f, 0.42f);
            CombatFX.ShockRing(swCenter, 2.1f, Color.Lerp(CombatFX.ShockColor, Color.white, 0.4f), 0.075f, 0.30f, 0.05f);
            Advance(0.12f);
            Snap(idx++);

            // 6) 湮灭射线：枪口到僵尸的粗激光束 + 末端火花，t=0.045
            ClearFx();
            CombatFX.LaserBeam(muzzle, chests[1], CombatFX.LaserColor, 0.11f, 0.17f);
            LightningFX.MuzzleArc(muzzle, (chests[1] - muzzle).normalized, CombatFX.LaserColor, 1.2f);
            Advance(0.045f);
            Snap(idx++);

            // 7) 弹跳弹：金色电弧在僵尸之间弹跳，t=0.06
            ClearFx();
            Color gold = new Color(1f, 0.82f, 0.35f);
            LightningFX.Arc(chests[0], chests[3], gold, 0.06f, 0.20f, 0f, 0f);
            LightningFX.Arc(chests[3], chests[2], gold, 0.05f, 0.20f, 0f, 0.04f);
            CombatFX.Sparks(chests[3], gold, 4, 2.6f, 0.05f, 0.26f);
            CombatFX.Sparks(chests[2], gold, 4, 2.6f, 0.05f, 0.26f);
            Advance(0.06f);
            Snap(idx++);

            // 8) 时缓力场：紫色双层冲击环，t=0.12
            ClearFx();
            Vector3 tfCenter = new Vector3(0.25f, 1.0f, 0.6f);
            CombatFX.ShockRing(tfCenter, 3.2f, CombatFX.TimeColor, 0.12f, 0.42f);
            CombatFX.ShockRing(tfCenter, 2.1f, Color.Lerp(CombatFX.TimeColor, Color.white, 0.4f), 0.07f, 0.30f, 0.06f);
            Advance(0.12f);
            Snap(idx++);

            // 9) 天火陨石：橙红火球拖着光迹从天而降（即将命中目标僵尸）
            ClearFx();
            Vector3 metTarget = chests[1];
            CombatFX.MeteorFall(metTarget, 6.5f, 0.45f);
            Advance(0.42f);
            Snap(idx++);

            Debug.Log("[PerkFxPreview] rendered " + idx + " frames");
        }
        finally
        {
            for (int i = 0; i < temp.Count; i++)
                if (temp[i] != null) Object.DestroyImmediate(temp[i]);
            if (CombatFXDriver.I != null) Object.DestroyImmediate(CombatFXDriver.I.gameObject);
            if (LightningFXDriver.I != null) Object.DestroyImmediate(LightningFXDriver.I.gameObject);
            RenderTexture.active = null;
            _rt.Release();
            Object.DestroyImmediate(_rt);
        }
    }

    static void ClearFx()
    {
        for (int i = 0; i < 90; i++)
        {
            CombatFXDriver.I.Tick(1f / 60f);
            LightningFXDriver.I.Tick(1f / 60f);
        }
    }

    static void Advance(float seconds)
    {
        int steps = Mathf.Max(1, Mathf.RoundToInt(seconds * 60f));
        for (int i = 0; i < steps; i++)
        {
            CombatFXDriver.I.Tick(1f / 60f);
            LightningFXDriver.I.Tick(1f / 60f);
        }
    }

    static void Snap(int i)
    {
        RenderTexture.active = _rt;
        _cam.Render();
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        System.IO.File.WriteAllBytes(Dir + "_perkfx_" + i + ".png", tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    static Material Unlit(Color c)
    {
        var m = new Material(Shader.Find("Unlit/Color"));
        m.color = c;
        return m;
    }
}
