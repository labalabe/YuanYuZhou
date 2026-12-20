using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 联机队友的可视化替身：头 / 躯干 / 双手 + 名字牌。
/// 数据来自 CoopClient 收到的 15Hz 位姿，用插值平滑；不生成碰撞体，
/// 避免挡住本地玩家的射线和僵尸寻路。
/// </summary>
public static class CoopAvatars
{
    class Avatar
    {
        public GameObject root;
        public Transform head, torso, left, right;
        public TextMesh label;
        public Vector3 targetHead, targetLeft, targetRight;
        public bool seen;
        public Color color;
    }

    static readonly Dictionary<long, Avatar> Map = new Dictionary<long, Avatar>();
    static Material _bodyMat;
    static readonly Color[] Palette =
    {
        new Color(0.30f, 0.85f, 1.00f),
        new Color(1.00f, 0.52f, 0.42f),
        new Color(0.62f, 1.00f, 0.55f),
        new Color(1.00f, 0.78f, 0.35f),
    };

    static Material BodyMaterial
    {
        get
        {
            if (_bodyMat != null) return _bodyMat;
            var shader = Shader.Find("Standard");
            _bodyMat = new Material(shader != null ? shader : Shader.Find("Diffuse"));
            _bodyMat.enableInstancing = true;
            return _bodyMat;
        }
    }

    static Color ColorFor(long id)
    {
        return Palette[(int)(System.Math.Abs(id) % Palette.Length)];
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
        float t = 1f - Mathf.Exp(-18f * Time.deltaTime);
        foreach (var kv in Map)
        {
            var a = kv.Value;
            if (!a.seen || a.root == null) continue;
            a.root.transform.position = Vector3.Lerp(a.root.transform.position, a.targetHead, t);
            a.left.position = Vector3.Lerp(a.left.position, a.targetLeft, t);
            a.right.position = Vector3.Lerp(a.right.position, a.targetRight, t);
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
        var root = new GameObject("CoopAvatar_" + id);
        var color = ColorFor(id);
        var a = new Avatar { root = root, color = color };

        a.head = Primitive(PrimitiveType.Sphere, root.transform, "Head", color);
        a.head.localPosition = Vector3.zero;
        a.head.localScale = Vector3.one * 0.30f;

        a.torso = Primitive(PrimitiveType.Capsule, root.transform, "Body", color * 0.78f);
        a.torso.localPosition = new Vector3(0f, -0.58f, 0f);
        a.torso.localScale = new Vector3(0.42f, 0.46f, 0.30f);

        a.left = Primitive(PrimitiveType.Sphere, null, "LeftHand", color * 1.2f);
        a.left.localScale = Vector3.one * 0.16f;
        a.right = Primitive(PrimitiveType.Sphere, null, "RightHand", color * 1.2f);
        a.right.localScale = Vector3.one * 0.16f;

        var labelGo = new GameObject("Name");
        labelGo.transform.SetParent(root.transform, false);
        labelGo.transform.localPosition = new Vector3(0f, 0.30f, 0f);
        a.label = labelGo.AddComponent<TextMesh>();
        a.label.text = string.IsNullOrEmpty(name) ? "队友" : name;
        a.label.characterSize = 0.045f;
        a.label.fontSize = 48;
        a.label.anchor = TextAnchor.MiddleCenter;
        a.label.color = color;
        GameFont.Apply(a.label);

        return a;
    }

    static Transform Primitive(PrimitiveType type, Transform parent, string name, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, false);
        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);
        var mat = new Material(BodyMaterial);
        mat.color = color;
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 0.55f);
        }
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }
}
