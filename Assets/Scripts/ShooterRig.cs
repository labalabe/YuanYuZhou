using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;

/// <summary>
/// XR Origin with free locomotion, smooth turning (right stick) and haptics.
/// Camera/controller poses are driven directly from XR InputDevices, so the rig
/// works both on-device and in the editor (where no HMD exists -> fixed eye height).
/// Left stick = move relative to head direction; right stick = continuous smooth turn.
/// </summary>
public class ShooterRig : MonoBehaviour
{
    public Camera Camera { get; private set; }
    public Transform LeftController { get; private set; }
    public Transform RightController { get; private set; }
    public CharacterController Body { get; private set; }

    public float moveSpeed = 2.5f;
    /// <summary>右摇杆平滑转向速度（度/秒，满推时）。</summary>
    public float turnSpeed = 90f;
    public float eyeHeight = 1.6f;

    [Header("Controller Model")]
    [Tooltip("用程序化玩家手模（握枪/握刀姿）替代 XR 手柄外壳")]
    public bool useHandModels = true;
    [Tooltip("模型缩放。手柄模型原始尺寸约 5x11x8cm，通常保持 1")]
    public float controllerModelScale = 1f;
    [Tooltip("模型相对手柄坐标系的旋转。控制器 -Z 为指向方向；(0,0,0) 时摇杆面朝上")]
    public Vector3 controllerModelRotation = Vector3.zero;
    [Tooltip("模型相对手柄坐标系的位置微调")]
    public Vector3 controllerModelOffset = Vector3.zero;
    [Tooltip("关掉手柄模型可省一点填充率")]
    public bool hideControllerModel = false;

    float _editorPitch;   // 编辑器/桌面：鼠标上下看的俯仰角（无 HMD 时使用）
    Transform _camT;
    Transform _offset;

    public static ShooterRig Create(Vector3 spawn)
    {
        var root = new GameObject("XR Origin");
        root.transform.position = spawn;
        var rig = root.AddComponent<ShooterRig>();
        rig.Build();
        return rig;
    }

    void Build()
    {
        // Camera Offset carries the standing eye height. XROrigin may also set it
        // (1.6m in Device mode, 0 in Floor mode); both cases keep eyes above ground.
        var offset = new GameObject("Camera Offset");
        offset.transform.SetParent(transform, false);
        offset.transform.localPosition = new Vector3(0f, eyeHeight, 0f);
        _offset = offset.transform;

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(_offset, false);
        _camT = camGo.transform;
        Camera = camGo.AddComponent<Camera>();
        Camera.clearFlags = CameraClearFlags.Skybox;
        Camera.nearClipPlane = 0.03f;
        Camera.farClipPlane = 240f;
        Camera.fieldOfView = 70f;
        camGo.AddComponent<AudioListener>();

        var origin = gameObject.AddComponent<XROrigin>();
        origin.Camera = Camera;
        origin.CameraFloorOffsetObject = offset;
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
        origin.CameraYOffset = eyeHeight;

        Body = gameObject.AddComponent<CharacterController>();
        Body.height = 1.8f;
        Body.radius = 0.35f;
        Body.center = new Vector3(0f, 0.9f, 0f);
        Body.slopeLimit = 50f;
        Body.stepOffset = 0.3f;

        LeftController = CreateController("Left Controller", XRNode.LeftHand,
            new Vector3(-0.26f, -0.38f, 0.34f), new Color(0.2f, 0.8f, 1f), "Hands/XRControllerLeft", true);
        RightController = CreateController("Right Controller", XRNode.RightHand,
            new Vector3(0.26f, -0.38f, 0.34f), new Color(1f, 0.45f, 0.2f), "Hands/XRControllerRight", false);
    }

