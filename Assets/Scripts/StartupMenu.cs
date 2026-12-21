using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 刚进入游戏时的登录 / 模式选择界面（世界空间面板，柔和跟随头部朝向）。
/// 层级：单人 / 联机房间 → 快速匹配 · 创建房间 · 输入房间码 → 等待进房 → 开局。
/// 隐藏关卡不再从菜单进入：局内队伍平均血量 > 80% 时自动开启。
/// 交互复用营地选牌的同一套输入：手柄射线 + 扳机 / A·X，编辑器下鼠标点击。
/// 只有完成选择才回调 OnDone，ZombieGameManager 收到后才 StartRun()。
/// </summary>
public class StartupMenu : MonoBehaviour
{
    public Transform Head;
    public Transform LeftHand;
    public Transform RightHand;
    /// <summary>参数："solo" / "coop"（联机已成功进房）。</summary>
    public Action<string> OnDone;

    enum Page { Mode, Coop, Code, Waiting, Failed }

    struct Item
    {
        public string Key;
        public string Name;
        public string Desc;
        public Color Accent;
        public Vector3 LocalPos;
        public Vector2 Size;
        public string Glyph;   // 图标类型：solo / coop / back / arrow，空则无图标
        public bool Back;      // 统一底部返回条样式（左箭头 + 文字）
    }

    Page _screen = Page.Mode;
    readonly List<GameObject> _cards = new List<GameObject>();
    readonly List<BoxCollider> _colliders = new List<BoxCollider>();
    readonly List<Material> _frameMats = new List<Material>();
    readonly List<string> _keys = new List<string>();
    readonly List<Color> _baseColors = new List<Color>();

    TextMesh _title;
    TextMesh _sub;
    GameObject _plate;
    string _code = "";
    string _coopMode = "";
    float _waitStart;
    float _pickTimer = -1f;
    int _picked = -1;
    int _hover = -1;
    bool _confirmLatch;
    bool _done;
    Vector3 _targetPos;
    Quaternion _targetRot;

    const float Distance = 1.05f;
    const float FollowLerp = 7f;

    static readonly Color Blue = new Color(0.42f, 0.80f, 1f);
    static readonly Color Purple = new Color(0.78f, 0.68f, 1f);
    static readonly Color Green = new Color(0.45f, 0.92f, 0.62f);
    static readonly Color Amber = new Color(1f, 0.78f, 0.35f);

    public bool IsOpen { get { return !_done; } }

    /// <summary>退回主菜单时重新打开：重置完成标记、回到第一页、复用已有面板骨架（Start 只在首次创建时自动调用）。</summary>
    public void Reopen()
    {
        _done = false;
        _code = "";
        gameObject.SetActive(true);
        SnapToHead();
        transform.position = _targetPos;
        transform.rotation = _targetRot;
        transform.localScale = Vector3.one * 1.7f;
        Show(Page.Mode);
    }

    void Start()
    {
        SnapToHead();
        transform.position = _targetPos;
        transform.rotation = _targetRot;
        // 整体放大面板，占满更多视野，像正式游戏主菜单而不是浮在场景里的小卡片
        transform.localScale = Vector3.one * 1.7f;
        BuildPlate();
        Show(Page.Mode);
    }

    // ---------- 面板骨架 ----------

    void SnapToHead()
    {
        Vector3 head = Head != null ? Head.position : Vector3.zero;
        Vector3 fwd = Head != null ? Head.forward : Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        _targetPos = head + fwd * Distance;
        _targetRot = Quaternion.LookRotation(fwd);
    }

