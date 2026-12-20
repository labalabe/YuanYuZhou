using System.Text;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 背包：左下方常驻一个小图标，手柄射线/扳机（或编辑器鼠标）点击图标即可展开/收起数值面板。
/// 不再依赖阶段自动弹出——游戏进行中图标一直在，点开才看具体数值与词条。
/// 启动菜单 / 结算时由 ZombieGameManager 调用 Hide() 完全隐藏。
/// </summary>
public class BackpackUI : MonoBehaviour
{
    public Transform Head;
    public ZombieGameManager Game;
    public Transform LeftHand;
    public Transform RightHand;

    const float PanelW = 0.46f;
    const float PanelH = 0.68f;
    const float IconSize = 0.11f;
    const float IconPanelGap = 0.42f;   // 面板中心相对图标的局部 Y 偏移

    bool _visible;        // 图标是否常驻显示（游戏进行中）
    bool _expanded;       // 数值面板是否展开
    bool _clickLatch;     // 扳机/鼠标按下沿触发，防连发
    GameObject _root;     // 跟随头部的容器
    GameObject _iconFace; // 图标矩形（射线求交参考）
    GameObject _panel;    // 展开的数值面板
    TextMesh _body;
    Material _frameMat;
    Material _iconMat;
    int _lastOwned = -1;
    int _lastHpCap = -1;

    public bool IsVisible { get { return _visible; } }
    public bool IsExpanded { get { return _expanded; } }

    /// <summary>显示常驻小图标（游戏进行中）；不自动展开面板。</summary>
    public void Show()
    {
        if (Head == null) return;
        if (_root == null) Build();
        _visible = true;
        _root.SetActive(true);
    }

    /// <summary>完全隐藏（启动菜单 / 结算），并收起面板。</summary>
    public void Hide()
    {
        _visible = false;
        _expanded = false;
        if (_root != null) _root.SetActive(false);
    }

    /// <summary>点击图标：切换数值面板展开状态。</summary>
    public void Toggle()
    {
        _expanded = !_expanded;
        if (_panel != null) _panel.SetActive(_expanded);
        if (_expanded)
        {
            _lastOwned = -1;
            _lastHpCap = -1;
            Layout();
            RebuildText();
        }
    }

    void OnDestroy()
    {
        if (_root != null) Kill(_root);
        if (_frameMat != null) Kill(_frameMat);
        if (_iconMat != null) Kill(_iconMat);
        _root = null;
    }

    static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    void Build()
    {
        _root = new GameObject("Backpack Icon");
        _root.transform.SetParent(transform, false);

        Color accent = new Color(1f, 0.82f, 0.45f);

        // —— 常驻小图标：暖金边框 + 深色面 + 提手 + "背包" 文字 ——
        _iconMat = Emissive(accent * 0.30f, accent * 0.95f);
        var frame = Cube("Icon Frame", _root.transform, new Vector3(IconSize + 0.012f, IconSize + 0.012f, 0.006f),
            Vector3.zero, _iconMat);
        var faceMat = Emissive(new Color(0.06f, 0.055f, 0.09f), new Color(0.05f, 0.08f, 0.12f));
        _iconFace = Cube("Icon Face", _root.transform, new Vector3(IconSize, IconSize, 0.006f),
            new Vector3(0f, 0f, -0.004f), faceMat);
        var handle = Cube("Handle", _root.transform, new Vector3(IconSize * 0.42f, 0.016f, 0.006f),
            new Vector3(0f, IconSize * 0.5f + 0.006f, 0f), _iconMat);
        MakeText(_root.transform, new Vector3(0f, 0f, -0.007f), "背包",
            0.0095f, 48, new Color(1f, 0.9f, 0.62f), FontStyle.Bold, TextAnchor.MiddleCenter, TextAlignment.Center);

        // —— 展开面板：与图标同一容器，位于图标正上方 ——
        _panel = new GameObject("Backpack Panel");
        _panel.transform.SetParent(_root.transform, false);
        _panel.transform.localPosition = new Vector3(0f, IconPanelGap, 0f);
        _panel.SetActive(false);

        _frameMat = Emissive(accent * 0.22f, accent * 0.85f);
        Cube("Frame", _panel.transform, new Vector3(PanelW + 0.014f, PanelH + 0.014f, 0.004f),
            new Vector3(0f, 0f, 0.006f), _frameMat);
        Cube("Face", _panel.transform, new Vector3(PanelW, PanelH, 0.004f),
            Vector3.zero, Emissive(new Color(0.055f, 0.05f, 0.085f), new Color(0.03f, 0.04f, 0.06f)));

        // 顶部搭扣：两条小横条，看起来像背包带
        for (int i = -1; i <= 1; i += 2)
        {
            var sm = Emissive(accent * 0.55f, accent * 0.5f);
            Cube("Strap", _panel.transform, new Vector3(0.055f, 0.012f, 0.006f),
                new Vector3(i * 0.12f, PanelH * 0.5f + 0.002f, 0.004f), sm);
        }

        float leftX = -PanelW * 0.5f + 0.032f;
        MakeText(_panel.transform, new Vector3(leftX, PanelH * 0.5f - 0.045f, -0.004f), "背包 · 当前状态",
            0.0068f, 64, new Color(1f, 0.88f, 0.58f), FontStyle.Bold, TextAnchor.MiddleLeft, TextAlignment.Left);

        Cube("Divider", _panel.transform, new Vector3(PanelW - 0.064f, 0.0024f, 0.003f),
            new Vector3(0f, PanelH * 0.5f - 0.068f, -0.003f), Emissive(accent * 0.6f, accent * 0.7f));

        _body = MakeText(_panel.transform, new Vector3(leftX, PanelH * 0.5f - 0.086f, -0.004f), "",
            0.0052f, 48, new Color(0.86f, 0.88f, 0.94f), FontStyle.Normal, TextAnchor.UpperLeft, TextAlignment.Left);
    }