    Transform CreateController(string name, XRNode node, Vector3 fallbackPos, Color color, string modelPath, bool left)
    {
        var go = new GameObject(name);
        // Controllers live under the same offset as the camera (standard XR rig),
        // so Device/Floor tracking-origin differences are handled in one place.
        go.transform.SetParent(_offset, false);
        go.transform.localPosition = fallbackPos;

        // 玩家手模：掌心对准枪柄 / 刀柄（武器 root 在 z=0.12~0.16）。
        // 原来的 XR 手柄外壳不再显示，避免与手模重叠。
        if (useHandModels && !hideControllerModel)
        {
            // gripZ/gripY = 握把中心在控制器坐标系里的位置。
            // 右手枪：Rifle root(0,-0.02,0.16) + 握把(0,-0.075,0.02) = (0,-0.095,0.18)
            // 左手刀：Sword root(0,0,0.12)，握把就在 root 原点附近
            PlayerHands.Build(go.transform, left,
                left ? 0.12f : 0.18f,
                left ? 0f : -0.095f);
            return go.transform;
        }

        var prefab = string.IsNullOrEmpty(modelPath) || hideControllerModel
            ? null
            : Resources.Load<GameObject>(modelPath);

        if (prefab != null)
        {
            var model = Instantiate(prefab, go.transform);
            model.name = "Model";
            model.transform.localPosition = controllerModelOffset;
            model.transform.localRotation = Quaternion.Euler(controllerModelRotation);
            model.transform.localScale = Vector3.one * controllerModelScale;

            // 模型只做视觉，碰撞与阴影都关掉省开销。
            foreach (var col in model.GetComponentsInChildren<Collider>())
                Destroy(col);
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            ApplyControllerMaterials(model);
        }
        else
        {
            var visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "Controller Visual";
            visual.transform.SetParent(go.transform, false);
            visual.transform.localScale = Vector3.one * 0.05f;
            var col = visual.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var mat = new Material(Shader.Find("Standard"));
            mat.color = color;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 0.8f);
            visual.GetComponent<Renderer>().sharedMaterial = mat;
        }
        return go.transform;
    }

    void Update()
    {
        var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (left.isValid && left.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 move))
        {
            if (move.sqrMagnitude > 0.04f)
            {
                Vector3 forward = Camera != null ? Camera.transform.forward : transform.forward;
                forward.y = 0f;
                forward.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                Vector3 dir = forward * move.y + right * move.x;
                if (dir.sqrMagnitude > 1f) dir.Normalize();
                Body.Move(dir * (moveSpeed * Perks.MoveSpeedMul * Perks.LoadoutMoveMul * Time.deltaTime));
            }
        }

        var rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (rightHand.isValid && rightHand.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 turn))
        {
            // 平滑转向：摇杆偏离越大转得越快，回中即停；0.15 死区防漂移。
            float mag = Mathf.Abs(turn.x);
            if (mag > 0.15f)
            {
                float dir = turn.x > 0f ? 1f : -1f;
                float amount = (mag - 0.15f) / 0.85f;   // 0..1
                transform.Rotate(0f, dir * amount * turnSpeed * Time.deltaTime, 0f);
            }
        }

#if UNITY_EDITOR || UNITY_STANDALONE
        // —— 编辑器 / 桌面键鼠模拟（没戴头显时用来测流程）——
        // WASD 或方向键移动，Q / E 按住平滑左右转，按住鼠标右键拖动转视角。
        float kx = 0f, kz = 0f;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) kz += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) kz -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) kx += 1f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) kx -= 1f;
        if (kx != 0f || kz != 0f)
        {
            Vector3 kf = Camera != null ? Camera.transform.forward : transform.forward;
            kf.y = 0f;
            kf.Normalize();
            Vector3 kr = Vector3.Cross(Vector3.up, kf);
            Vector3 kdir = kf * kz + kr * kx;
            if (kdir.sqrMagnitude > 1f) kdir.Normalize();
            Body.Move(kdir * (moveSpeed * Perks.MoveSpeedMul * Perks.LoadoutMoveMul * Time.deltaTime));
        }
        if (Input.GetKey(KeyCode.Q)) transform.Rotate(0f, -turnSpeed * Time.deltaTime, 0f);
        if (Input.GetKey(KeyCode.E)) transform.Rotate(0f, turnSpeed * Time.deltaTime, 0f);
        if (Input.GetMouseButton(1))
        {
            transform.Rotate(0f, Input.GetAxis("Mouse X") * 2.2f, 0f);
            _editorPitch = Mathf.Clamp(_editorPitch - Input.GetAxis("Mouse Y") * 2.2f, -70f, 70f);
        }