    void BuildPlate()
    {
        // 全屏深色遮罩：挡住背后的森林/武器场景，营造"进入主菜单"的沉浸感（无碰撞，不挡射线）
        var veil = GameObject.CreatePrimitive(PrimitiveType.Cube);
        veil.name = "Backdrop Veil";
        veil.transform.SetParent(transform, false);
        // 面板 local +Z 指向场景深处（远离玩家），遮罩放到面板后方并放大到覆盖整个视野
        veil.transform.localPosition = new Vector3(0f, 0f, 0.30f);
        veil.transform.localScale = new Vector3(20f, 12f, 0.01f);
        Kill(veil.GetComponent<Collider>());
        // 用 Unlit 纯色，不受场景光照影响，保证真正做到"遮黑背景"
        Shader veilShader = Shader.Find("Unlit/Color");
        var vm = new Material(veilShader != null ? veilShader : Shader.Find("Standard"));
        vm.color = new Color(0.016f, 0.020f, 0.036f);
        if (vm.HasProperty("_EmissionColor")) vm.SetColor("_EmissionColor", Color.black);
        veil.GetComponent<Renderer>().sharedMaterial = vm;

        // 主底板：深蓝紫玻璃质感
        _plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _plate.name = "Login Plate";
        _plate.transform.SetParent(transform, false);
        _plate.transform.localPosition = new Vector3(0f, 0.02f, 0.032f);
        _plate.transform.localScale = new Vector3(0.94f, 0.66f, 0.012f);
        Kill(_plate.GetComponent<Collider>());
        var mat = new Material(Shader.Find("Standard"));
        mat.color = new Color(0.045f, 0.052f, 0.085f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", new Color(0.05f, 0.09f, 0.16f));
        _plate.GetComponent<Renderer>().sharedMaterial = mat;

        // 内层板：略亮，做出边框/层次感（外深内稍亮，四周留深色边）
        var inner = GameObject.CreatePrimitive(PrimitiveType.Cube);
        inner.name = "Inner Plate";
        inner.transform.SetParent(transform, false);
        inner.transform.localPosition = new Vector3(0f, 0.02f, 0.027f);
        inner.transform.localScale = new Vector3(0.905f, 0.625f, 0.004f);
        Kill(inner.GetComponent<Collider>());
        var im = new Material(Shader.Find("Standard"));
        im.color = new Color(0.075f, 0.085f, 0.135f);
        im.EnableKeyword("_EMISSION");
        im.SetColor("_EmissionColor", new Color(0.035f, 0.055f, 0.10f));
        inner.GetComponent<Renderer>().sharedMaterial = im;

        // 顶部双色渐变光条：蓝 → 青 → 紫，替代原来单色细线
        AddBar("Top Bar A", new Vector3(-0.215f, 0.292f, 0.021f), new Vector3(0.43f, 0.007f, 0.004f), Blue);
        AddBar("Top Bar B", new Vector3(0.215f, 0.292f, 0.021f), new Vector3(0.43f, 0.007f, 0.004f), Purple);
        // 底部细光条（返回条之下）
        AddBar("Bottom Bar", new Vector3(0f, -0.295f, 0.021f), new Vector3(0.60f, 0.0025f, 0.003f),
            new Color(0.35f, 0.55f, 0.85f));

        // 四角装饰角标
        AddCorner(-0.44f, 0.315f, Blue);
        AddCorner(0.44f, 0.315f, Purple);
        AddCorner(-0.44f, -0.295f, Blue);
        AddCorner(0.44f, -0.295f, Purple);

        // 左右竖侧边条：让面板看起来像正式 UI 边框
        AddBar("Side L", new Vector3(-0.437f, 0.02f, 0.021f), new Vector3(0.003f, 0.55f, 0.003f), Blue);
        AddBar("Side R", new Vector3(0.437f, 0.02f, 0.021f), new Vector3(0.003f, 0.55f, 0.003f), Purple);

        // 英文品牌行（固定在标题上方）
        MakeText(new Vector3(0f, 0.278f, 0.018f), "Z O M B I E   F O R E S T   ·   V R",
            0.0038f, 48, new Color(0.46f, 0.72f, 0.98f), FontStyle.Bold);

        _title = MakeText(new Vector3(0f, 0.225f, 0.018f), "尸潮森林",
            0.0105f, 64, Color.white, FontStyle.Bold);
        // 副标题放在标题正下方（卡片顶边之上），与底部返回条彻底分离
        _sub = MakeText(new Vector3(0f, 0.170f, 0.018f), "",
            0.0048f, 48, new Color(0.72f, 0.78f, 0.90f), FontStyle.Normal);
    }

    void AddBar(string name, Vector3 pos, Vector3 scale, Color c)
    {
        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = name;
        bar.transform.SetParent(transform, false);
        bar.transform.localPosition = pos;
        bar.transform.localScale = scale;
        Kill(bar.GetComponent<Collider>());
        var bm = new Material(Shader.Find("Standard"));
        bm.color = c * 0.85f;
        bm.EnableKeyword("_EMISSION");
        bm.SetColor("_EmissionColor", c * 1.25f);
        bar.GetComponent<Renderer>().sharedMaterial = bm;
    }

    void AddCorner(float x, float y, Color c)
    {
        // 一个 L 形角标（两条细条），纯装饰无碰撞
        AddBar("Corner H", new UnityEngine.Vector3(x, y, 0.021f), new UnityEngine.Vector3(0.05f, 0.004f, 0.003f), c);
        AddBar("Corner V", new UnityEngine.Vector3(x, y + (y > 0 ? -0.014f : 0.014f), 0.021f),
            new UnityEngine.Vector3(0.004f, 0.03f, 0.003f), c);
    }

    TextMesh MakeText(Vector3 localPos, string text, float charSize, int fontSize,
                      Color color, FontStyle style)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;   // TextMesh 正面朝 -Z，正好面向玩家
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.text = text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        tm.fontStyle = style;
        return tm;
    }

