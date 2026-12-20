using UnityEngine;

/// <summary>
/// 第一人称玩家身体：低头能看到自己的躯干和腿（腰以下裁剪模型，无头无手臂），
/// 平视时完全不挡视野。挂在头显相机下，跟随头部偏航与位置，脚底贴地。
/// 只做视觉，无碰撞体、不投影，不参与联机同步（队友由 CoopAvatars 显示）。
/// </summary>
public class FirstPersonBody : MonoBehaviour
{
    static FirstPersonBody _instance;
    Transform _cam;
    Transform _body;
    Material _material;

    // 第一人称身体保持原始尺寸：脚底贴地时胸口(1.52m)正好在眼高(1.6m)下方，
    // 低头即可看到躯干与腿；不需要按队友身高缩放。
    const float ModelScale = 1f;
    // 用 shader 逐片元裁掉上胸以上（避免改几何产生破面）。
    // 留到 1.15m，与 1.6m 眼高相距 0.45m，低头时胸口不会贴脸糊满视野。
    const float ClipY = 1.15f;
    // 低头超过该角度才显示身体，平视时隐藏，避免挡视野。
    const float ShowPitch = 18f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (_instance != null) return;
        var go = new GameObject("FirstPersonBody");
        _instance = go.AddComponent<FirstPersonBody>();
        DontDestroyOnLoad(go);
    }

    void Start()
    {
        var prefab = Resources.Load<GameObject>("Player/player_model_full");
        if (prefab == null) { Debug.LogWarning("[FirstPersonBody] 缺少 player_model_full 模型"); return; }

        var model = (Transform)Instantiate(prefab.transform, transform, false);
        model.name = "Body";
        // 身体贴合自身：脚底在头显正下方略前，低头看到的是「自己的」躯干和腿，
        // 而不是飘在身前 0.6m 像另一个人。FPVBodyClip 已双面渲染，相机站在模型内部也不会破面。
        // 0.18m 的轻微前移让胸口落在视线前方，避免裁剪面贴着近裁剪面切出空洞。
        model.localPosition = new Vector3(0f, 0f, 0.18f);
        model.localRotation = Quaternion.identity;
        model.localScale = Vector3.one * ModelScale;
        _body = model;

        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);

        var shader = Shader.Find("ZombieForest/FPVBodyClip");
        if (shader == null) shader = Shader.Find("Standard");
        _material = new Material(shader);
        var albedo = Resources.Load<Texture2D>("Player/player_albedo");
        var normal = Resources.Load<Texture2D>("Player/player_normal");
        if (albedo != null) _material.SetTexture("_MainTex", albedo);
        if (normal != null && _material.HasProperty("_BumpMap"))
        {
            _material.SetTexture("_BumpMap", normal);
            _material.SetFloat("_BumpScale", 0.65f);
        }
        if (_material.HasProperty("_Glossiness")) _material.SetFloat("_Glossiness", 0.28f);
        if (_material.HasProperty("_ClipY")) _material.SetFloat("_ClipY", ClipY);
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = _material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        _cam = Camera.main != null ? Camera.main.transform : null;
    }

    void LateUpdate()
    {
        if (_body == null) return;
        if (_cam == null) _cam = Camera.main != null ? Camera.main.transform : null;
        if (_cam == null) return;

        // 身体跟随头显水平位置；只取偏航，忽略俯仰，避免低头时身体跟着翻。
        Vector3 yawForward = _cam.forward;
        yawForward.y = 0f;
        if (yawForward.sqrMagnitude < 0.0001f) return;
        yawForward.Normalize();

        var rot = Quaternion.LookRotation(yawForward, Vector3.up);
        transform.rotation = rot;

        // 只在低头时显示身体，平视隐藏，避免挡住视野。
        // forward.y < 0 表示向下看，低头角度 = asin(-forward.y)。
        float lookDown = Mathf.Asin(Mathf.Clamp(-_cam.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        bool show = lookDown > ShowPitch;
        if (_body.gameObject.activeSelf != show) _body.gameObject.SetActive(show);
        if (!show) return;

        // 脚底贴地：头显世界位置，按地形起伏修正。
        var head = _cam.position;
        float groundY = ForestBuilder.TerrainHeight(head.x, head.z);
        transform.position = new Vector3(head.x, groundY, head.z);
    }
}