#endif

        // Keep the rig on the rolling terrain instead of walking through hills.
        // 扩大后的地形里把玩家限制在边界内 2m：不会走出地面网格/植被范围。
        var p = transform.position;
        float cx = Mathf.Clamp(p.x, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
        float cz = Mathf.Clamp(p.z, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
        float ground = ForestBuilder.TerrainHeight(cx, cz);
        if (Mathf.Abs(p.x - cx) > 0.0005f || Mathf.Abs(p.z - cz) > 0.0005f || Mathf.Abs(p.y - ground) > 0.001f)
        {
            p.x = cx;
            p.z = cz;
            p.y = ground;
            transform.position = p;
        }
    }

    void LateUpdate()
    {
        ApplyPose(XRNode.Head, _camT, Vector3.zero);
        ApplyPose(XRNode.LeftHand, LeftController, new Vector3(-0.26f, -0.38f, 0.34f));
        ApplyPose(XRNode.RightHand, RightController, new Vector3(0.26f, -0.38f, 0.34f));
    }

    void ApplyPose(XRNode node, Transform t, Vector3 fallback)
    {
        if (t == null) return;
        var dev = InputDevices.GetDeviceAtXRNode(node);
        if (dev.isValid)
        {
            if (dev.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos))
                t.localPosition = pos;
            if (dev.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
                t.localRotation = rot;
        }
        else
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            // No HMD (editor preview): 头显与双手一起随鼠标俯仰。
            // 手部位置绕相机原点旋转（offset 原点即眼高），低头时枪仍在视野下方；
            // 只转相机的话枪管/刀刃仍水平，射线打不到低处僵尸。
            var rot = Quaternion.Euler(_editorPitch, 0f, 0f);
            t.localPosition = rot * fallback;
            t.localRotation = rot;
#else
            // No HMD (editor preview): hold a sensible standing pose.
            t.localPosition = fallback;
            t.localRotation = Quaternion.identity;
#endif
        }
    }

    public static void Pulse(XRNode node, float amplitude, float duration)
    {
        var device = InputDevices.GetDeviceAtXRNode(node);
        if (device.isValid)
            device.SendHapticImpulse(0u, amplitude, duration);
    }

    /// <summary>
    /// FBX 没带材质进来，按部件名配一套深色手柄外观，避免默认白模。
    /// 所有实例共享这三个材质，不额外增加材质变体。
    /// </summary>
    static void ApplyControllerMaterials(GameObject model)
    {
        if (s_shellMat == null)
        {
            s_shellMat = MakeMat(new Color(0.13f, 0.14f, 0.16f), 0.30f, 0.45f);
            s_buttonMat = MakeMat(new Color(0.58f, 0.60f, 0.64f), 0.15f, 0.62f);
            s_stickMat = MakeMat(new Color(0.055f, 0.055f, 0.065f), 0f, 0.78f);
        }

        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            var n = r.gameObject.name;
            if (n.StartsWith("Button") || n == "Trigger" || n == "Bumper")
                r.sharedMaterial = s_buttonMat;
            else if (n.StartsWith("ThumbStick"))
                r.sharedMaterial = s_stickMat;
            else
                r.sharedMaterial = s_shellMat;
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

    static Material s_shellMat;
    static Material s_buttonMat;
    static Material s_stickMat;
}