    // ---------- 各层界面 ----------

    void Show(Page s)
    {
        ClearCards();
        _screen = s;
        _pickTimer = -1f;
        _hover = -1;
        _confirmLatch = ConfirmHeld();     // 切层时若扳机还按着，不算新的一次按下

        switch (s)
        {
            case Page.Mode:
                _title.text = "尸 潮 森 林";
                SetSub("选择游戏模式 · 手柄射线指向卡片，扣扳机确认");
                AddRange(new[]
                {
                    new Item { Key="solo", Name="单人模式", Desc="独自进入森林\n离线也能玩",
                        Accent=Green, LocalPos=new Vector3(-0.20f,-0.03f,0f), Size=new Vector2(0.36f,0.33f), Glyph="solo" },
                    new Item { Key="coop", Name="联机房间", Desc="与队友合作\n最多 4 人同场",
                        Accent=Purple, LocalPos=new Vector3(0.20f,-0.03f,0f), Size=new Vector2(0.36f,0.33f), Glyph="coop" },
                });
                break;

            case Page.Coop:
                _title.text = "联 机 房 间";
                SetSub(BackendClient.Online
                    ? "已登录 " + BackendClient.Username + " · 房主负责战斗结算"
                    : "后端离线，联机可能不可用");
                float x0 = -0.31f;
                AddRange(new[]
                {
                    new Item { Key="quick", Name="快速匹配", Desc="自动进入\n人数最少房间",
                        Accent=Blue, LocalPos=new Vector3(x0,-0.015f,0f), Size=new Vector2(0.27f,0.30f), Glyph="coop" },
                    new Item { Key="create", Name="创建房间", Desc="新建房间\n成为房主",
                        Accent=Green, LocalPos=new Vector3(x0+0.31f,-0.015f,0f), Size=new Vector2(0.27f,0.30f), Glyph="solo" },
                    new Item { Key="code", Name="房间码", Desc="输入 4 位\n数字加入",
                        Accent=Amber, LocalPos=new Vector3(x0+0.62f,-0.015f,0f), Size=new Vector2(0.27f,0.30f), Glyph="arrow" },
                    new Item { Key="back", Name="返回模式选择", Desc="",
                        Accent=new Color(0.62f,0.70f,0.82f), LocalPos=new Vector3(0f,-0.235f,0f), Size=new Vector2(0.30f,0.055f), Back=true, Glyph="arrow" },
                });
                break;

            case Page.Code:
                _title.text = "输 入 房 间 码";
                SetSub("房间码  " + _code.PadRight(4, '_') + "   （4 位数字）");
                BuildKeypad();
                break;

            case Page.Waiting:
                _title.text = "正 在 连 接";
                SetSub("正在加入联机房间…");
                AddRange(new[]
                {
                    new Item { Key="back", Name="取消并返回", Desc="",
                        Accent=new Color(0.62f,0.70f,0.82f), LocalPos=new Vector3(0f,-0.225f,0f), Size=new Vector2(0.30f,0.055f), Back=true, Glyph="arrow" },
                });
                break;

            case Page.Failed:
                _title.text = "连 接 失 败";
                SetSub(string.IsNullOrEmpty(CoopClient.LastError) ? "联机服务不可用" : CoopClient.LastError);
                AddRange(new[]
                {
                    new Item { Key="retry", Name="重试", Desc="重新连接",
                        Accent=Amber, LocalPos=new Vector3(-0.155f,-0.005f,0f), Size=new Vector2(0.28f,0.28f) },
                    new Item { Key="solo", Name="单人开始", Desc="离线直接开局",
                        Accent=Green, LocalPos=new Vector3(0.155f,-0.005f,0f), Size=new Vector2(0.28f,0.28f), Glyph="solo" },
                    new Item { Key="back", Name="返回模式选择", Desc="",
                        Accent=new Color(0.62f,0.70f,0.82f), LocalPos=new Vector3(0f,-0.225f,0f), Size=new Vector2(0.30f,0.055f), Back=true, Glyph="arrow" },
                });
                break;
        }
    }