    static Material Emissive(Color baseColor, Color glow)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = baseColor;
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", glow);
        return m;
    }

    static GameObject Cube(string name, Transform parent, Vector3 scale, Vector3 pos, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        Kill(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    static TextMesh MakeText(Transform parent, Vector3 localPos, string text, float charSize, int fontSize,
                             Color color, FontStyle style, TextAnchor anchor, TextAlignment align)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;   // 卡面正面朝 -Z，TextMesh 正面也在 -Z
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.text = text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = anchor;
        tm.alignment = align;
        tm.color = color;
        tm.fontStyle = style;
        return tm;
    }

    void Update()
    {
        if (!_visible || Head == null || _root == null) return;
        Layout();

        // 射线是否指向图标（手柄射线优先，鼠标用于编辑器预览）
        bool pointed = false;
        if (LeftHand != null) RayOnIcon(LeftHand.position, LeftHand.forward, ref pointed);
        if (RightHand != null) RayOnIcon(RightHand.position, RightHand.forward, ref pointed);
        var cam = Camera.main;
        if (cam != null)
        {
            var ray = cam.ScreenPointToRay(Input.mousePosition);
            if (RayOnIcon(ray.origin, ray.direction, ref pointed)) { /* 命中图标 */ }
        }

        if (_iconMat != null)
            _iconMat.SetColor("_EmissionColor", pointed
                ? new Color(1f, 0.92f, 0.55f) * 1.45f
                : new Color(1f, 0.82f, 0.45f) * 0.95f);

        bool held = pointed && (ConfirmHeld() || Input.GetMouseButton(0));
        bool down = held && !_clickLatch;
        _clickLatch = held;
        if (down) Toggle();
    }

    void LateUpdate()
    {
        if (!_visible || !_expanded || _panel == null) return;
        Layout();
        int owned = Perks.TotalOwned;
        int hp = Game != null ? Game.HealthCap : 0;
        if (owned != _lastOwned || hp != _lastHpCap)
        {
            _lastOwned = owned;
            _lastHpCap = hp;
            RebuildText();
        }
    }

    /// <summary>手柄/鼠标射线与图标平面求交，命中矩形内返回 true（纯几何，不依赖 Physics）。</summary>
    bool RayOnIcon(Vector3 origin, Vector3 dir, ref bool hit)
    {
        if (hit || _iconFace == null) return hit;
        if (dir.sqrMagnitude < 1e-6f) return false;
        dir.Normalize();
        Vector3 n = _iconFace.transform.forward;
        float denom = Vector3.Dot(dir, n);
        if (Mathf.Abs(denom) < 1e-4f) return false;
        float t = Vector3.Dot(_iconFace.transform.position - origin, n) / denom;
        if (t <= 0f || t > 3f) return false;
        Vector3 local = _iconFace.transform.InverseTransformPoint(origin + dir * t);
        if (Mathf.Abs(local.x) <= IconSize * 0.5f + 0.02f && Mathf.Abs(local.y) <= IconSize * 0.5f + 0.02f)
        {
            hit = true;
            return true;
        }
        return false;
    }

    static bool ConfirmHeld()
    {
        return ConfirmOn(XRNode.LeftHand) || ConfirmOn(XRNode.RightHand);
    }

    static bool ConfirmOn(XRNode node)
    {
        var dev = InputDevices.GetDeviceAtXRNode(node);
        if (!dev.isValid) return false;
        if (dev.TryGetFeatureValue(CommonUsages.triggerButton, out bool tb) && tb) return true;
        if (dev.TryGetFeatureValue(CommonUsages.trigger, out float tf) && tf >= 0.55f) return true;
        if (dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool pb) && pb) return true;
        return false;
    }

    void Layout()
    {
        Vector3 headPos = Head.position;
        Vector3 fwd = Head.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 left = Vector3.Cross(fwd, Vector3.up);    // fwd=+Z → 左 = -X
        Vector3 pos = headPos + fwd * 0.95f + left * 0.60f;
        pos.y = headPos.y - 0.20f;
        _root.transform.position = pos;
        _root.transform.rotation = Quaternion.LookRotation(pos - headPos);
    }

    void RebuildText()
    {
        if (_body == null) return;

        var sb = new StringBuilder(512);
        int hpCap = Game != null ? Game.HealthCap : Mathf.CeilToInt(100f + Perks.BonusMaxHealth);
        float gunMul = Perks.BulletDamageMul * Perks.GunEvoDamageMul;
        float swordMul = Perks.SwordDamageMul * Perks.LoadoutSwordMul * Perks.SwordEvoDamageMul;
        float rateMul = 1f / Mathf.Max(0.05f, Perks.GunFireRateMul * Perks.LoadoutGunRateMul);
        float moveMul = Perks.MoveSpeedMul * Perks.LoadoutMoveMul;

        sb.Append("生命上限 ").Append(hpCap);
        sb.Append("   枪伤 ×").Append(gunMul.ToString("F2"));
        sb.Append('\n');
        sb.Append("刀伤 ×").Append(swordMul.ToString("F2"));
        sb.Append("   射速 ×").Append(rateMul.ToString("F2"));
        sb.Append('\n');
        sb.Append("暴击 ").Append(Mathf.RoundToInt(Perks.CritChance * 100f)).Append('%');
        sb.Append("   闪避 ").Append(Mathf.RoundToInt(Perks.DodgeChance * 100f)).Append('%');
        sb.Append('\n');
        sb.Append("移速 ×").Append(moveMul.ToString("F2"));
        sb.Append("   吸血 ").Append(Perks.LifestealPerKill).Append("/击杀");
        sb.Append('\n');
        if (Game != null && Game.HasGun && Game.Gun != null)
        {
            sb.Append("弹匣 ").Append(Game.Gun.magazineSize);
            sb.Append("   换弹 ").Append(Game.Gun.reloadTime.ToString("F2")).Append("s");
            sb.Append('\n');
        }
        sb.Append('\n');
        sb.Append("【 已有词条 ").Append(Perks.TotalOwned).Append(" 】\n");

        bool any = false;
        any |= AppendPerksByRarity(sb, Rarity.Epic, "史诗");
        any |= AppendPerksByRarity(sb, Rarity.Rare, "稀有");
        any |= AppendPerksByRarity(sb, Rarity.Common, "普通");
        if (!any) sb.Append("（还没有词条，选一张吧）");

        _body.text = sb.ToString();
    }

    static bool AppendPerksByRarity(StringBuilder sb, Rarity rarity, string tier)
    {
        var defs = Perks.All;
        bool any = false;
        for (int i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            if (d.Rarity != rarity) continue;
            int n = Perks.Count(d.Id);
            if (n <= 0) continue;
            sb.Append('[').Append(tier).Append("] ").Append(d.Name);
            if (n > 1) sb.Append(" ×").Append(n);
            sb.Append("  ").Append(d.Desc);
            sb.Append('\n');
            any = true;
        }
        return any;
    }
}
