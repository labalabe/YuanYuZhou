using System.Text;
using UnityEngine;

/// <summary>
/// 背包面板：每次清完一波回到营地时出现在玩家左侧，展示当前核心数值和已获得的词条。
/// 面板跟随头部（始终悬在左前方），只读、不需要交互；
/// 战斗开始 / 开局选武器 / 结算时由 ZombieGameManager 调用 Hide() 收起。
/// </summary>
public class BackpackUI : MonoBehaviour
{
    public Transform Head;
    public ZombieGameManager Game;

    const float PanelW = 0.46f;
    const float PanelH = 0.68f;

    bool _visible;
    GameObject _root;
    TextMesh _body;
    Material _frameMat;
    int _lastOwned = -1;
    int _lastHpCap = -1;

    public bool IsVisible { get { return _visible; } }

    public void Show()
    {
        if (Head == null) return;
        if (_root == null) Build();
        _visible = true;
        _root.SetActive(true);
        _lastOwned = -1;
        _lastHpCap = -1;
        Layout();
        RebuildText();
    }

    public void Hide()
    {
        _visible = false;
        if (_root != null) _root.SetActive(false);
    }

    void OnDestroy()
    {
        if (_root != null) Kill(_root);
        if (_frameMat != null) Kill(_frameMat);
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
        _root = new GameObject("Backpack Panel");
        _root.transform.SetParent(transform, false);

        // 发光边框 + 深色面板：与选牌卡面同一视觉语言，但用暖金色区分"背包"
        Color accent = new Color(1f, 0.82f, 0.45f);
        var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
        frame.name = "Frame";
        frame.transform.SetParent(_root.transform, false);
        frame.transform.localScale = new Vector3(PanelW + 0.014f, PanelH + 0.014f, 0.004f);
        frame.transform.localPosition = new Vector3(0f, 0f, 0.006f);
        Kill(frame.GetComponent<Collider>());
        _frameMat = new Material(Shader.Find("Standard"));
        _frameMat.color = accent * 0.22f;
        _frameMat.EnableKeyword("_EMISSION");
        _frameMat.SetColor("_EmissionColor", accent * 0.85f);
        frame.GetComponent<Renderer>().sharedMaterial = _frameMat;

        var face = GameObject.CreatePrimitive(PrimitiveType.Cube);
        face.name = "Face";
        face.transform.SetParent(_root.transform, false);
        face.transform.localScale = new Vector3(PanelW, PanelH, 0.004f);
        Kill(face.GetComponent<Collider>());
        var faceMat = new Material(Shader.Find("Standard"));
        faceMat.color = new Color(0.055f, 0.05f, 0.085f);
        face.GetComponent<Renderer>().sharedMaterial = faceMat;

        // 顶部搭扣：两条小横条，看起来像背包带
        for (int i = -1; i <= 1; i += 2)
        {
            var strap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strap.name = "Strap";
            strap.transform.SetParent(_root.transform, false);
            strap.transform.localScale = new Vector3(0.055f, 0.012f, 0.006f);
            strap.transform.localPosition = new Vector3(i * 0.12f, PanelH * 0.5f + 0.002f, 0.004f);
            Kill(strap.GetComponent<Collider>());
            var sm = new Material(Shader.Find("Standard"));
            sm.color = accent * 0.55f;
            sm.EnableKeyword("_EMISSION");
            sm.SetColor("_EmissionColor", accent * 0.5f);
            strap.GetComponent<Renderer>().sharedMaterial = sm;
        }

        float leftX = -PanelW * 0.5f + 0.032f;
        MakeText(_root.transform, new Vector3(leftX, PanelH * 0.5f - 0.045f, -0.004f), "背包 · 当前状态",
                 0.0068f, 64, new Color(1f, 0.88f, 0.58f), FontStyle.Bold, TextAnchor.MiddleLeft);

        // 分隔条
        var divider = GameObject.CreatePrimitive(PrimitiveType.Cube);
        divider.name = "Divider";
        divider.transform.SetParent(_root.transform, false);
        divider.transform.localScale = new Vector3(PanelW - 0.064f, 0.0024f, 0.003f);
        divider.transform.localPosition = new Vector3(0f, PanelH * 0.5f - 0.068f, -0.003f);
        Kill(divider.GetComponent<Collider>());
        var dm = new Material(Shader.Find("Standard"));
        dm.color = accent * 0.6f;
        dm.EnableKeyword("_EMISSION");
        dm.SetColor("_EmissionColor", accent * 0.7f);
        divider.GetComponent<Renderer>().sharedMaterial = dm;

        _body = MakeText(_root.transform, new Vector3(leftX, PanelH * 0.5f - 0.086f, -0.004f), "",
                         0.0052f, 48, new Color(0.86f, 0.88f, 0.94f), FontStyle.Normal, TextAnchor.UpperLeft);
    }

    static TextMesh MakeText(Transform parent, Vector3 localPos, string text, float charSize, int fontSize,
                             Color color, FontStyle style, TextAnchor anchor)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        // 卡面正面朝 -Z（朝玩家），TextMesh 的正面也在 -Z，所以保持 identity
        go.transform.localRotation = Quaternion.identity;
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.text = text;
        tm.fontSize = fontSize;
        tm.characterSize = charSize;
        tm.anchor = anchor;
        tm.alignment = TextAlignment.Left;
        tm.color = color;
        tm.fontStyle = style;
        return tm;
    }

    void LateUpdate()
    {
        if (!_visible || Head == null) return;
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

    void Layout()
    {
        Vector3 headPos = Head.position;
        Vector3 fwd = Head.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 left = Vector3.Cross(fwd, Vector3.up);    // fwd=+Z → 左 = -X
        Vector3 pos = headPos + fwd * 0.95f + left * 0.60f;
        pos.y = headPos.y - 0.12f;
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