    void SetSub(string t) { if (_sub != null) _sub.text = t; }

    void BuildKeypad()
    {
        // 4 列 x 3 行数字盘 + 底部返回，全部挂在面板根下，跟随头部一起移动
        string[] labels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "删除", "确定" };
        string[] keys = { "d1", "d2", "d3", "d4", "d5", "d6", "d7", "d8", "d9", "d0", "del", "ok" };
        var items = new List<Item>();
        for (int i = 0; i < 12; i++)
        {
            int c = i % 4, r = i / 4;
            Color a = keys[i] == "ok" ? Green : keys[i] == "del" ? Amber : Blue;
            items.Add(new Item
            {
                Key = keys[i], Name = labels[i], Desc = "", Accent = a,
                LocalPos = new Vector3((c - 1.5f) * 0.155f, 0.075f - r * 0.095f, 0f),
                Size = new Vector2(0.135f, 0.088f),
            });
        }
        items.Add(new Item
        {
            Key = "back", Name = "返回联机菜单", Desc = "", Accent = new Color(0.62f, 0.70f, 0.82f),
            LocalPos = new Vector3(0f, -0.215f, 0f), Size = new Vector2(0.32f, 0.055f), Back = true, Glyph = "arrow",
        });
        AddRange(items.ToArray());
    }

    void AddRange(Item[] items)
    {
        foreach (var it in items) _cards.Add(BuildCard(it));
    }

    GameObject BuildCard(Item it)
    {
        var root = new GameObject("Btn_" + it.Key);
        root.transform.SetParent(transform, false);
        root.transform.localPosition = it.LocalPos;
        root.transform.localRotation = Quaternion.identity;

        // 发光外框（hover 时 SetHover 会加亮）
        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "Frame";
        frame.transform.SetParent(root.transform, false);
        frame.transform.localScale = new Vector3(it.Size.x + 0.012f, it.Size.y + 0.012f, 0.004f);
        frame.transform.localPosition = new Vector3(0f, 0f, 0.007f);
        Kill(frame.GetComponent<Collider>());
        var fm = new Material(Shader.Find("Standard"));
        fm.color = it.Accent * 0.22f;
        fm.EnableKeyword("_EMISSION");
        fm.SetColor("_EmissionColor", it.Accent * 0.9f);
        frame.GetComponent<Renderer>().sharedMaterial = fm;
        _frameMats.Add(fm);

        // 卡片面：深色磨砂
        var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
        face.name = "Face";
        face.transform.SetParent(root.transform, false);
        face.transform.localScale = new Vector3(it.Size.x, it.Size.y, 0.004f);
        Kill(face.GetComponent<Collider>());
        var cm = new Material(Shader.Find("Standard"));
        cm.color = new Color(0.085f, 0.095f, 0.15f);
        cm.EnableKeyword("_EMISSION");
        cm.SetColor("_EmissionColor", new Color(0.025f, 0.035f, 0.065f));
        face.GetComponent<Renderer>().sharedMaterial = cm;

        bool small = it.Size.y < 0.12f;
        bool narrow = it.Size.x < 0.30f;

        if (it.Back)
        {
            // 返回条：左箭头 + 居中文字，整体矮条
            AddGlyph(root.transform, "arrow", new Vector3(-it.Size.x * 0.5f + 0.055f, 0f, -0.004f),
                it.Accent, 0.026f);
            MakeCardText(root.transform, new Vector3(0.012f, 0f, -0.004f),
                it.Name, 0.0052f, 64, Color.white, FontStyle.Bold);
        }
        else
        {
            // 顶部 accent 色条（渐变亮），给卡片一个"标题栏"
            var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
            top.name = "Accent Top";
            top.transform.SetParent(root.transform, false);
            top.transform.localScale = new Vector3(it.Size.x - 0.01f, 0.006f, 0.003f);
            top.transform.localPosition = new Vector3(0f, it.Size.y * 0.5f - 0.012f, -0.002f);
            Kill(top.GetComponent<Collider>());
            var tm = new Material(Shader.Find("Standard"));
            tm.color = it.Accent * 0.9f;
            tm.EnableKeyword("_EMISSION");
            tm.SetColor("_EmissionColor", it.Accent * 1.35f);
            top.GetComponent<Renderer>().sharedMaterial = tm;

            if (!string.IsNullOrEmpty(it.Glyph))
                AddGlyph(root.transform, it.Glyph, new Vector3(0f, small ? 0f : 0.06f, -0.004f),
                    it.Accent, small ? 0.020f : 0.038f);

            // 矮卡（数字键）名称居中；高卡名称靠上、下方留描述。
            float nameY = small ? 0f : (!string.IsNullOrEmpty(it.Glyph) ? -0.005f : 0.035f);
            MakeCardText(root.transform, new Vector3(0f, nameY, -0.004f),
                it.Name, small ? 0.0050f : narrow ? 0.0052f : 0.0060f, 64, Color.white, FontStyle.Bold);
            if (!string.IsNullOrEmpty(it.Desc))
                MakeCardText(root.transform, new Vector3(0f, -0.062f, -0.004f),
                    it.Desc, narrow ? 0.0042f : 0.0043f, 48,
                    new Color(0.74f, 0.78f, 0.86f), FontStyle.Normal);
        }

        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(it.Size.x, it.Size.y, 0.03f);
        box.center = new Vector3(0f, 0f, 0.004f);
        _colliders.Add(box);
        _keys.Add(it.Key);
        _baseColors.Add(it.Accent);
        return root;
    }

    /// <summary>用几块发光几何体拼出简洁图标（单人=人形、联机=网络节点、箭头=返回）。</summary>
    void AddGlyph(Transform parent, string glyph, Vector3 pos, Color accent, float s)
    {
        var holder = new GameObject("Glyph_" + glyph);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = pos;
        holder.transform.localRotation = Quaternion.identity;
        var gm = new Material(Shader.Find("Standard"));
        gm.color = accent;
        gm.EnableKeyword("_EMISSION");
        gm.SetColor("_EmissionColor", accent * 1.5f);

        if (glyph == "solo")
        {
            // 头 + 身体：一个小方块头 + 一个竖条身体
            AddGlyphCube(holder.transform, gm, new Vector3(0f, s * 0.45f, 0f), new Vector3(s * 0.55f, s * 0.55f, s * 0.3f));
            AddGlyphCube(holder.transform, gm, new Vector3(0f, -s * 0.22f, 0f), new Vector3(s * 0.72f, s * 0.72f, s * 0.3f));
        }
        else if (glyph == "coop")
        {
            // 三个节点 + 两条连线：中间大、两侧小
            AddGlyphCube(holder.transform, gm, new Vector3(0f, s * 0.25f, 0f), new Vector3(s * 0.5f, s * 0.5f, s * 0.3f));
            AddGlyphCube(holder.transform, gm, new Vector3(-s * 0.6f, -s * 0.35f, 0f), new Vector3(s * 0.38f, s * 0.38f, s * 0.3f));
            AddGlyphCube(holder.transform, gm, new Vector3(s * 0.6f, -s * 0.35f, 0f), new Vector3(s * 0.38f, s * 0.38f, s * 0.3f));
            AddGlyphCube(holder.transform, gm, new Vector3(-s * 0.3f, 0f, 0f), new Vector3(s * 0.55f, s * 0.09f, s * 0.2f), -38f);
            AddGlyphCube(holder.transform, gm, new Vector3(s * 0.3f, 0f, 0f), new Vector3(s * 0.55f, s * 0.09f, s * 0.2f), 38f);
        }
        else if (glyph == "arrow")
        {
            // 左箭头：横杆 + 两条斜边
            AddGlyphCube(holder.transform, gm, new Vector3(s * 0.15f, 0f, 0f), new Vector3(s * 1.1f, s * 0.18f, s * 0.25f));
            AddGlyphCube(holder.transform, gm, new Vector3(-s * 0.35f, s * 0.24f, 0f), new Vector3(s * 0.72f, s * 0.18f, s * 0.25f), -45f);
            AddGlyphCube(holder.transform, gm, new Vector3(-s * 0.35f, -s * 0.24f, 0f), new Vector3(s * 0.72f, s * 0.18f, s * 0.25f), 45f);
        }
    }

    void AddGlyphCube(Transform parent, Material mat, Vector3 pos, Vector3 scale, float zRot = 0f)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.transform.SetParent(parent, false);
        c.transform.localPosition = pos;
        c.transform.localScale = scale;
        c.transform.localRotation = Quaternion.Euler(0f, 0f, zRot);
        Kill(c.GetComponent<Collider>());
        c.GetComponent<Renderer>().sharedMaterial = mat;
    }

    static void MakeCardText(Transform parent, Vector3 localPos, string text,
                             float charSize, int fontSize, Color color, FontStyle style)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.text = text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = color;
        tm.fontStyle = style;
    }

    // ---------- 交互 ----------

    void Update()
    {
        if (_done) return;

        // 水平柔和跟随，低头/抬头不把面板拽走
        SnapToHead();
        transform.position = Vector3.Lerp(transform.position, _targetPos, 1f - Mathf.Exp(-FollowLerp * Time.deltaTime));
        transform.rotation = Quaternion.Slerp(transform.rotation, _targetRot, 1f - Mathf.Exp(-FollowLerp * Time.deltaTime));

        // 先推进选择动画（各页面统一，包括 Waiting 页的"取消返回"）
        if (_pickTimer > 0f)
        {
            _pickTimer -= Time.deltaTime;
            if (_picked >= 0 && _picked < _cards.Count)
            {
                float k = 1f - Mathf.Clamp01(_pickTimer / 0.20f);
                _cards[_picked].transform.localScale = Vector3.one * (1f + k * 0.12f);
            }
            if (_pickTimer <= 0f) FirePicked();
            return;
        }

        // 等待页：每帧检查进房/超时；同时保留下面的卡片交互，让"取消返回"也能点
        if (_screen == Page.Waiting) TickWaiting();

        bool confirmDown = ConfirmDown();
        int rayIndex;
        float rayDist;
        bool hasRay = TryHandRay(out rayIndex, out rayDist);

        int nearIndex = -1;
        float nearDist = float.MaxValue;
        for (int i = 0; i < _cards.Count; i++)
        {
            float d = HandDistance(_cards[i].transform.position);
            if (d < nearDist) { nearDist = d; nearIndex = i; }
        }

#if UNITY_EDITOR || UNITY_STANDALONE
        int mouseIndex;
        bool mouseDown;
        if (TryMouse(out mouseIndex, out mouseDown))
        {
            SetHover(mouseIndex);
            if (mouseDown) { Pick(mouseIndex); return; }
        }
        else
#endif
        if (hasRay)
        {
            SetHover(rayIndex);
            if (confirmDown) { Pick(rayIndex); return; }
        }
        else
        {
            SetHover(nearIndex >= 0 && nearDist < 0.20f ? nearIndex : -1);
            if (nearIndex >= 0 && nearDist < 0.10f) { Pick(nearIndex); return; }
        }
    }

    void TickWaiting()
    {
        if (CoopClient.InRoom)
        {
            // 房间号放到醒目的标题位，让房主看清后分享给队友（不再只是小字副标题一闪而过）
            _title.text = "房间 " + CoopClient.RoomCode;
            SetSub(CoopClient.MemberCount + "/4  "
                   + (CoopClient.IsHost ? "[房主] 把房间号告诉队友" : "[队员] 等待房主开局"));
            // 稍等一下让 room 广播的成员列表到位，再开局。
            // 统一延长到 2.5s（各端一致，不改变相对时序），给房主留出看清/分享房间号的时间。
            float t = Time.realtimeSinceStartup - _waitStart;
            if (t > 2.5f) Finish("coop");
            return;
        }
        SetSub("正在加入联机房间…  " + (Time.realtimeSinceStartup - _waitStart).ToString("F0") + "s");
        if (!string.IsNullOrEmpty(CoopClient.LastError) || Time.realtimeSinceStartup - _waitStart > 12f)
            Show(Page.Failed);
    }

    bool TryHandRay(out int index, out float distance)
    {
        index = -1;
        distance = float.MaxValue;
        if (LeftHand != null) RayOnCards(LeftHand.position, LeftHand.forward, ref index, ref distance);
        if (RightHand != null) RayOnCards(RightHand.position, RightHand.forward, ref index, ref distance);
        return index >= 0;
    }

    void RayOnCards(Vector3 origin, Vector3 dir, ref int bestIndex, ref float bestDist)
    {
        if (dir.sqrMagnitude < 1e-6f) return;
        dir.Normalize();
        for (int i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            if (card == null || !card.activeSelf) continue;
            Transform ct = card.transform;
            Vector3 n = ct.forward;
            float denom = Vector3.Dot(dir, n);
            if (Mathf.Abs(denom) < 1e-4f) continue;
            float t = Vector3.Dot(ct.position - origin, n) / denom;
            if (t <= 0f || t >= bestDist) continue;
            Vector3 local = ct.InverseTransformPoint(origin + dir * t);
            var box = _colliders[i];
            if (Mathf.Abs(local.x) <= box.size.x * 0.5f + 0.015f
             && Mathf.Abs(local.y) <= box.size.y * 0.5f + 0.015f)
            {
                bestIndex = i;
                bestDist = t;
            }
        }
    }

    bool ConfirmDown()
    {
        bool held = ConfirmHeld();
        bool down = held && !_confirmLatch;
        _confirmLatch = held;
        return down;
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

#if UNITY_EDITOR || UNITY_STANDALONE
    bool TryMouse(out int index, out bool mouseDown)
    {
        index = -1;
        mouseDown = false;
        var cam = Camera.main;
        if (cam == null || _colliders.Count == 0) return false;
        var ray = cam.ScreenPointToRay(Input.mousePosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 20f)) return false;
        int idx = _colliders.IndexOf(hit.collider as BoxCollider);
        if (idx < 0) return false;
        index = idx;
        mouseDown = Input.GetMouseButtonDown(0);
        return true;
    }
