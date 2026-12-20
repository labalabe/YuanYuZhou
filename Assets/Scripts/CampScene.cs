using UnityEngine;

/// <summary>
/// 复活点篝火场景：用 Resources/Camp/camp_pack.fbx（石圈+火焰+铁吊架）。
/// 固定在开局复活点附近的小块空地上，常驻显示（所有阶段都在），带脉动火光。
/// 用它替换掉复活点原本的那块程序化石头；无碰撞体，不挡移动/射线。
/// </summary>
public class CampScene : MonoBehaviour
{
    // 复活点固定位置：玩家出生在原点朝 +Z，篝火放在前方 2m 的小空地
    public const float SpotX = 0f;
    public const float SpotZ = 2.0f;
    // 清掉这块空地周围的程序化石头（替换掉原来的石头）
    public const float ClearRadius = 2.6f;

    const float Scale = 1.05f;         // 比之前更小（原 1.8），贴近复活点装饰的尺寸
    // FBX 根节点已把模型底部对齐到本地 y=0（实测 prefab 本地 min.y≈0），
    // 之前误按 min.y≈-0.66 抬高 0.66*Scale，导致篝火整个浮在空中。这里直接贴地。
    const float GroundOffset = 0f;

    GameObject _fire;
    Light _light;
    float _t;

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
        _light.range = 6f;
        _light.intensity = 2.2f;
        _light.shadows = LightShadows.None;

        Place();
    }

    void Place()
    {
        if (_fire == null) return;
        float ground = ForestBuilder.TerrainHeight(SpotX, SpotZ);
        _fire.transform.position = new Vector3(SpotX, ground + GroundOffset * Scale, SpotZ);
        // 铁吊架朝向玩家出生点（模型吊架朝 +Z，转 180° 面向原点）
        _fire.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
    }

    void Update()
    {
        if (_light == null) return;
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
