using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 僵尸步态预览：把 6 个步行相位排成一条拼图（侧视 + 3/4 视角），
/// 用与游戏内相同的 ZombieRig 权重烘焙与 ZombieWalk 着色器渲染。
/// 输出 Builds/Preview/zombie_walk_{ranger|lumberjack|hiker}_{side|34}.png
/// </summary>
public static class ZombieWalkPreview
{
    static readonly string[] FileNames = { "zombie_low_new", "zombie_big", "zombie_small" };
    static readonly string[] Labels = { "ranger", "lumberjack", "hiker" };

    [MenuItem("Tools/ZombieForest/⑨b 渲染僵尸步态")]
    public static void RenderAll()
    {
        for (int ti = 0; ti < 3; ti++) RenderType(ti);
        Debug.Log("[ZombieWalkPreview] done");
    }

    static void RenderType(int ti)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var prefab = Resources.Load<GameObject>("Zombie/" + FileNames[ti]);
        var mf = prefab.GetComponentInChildren<MeshFilter>();
        var rigged = ZombieRig.Bake(mf.sharedMesh, ti, out ZombieRig.RigParams rp);

        var mat = new Material(Shader.Find("ZombieForest/ZombieWalk"));
        mat.mainTexture = Resources.Load<Texture2D>("Zombie/zombie_new_albedo");
        mat.color = Color.white;
        mat.SetFloat("_HipY", rp.hipY);
        mat.SetFloat("_KneeY", rp.kneeY);
        mat.SetFloat("_HipZ", rp.hipZ);
        mat.SetFloat("_LegLen", rp.legLen);
        mat.SetFloat("_ShoulderY", rp.shoulderY);
        mat.SetFloat("_ShoulderZ", rp.shoulderZ);

        SetupStage();

        // 单个地面板，便于检查脚是否贴地
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.name = "Ground";
        ground.transform.position = new Vector3(0f, -0.05f, 0f);
        ground.transform.localScale = new Vector3(7f, 0.1f, 7f);
        RuntimeUtil.Kill(ground.GetComponent<Collider>());
        var gm = new Material(Shader.Find("Standard"));
        gm.color = new Color(0.32f, 0.30f, 0.24f);
        gm.SetFloat("_Glossiness", 0f);
        ground.GetComponent<Renderer>().sharedMaterial = gm;

        string dir = Path.Combine(Application.dataPath, "../Builds/Preview");
        Directory.CreateDirectory(dir);

        // ---- 侧视：沿 Z 轴排 6 个相位，相机在 +X 侧 ----
        var sideRoot = new GameObject("SideSheet");
        for (int i = 0; i < 6; i++)
        {
            float phase = i * Mathf.PI * 2f / 6f;
            var go = MakeZombie(rigged, mat, phase, 1f, 0.42f);
            go.transform.SetParent(sideRoot.transform, false);
            go.transform.position = new Vector3(0f, 0f, (i - 2.5f) * 0.95f);
        }
        var sideCam = MakeCamera(new Vector3(10f, 0.95f, 0f), new Vector3(0f, 0.95f, 0f), true, 1.05f, 45f);
        Capture(sideCam, 1600, 560, Path.Combine(dir, "zombie_walk_" + Labels[ti] + "_side.png"));
        Object.DestroyImmediate(sideRoot);
        Object.DestroyImmediate(sideCam.gameObject);

        // ---- 3/4 视角：沿 X 轴排 6 个相位 ----
        var qRoot = new GameObject("QuarterSheet");
        for (int i = 0; i < 6; i++)
        {
            float phase = i * Mathf.PI * 2f / 6f;
            var go = MakeZombie(rigged, mat, phase, 1f, 0.42f);
            go.transform.SetParent(qRoot.transform, false);
            go.transform.position = new Vector3((i - 2.5f) * 0.88f, 0f, 0f);
        }
        var qCam = MakeCamera(new Vector3(3.4f, 2.3f, 6.8f), new Vector3(0f, 0.9f, 0f), false, 0f, 21f);
        Capture(qCam, 1600, 640, Path.Combine(dir, "zombie_walk_" + Labels[ti] + "_34.png"));
        Object.DestroyImmediate(qRoot);
        Object.DestroyImmediate(qCam.gameObject);
    }

    static GameObject MakeZombie(Mesh mesh, Material mat, float phase, float amt, float stride)
    {
        var go = new GameObject("Z");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var block = new MaterialPropertyBlock();
        block.SetFloat("_WalkPhase", phase);
        block.SetFloat("_WalkAmt", amt);
        block.SetFloat("_StrideAngle", stride);
        mr.SetPropertyBlock(block);
        return go;
    }

    static void SetupStage()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.58f, 0.52f, 0.48f);
        RenderSettings.fog = false;
        RenderSettings.skybox = null;

        var keyGo = new GameObject("Key");
        var key = keyGo.AddComponent<Light>();
        key.type = LightType.Directional;
        key.color = new Color(1f, 0.88f, 0.72f);
        key.intensity = 1.15f;
        key.shadows = LightShadows.None;
        keyGo.transform.rotation = Quaternion.Euler(35f, 160f, 0f);

        var fillGo = new GameObject("Fill");
        var fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.color = new Color(0.75f, 0.82f, 0.95f);
        fill.intensity = 0.35f;
        fill.shadows = LightShadows.None;
        fillGo.transform.rotation = Quaternion.Euler(20f, -60f, 0f);
    }

    static Camera MakeCamera(Vector3 pos, Vector3 lookAt, bool ortho, float orthoSize, float fov)
    {
        var camGo = new GameObject("Cam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.30f, 0.29f, 0.27f);
        cam.orthographic = ortho;
        if (ortho) cam.orthographicSize = orthoSize;
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 100f;
        cam.transform.position = pos;
        cam.transform.LookAt(lookAt);
        return cam;
    }

    static void Capture(Camera cam, int w, int h, string path)
    {
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Debug.Log("[ZombieWalkPreview] saved " + path);
    }
}