#endif

    void SetHover(int index)
    {
        if (_hover == index) return;
        _hover = index;
        for (int i = 0; i < _frameMats.Count; i++)
        {
            bool on = i == index;
            Color b = i < _baseColors.Count ? _baseColors[i] : Color.cyan;
            _frameMats[i].SetColor("_EmissionColor",
                on ? new Color(1f, 0.85f, 0.40f) * 1.3f : b * 0.9f);
            if (i < _cards.Count && _cards[i] != null)
                _cards[i].transform.localScale = Vector3.one * (on ? 1.07f : 1f);
        }
    }

    void Pick(int index)
    {
        if (index < 0 || index >= _cards.Count) return;
        _picked = index;
        _pickTimer = 0.20f;
        for (int i = 0; i < _cards.Count; i++)
            if (i != index) _cards[i].SetActive(false);
    }

    void FirePicked()
    {
        string key = _picked >= 0 && _picked < _keys.Count ? _keys[_picked] : "";
        _picked = -1;
        _pickTimer = -1f;
        Handle(key);
    }

    void Handle(string key)
    {
        switch (key)
        {
            case "solo":
                CoopClient.DisableCoop();
                Finish("solo");
                break;
            case "coop":
                Show(Page.Coop);
                break;
            case "back":
                // 从联机子流程返回：断开联机，避免残留连接继续尝试进房；回到对应上一级
                if (_screen == Page.Waiting || _screen == Page.Failed || _screen == Page.Code)
                    CoopClient.DisableCoop();
                Show(_screen == Page.Code ? Page.Coop : Page.Mode);
                break;
            case "quick":
            case "create":
                _coopMode = key;
                StartCoop(key);
                break;
            case "code":
                _code = "";
                Show(Page.Code);
                break;
            case "retry":
                StartCoop(_coopMode);
                break;
            case "del":
                if (_code.Length > 0) _code = _code.Substring(0, _code.Length - 1);
                Show(Page.Code);
                break;
            case "ok":
                if (_code.Length == 4)
                {
                    _coopMode = "join:" + _code;
                    StartCoop(_coopMode);
                }
                else { SetSub("请输入 4 位房间码  " + _code.PadRight(4, '_')); }
                break;
            default:
                if (key.StartsWith("d") && key.Length == 2 && _code.Length < 4)
                {
                    _code += key[1];
                    if (_code.Length == 4) _coopMode = "join:" + _code;
                    Show(Page.Code);
                }
                break;
        }
    }

    void StartCoop(string mode)
    {
        CoopClient.EnableCoop(mode);
        _waitStart = Time.realtimeSinceStartup;
        Show(Page.Waiting);
    }

    void Finish(string mode)
    {
        if (_done) return;
        _done = true;
        ClearCards();
        gameObject.SetActive(false);
        if (OnDone != null) OnDone(mode);
    }

    void ClearCards()
    {
        for (int i = 0; i < _cards.Count; i++) Kill(_cards[i]);
        for (int i = 0; i < _frameMats.Count; i++) Kill(_frameMats[i]);
        _cards.Clear();
        _colliders.Clear();
        _frameMats.Clear();
        _keys.Clear();
        _baseColors.Clear();
        _hover = -1;
    }

    float HandDistance(Vector3 p)
    {
        float d = float.MaxValue;
        if (LeftHand != null) d = Mathf.Min(d, Vector3.Distance(LeftHand.position, p));
        if (RightHand != null) d = Mathf.Min(d, Vector3.Distance(RightHand.position, p));
        return d;
    }

    static void Kill(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    void OnDestroy()
    {
        _cards.Clear();
        _colliders.Clear();
        _frameMats.Clear();
        _keys.Clear();
        _baseColors.Clear();
    }
}
