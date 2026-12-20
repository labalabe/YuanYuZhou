using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 联机队友的可视化替身：使用 3D 士兵模型（Resources/Player/player_model），
/// 按 15Hz 位姿插值平滑，从双手连线推算朝向；带名字牌。
/// 不生成碰撞体，避免挡住本地玩家的射线和僵尸寻路。
/// 模型正面朝 +Z，与 root forward 一致。
/// </summary>
public static class CoopAvatars
{
    class Avatar
    {
        public GameObject root;
        public Transform model;
        public TextMesh label;
        public Vector3 targetHead, targetLeft, targetRight;
        public float targetYaw;
        public bool seen;
        public Color color;
    }

    static readonly Dictionary<long, Avatar> Map = new Dictionary<long, Avatar>();
    static GameObject _modelPrefab;
    static bool _triedLoad;
    static Material _bodyMat;

    // 原始模型高 1.90054m（保留脸部细节，不减面）；缩放到头显高度 1.63m。
    const float RawModelHeight = 1.90054f;
    const float ModelHeight = 1.63f;
    const float ModelScale = ModelHeight / RawModelHeight;

    static readonly Color[] Palette =
    {
        new Color(0.98f, 0.98f, 0.98f),
        new Color(0.78f, 0.92f, 1.00f),
        new Color(1.00f, 0.84f, 0.78f),
        new Color(0.88f, 1.00f, 0.84f),
    };

    static Color ColorFor(long id)
    {
        return Palette[(int)(System.Math.Abs(id) % Palette.Length)];
    }

    static Material BodyMaterial
    {
        get
        {
            if (_bodyMat != null) return _bodyMat;
            var shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Diffuse");
            _bodyMat = new Material(shader);
            var albedo = Resources.Load<Texture2D>("Player/player_albedo");
            var normal = Resources.Load<Texture2D>("Player/player_normal");
            if (albedo != null) _bodyMat.mainTexture = albedo;
            if (normal != null && _bodyMat.HasProperty("_BumpMap"))
            {
                _bodyMat.SetTexture("_BumpMap", normal);
                _bodyMat.EnableKeyword("_NORMALMAP");
            }
            if (_bodyMat.HasProperty("_Glossiness")) _bodyMat.SetFloat("_Glossiness", 0.28f);
            if (_bodyMat.HasProperty("_BumpScale")) _bodyMat.SetFloat("_BumpScale", 0.65f);
            _bodyMat.enableInstancing = true;
            return _bodyMat;
        }
    }

    static GameObject ModelPrefab
    {
        get
        {
            if (_triedLoad) return _modelPrefab;
            _triedLoad = true;
            _modelPrefab = Resources.Load<GameObject>("Player/player_model_full");
            return _modelPrefab;
        }
    }

    public static void Set(long id, string name, Vector3 left, Vector3 right, Vector3 head, bool keepOnly = false)
    {
        Avatar a;
        if (!Map.TryGetValue(id, out a))
        {
            a = Create(id, name);
            if (a == null) return;
            Map[id] = a;
        }
        if (!keepOnly)
        {
            a.targetHead = head;
            a.targetLeft = left;
            a.targetRight = right;

            // 双手连线 = 队友的右方向；Cross(right, up) = forward。
            Vector3 rightDir = right - left;
            rightDir.y = 0f;
            if (rightDir.sqrMagnitude > 0.0004f)
            {
                rightDir.Normalize();
                Vector3 fwd = Vector3.Cross(rightDir, Vector3.up);
                a.targetYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            }
            a.seen = true;
            if (!string.IsNullOrEmpty(name) && a.label != null && a.label.text != name)
                a.label.text = name;
        }
    }

    public static void Remove(long id)
    {
        Avatar a;
        if (!Map.TryGetValue(id, out a)) return;
        if (a.root != null) Object.Destroy(a.root);
        Map.Remove(id);
    }

    public static void RemoveAbsent(HashSet<long> alive)
    {
        var stale = new List<long>();
        foreach (var kv in Map) if (!alive.Contains(kv.Key)) stale.Add(kv.Key);
        foreach (var id in stale) Remove(id);
    }

    public static void Clear()
    {
        foreach (var kv in Map) if (kv.Value.root != null) Object.Destroy(kv.Value.root);
        Map.Clear();
    }

    /// <summary>每帧调用：平滑插值到目标位姿，名字牌朝向本地相机。</summary>
    public static void Tick()
    {
        if (Map.Count == 0) return;
        Camera cam = Camera.main;
        float posT = 1f - Mathf.Exp(-18f * Time.deltaTime);
        float rotT = 1f - Mathf.Exp(-10f * Time.deltaTime);
        foreach (var kv in Map)
        {
            var a = kv.Value;
            if (!a.seen || a.root == null) continue;

            // 头显位置 = 模型头顶，推算脚底位置。
            Vector3 feet = a.targetHead - Vector3.up * ModelHeight;
            a.root.transform.position = Vector3.Lerp(a.root.transform.position, feet, posT);

            var rot = a.root.transform.rotation;
            var targetRot = Quaternion.Euler(0f, a.targetYaw, 0f);
            a.root.transform.rotation = Quaternion.Slerp(rot, targetRot, rotT);

            if (cam != null && a.label != null)
            {
                Vector3 to = cam.transform.position - a.label.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.0001f)
                    a.label.transform.rotation = Quaternion.LookRotation(to);
            }
        }
    }

    static Avatar Create(long id, string name)
    {
        if (!Application.isPlaying) return null;
        var prefab = ModelPrefab;
        if (prefab == null) return null;

        var color = ColorFor(id);
        var root = new GameObject("CoopAvatar_" + id);

        var model = (Transform)Object.Instantiate(prefab.transform, root.transform, false);
        model.name = "Body";
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity; // 模型正面已是 +Z，与 root forward 一致
        model.localScale = Vector3.one * ModelScale;
        var cols = model.GetComponentsInChildren<Collider>(true);
        foreach (var c in cols) Object.Destroy(c);

        var mat = BodyMaterial;
        var mpb = new MaterialPropertyBlock();
        mpb.SetColor("_Color", color);
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterial = mat;
            r.SetPropertyBlock(mpb);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        var a = new Avatar
        {
            root = root,
            model = model,
            color = color,
            targetHead = new Vector3(0f, ModelHeight, 0f),
            targetLeft = new Vector3(-0.3f, 1.0f, 0.2f),
            targetRight = new Vector3(0.3f, 1.0f, 0.2f),
        };

        var labelGo = new GameObject("Name");
        labelGo.transform.SetParent(root.transform, false);
        labelGo.transform.localPosition = new Vector3(0f, ModelHeight + 0.16f, 0f);
        a.label = labelGo.AddComponent<TextMesh>();
        a.label.text = string.IsNullOrEmpty(name) ? "队友" : name;
        a.label.characterSize = 0.045f;
        a.label.fontSize = 48;
        a.label.anchor = TextAnchor.MiddleCenter;
        a.label.color = color;
        a.label.richText = false;
        GameFont.Apply(a.label);

        return a;
    }
}
