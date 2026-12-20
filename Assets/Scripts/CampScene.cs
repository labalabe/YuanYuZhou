using UnityEngine;

/// <summary>
/// 营地篝火场景：用 Resources/Camp/camp_pack.fbx（石圈+火焰+铁吊架）。
/// 只在选牌阶段（开局配置 / 营地强化牌）出现，放在玩家前方地面，带脉动火光；
/// 战斗 / 结算 / 菜单隐藏。篝火无碰撞体，不遮挡卡牌射线交互。
/// </summary>
public class CampScene : MonoBehaviour
{
    public Transform Player;   // rig（地面位置 + 朝向）
    public Transform Head;     // 相机（取眼高）

    const float Scale = 1.8f;          // 篝火放大倍数（原高约 1.19m → 约 2.1m）
    const float GroundOffset = 0.66f;  // 模型底部相对原点的下沉量（min.y ≈ -0.66）
    const float PlaceDistance = 2.8f;  // 摆放在玩家前方多远（卡牌在 1.1m，篝火在其后）

    GameObject _fire;
    Light _light;
    bool _active;
    float _t;

    /// <summary>由 ZombieGameManager 每帧状态驱动；从隐藏切到显示时重新摆位。</summary>
    public void SetActive(bool on)
    {
        if (on == _active) return;
        _active = on;
        if (_fire != null) _fire.SetActive(on);
        if (on) Place();
    }

    void Awake() { Build(); }

    /// <summary>编辑模式预览可手动反射调用。</summary>
    public void Build()
    {
        if (_fire != null) return;
        var prefab = Resources.Load<GameObject>("Camp/camp_pack");
        if (prefab == null) return;

        // FBX 根节点自带 scale=100 / rotation=(270,0,0)（FBX→Unity 坐标轴转换），
        // 绝不能覆盖它的 localScale。用 wrapper 承载我们的缩放/朝向，prefab 实例原样做子节点。
        _fire = new GameObject("Camp Fire");
        _fire.transform.SetParent(transform, false);
        _fire.transform.localScale = Vector3.one * Scale;    // 缩放只作用于 wrapper，不动 prefab 的 100 倍
        var model = Instantiate(prefab);
        model.transform.SetParent(_fire.transform, false);   // 保留 prefab 原始 localTransform

        // 去碰撞体：篝火不挡移动、不挡射线
        var cols = _fire.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++) Kill(cols[i]);
        var rs = _fire.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rs.Length; i++)
        {
            rs[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rs[i].receiveShadows = false;
        }

        // 暖色火光：放在火焰位置上方，随火苗脉动
        var lightGo = new GameObject("Camp Fire Light");
        lightGo.transform.SetParent(_fire.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, (0.52f + 0.66f) * 0.5f, 0.15f);
        _light = lightGo.AddComponent<Light>();
        _light.type = LightType.Point;
        _light.color = new Color(1f, 0.52f, 0.20f);
        _light.range = 7f;
        _light.intensity = 2.2f;
        _light.shadows = LightShadows.None;

        _fire.SetActive(false);
        Place();
    }

    void Place()
    {
        if (_fire == null) return;
        Vector3 origin = Player != null ? Player.position : Vector3.zero;
        Vector3 fwd = Head != null ? Head.forward : (Player != null ? Player.forward : Vector3.forward);
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();

        float x = origin.x + fwd.x * PlaceDistance;
        float z = origin.z + fwd.z * PlaceDistance;
        // 靠近边界时往场地中心收，避免篝火落到森林外
        x = Mathf.Clamp(x, -ForestBuilder.MoveLimit + 2f, ForestBuilder.MoveLimit - 2f);
        z = Mathf.Clamp(z, -ForestBuilder.MoveLimit + 2f, ForestBuilder.MoveLimit - 2f);
        float ground = ForestBuilder.TerrainHeight(x, z);
        _fire.transform.position = new Vector3(x, ground + GroundOffset * Scale, z);
        // 铁吊架朝向玩家（模型吊架朝 +Z，转 180° 面向玩家）
        _fire.transform.rotation = Quaternion.LookRotation(-fwd, Vector3.up);
    }

    void Update()
    {
        if (!_active || _light == null) return;
        _t += Time.deltaTime;
        // 火光轻微闪烁：两个不同频率叠加，比单一正弦更自然
        float flicker = 0.82f + 0.13f * Mathf.Sin(_t * 7.3f) + 0.09f * Mathf.Sin(_t * 13.7f + 1.2f);
        _light.intensity = 2.2f * flicker;
    }

    void OnDestroy()
    {
        if (_fire != null) Kill(_fire);
    }

    static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }
}
