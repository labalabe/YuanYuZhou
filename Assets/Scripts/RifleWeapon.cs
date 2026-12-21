using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

public enum GunKind { Rifle, Assault, Shotgun }

/// <summary>
/// Right-hand firearm: hitscan fire, hold grip to aim (FOV zoom), A/B to reload.
/// 三种型号共用一套逻辑：步枪/突击步枪单发，霰弹枪一次多弹丸。
/// Aims from the headset camera so targets are easy to hit in VR.
/// </summary>
public class RifleWeapon : MonoBehaviour
{
    public Transform Hand;
    public Camera AimCamera;
    public HitFeedback Feedback;
    /// <summary>XR Origin root; its colliders are ignored so the shot never stops on the player.</summary>
    public Transform PlayerRoot;

    [Header("Gun")]
    public GunKind kind = GunKind.Rifle;

    public int baseMagazineSize = 30;
    public float baseReloadTime = 1.4f;
    /// <summary>运行时生效值，已叠加词条。HUD 读这个。</summary>
    public int magazineSize = 30;
    public float reloadTime = 1.4f;
    public float damage = 26f;
    public float headshotMultiplier = 2.0f;
    public float fireInterval = 0.18f;

    [Header("瞄准吸附")]
    public bool aimAssist = true;
    /// <summary>准星与僵尸（头部或胸口）的夹角在此范围内才会被吸</summary>
    public float aimAssistDegrees = 8f;
    /// <summary>吸附强度：0 不吸，1 完全对准</summary>
    [Range(0f, 1f)] public float aimAssistStrength = 0.65f;
    public float aimAssistRange = 30f;

    // 手枪模型尺寸（用于进化配件定位）
    float _pistolLen = 0.30f;
    float _pistolZ0 = 0.02f;
    float _pistolYTop = 0.13f;
    public float range = 70f;

    int _ammo;
    bool _reloading;
    bool _aiming;
    int _pellets = 1;
    float _spreadDeg;
    GameObject _rifleRoot;
    Transform _muzzle;
    Vector3 _rifleBasePos;
    Quaternion _rifleBaseRot = Quaternion.Euler(-5f, 0f, 0f);
    float _recoil;
    GameObject _crosshair;
    GameObject _flash;
    float _flashTimer;
    float _nextFire;
    float _regenAcc;      // AMMO REGEN 计时器

    // ---- 换弹动作 ----
    GameObject _magazine;
    Vector3 _magHomePos;
    Quaternion _magHomeRot = Quaternion.identity;
    float _reloadT = -1f;          // 0..1 换弹进度；<0 表示不在换弹
    bool _sfxMagOut, _sfxMagIn, _sfxRack;

    // ---- 等离子炮待机放电 ----
    float _plasmaZapTimer;
    // 换弹时抬枪内翻的偏移：抬高到视野中下部，保证弹匣滑出/推入全程可见
    static readonly Vector3 ReloadPosePos = new Vector3(-0.060f, 0.270f, -0.040f);
    static readonly Vector3 ReloadPoseEuler = new Vector3(-8f, -20f, -56f);
    const float MagDrop = 0.13f;   // 弹匣滑出 / 推入的距离（米）

    // 换弹时间轴（按进度 0..1，实际时长由 reloadTime 缩放）
    const float ReloadTiltIn = 0.16f;      // 抬枪内翻
    const float ReloadTiltOut = 0.84f;     // 回正
    const float ReloadMagOut0 = 0.20f, ReloadMagOut1 = 0.36f;   // 旧弹匣落出
    const float ReloadMagIn0 = 0.48f, ReloadMagIn1 = 0.68f;     // 新弹匣推入
    const float ReloadRack0 = 0.74f, ReloadRack1 = 0.88f;       // 上膛顿挫

    enum ReloadStyle { Pistol, Plasma, Rifle }

    static bool _loggedSupport;
    float _noDeviceTime;
    bool _warnedNoDevice;
    readonly RaycastHit[] _hits = new RaycastHit[24];
    readonly List<RaycastHit> _railBuf = new List<RaycastHit>(16);
    readonly HashSet<Zombie> _railSet = new HashSet<Zombie>();
    readonly HashSet<Zombie> _blastSeen = new HashSet<Zombie>();
    readonly HashSet<Zombie> _ricochetSeen = new HashSet<Zombie>();
    // 激光贯穿路径上已经吃到伤害的僵尸：弹跳弹不能再弹回这些目标，否则激光会自我重复弹射
    readonly HashSet<Zombie> _railRicochetEx = new HashSet<Zombie>();
    static readonly Color RicochetColor = new Color(1f, 0.82f, 0.35f);

    TextMesh _ammoText;       // 枪身旁的剩余弹药数字
    string _ammoShown;

    /// <summary>射击起点：枪口（模型没建好时退回相机/手）。</summary>
    Vector3 MuzzleOrigin
    {
        get
        {
            if (_muzzle != null) return _muzzle.position;
            if (AimCamera != null) return AimCamera.transform.position;
            return Hand != null ? Hand.position : transform.position;
        }
    }

    /// <summary>射击方向：枪管朝向（跟随手部俯仰）。</summary>
    Vector3 MuzzleDir
    {
        get
        {
            if (_muzzle != null) return _muzzle.forward;
            if (AimCamera != null) return AimCamera.transform.forward;
            return Hand != null ? Hand.forward : transform.forward;
        }
    }

    public int Ammo { get { return _ammo; } }
    public bool IsReloading { get { return _reloading; } }

    void Start()
    {
        ApplyKindStats();
        _ammo = magazineSize;
        BuildRifle();
        BuildCrosshair();
    }

    /// <summary>切换枪种（步枪 / 突击步枪 / 霰弹枪），立即重建外观并补满弹药。</summary>
    public void SetKind(GunKind k)
    {
        kind = k;
        ApplyKindStats();
        _ammo = magazineSize;
        StopReloadState();
        if (_rifleRoot != null)
        {
            RuntimeUtil.Kill(_rifleRoot);
            _rifleRoot = null;
            _magazine = null;
            BuildRifle();
        }
    }

    /// <summary>整体显示/隐藏（只带刀时收起枪身和准星）。</summary>
    public void SetVisible(bool on)
    {
        enabled = on;
        if (_rifleRoot != null) _rifleRoot.SetActive(on);
        if (_crosshair != null) _crosshair.SetActive(on);
        if (_flash != null && !on) _flash.SetActive(false);
    }

    /// <summary>按枪种套基础数值，再叠加词条。</summary>
    void ApplyKindStats()
    {
        switch (kind)
        {
            case GunKind.Assault:
                baseMagazineSize = 45;
                baseReloadTime = 1.7f;
                damage = 22f;
                fireInterval = 0.075f;
                headshotMultiplier = 2.0f;
                _pellets = 1;
                _spreadDeg = 1.4f;
                break;

            case GunKind.Shotgun:
                baseMagazineSize = 6;
                baseReloadTime = 2.2f;
                damage = 18f;
                fireInterval = 0.55f;
                headshotMultiplier = 1.6f;
                _pellets = 8;
                _spreadDeg = 6f;
                break;

            default:
                baseMagazineSize = 30;
                baseReloadTime = 1.4f;
                damage = 26f;
                fireInterval = 0.18f;
                headshotMultiplier = 2.0f;
                _pellets = 1;
                _spreadDeg = 0f;
                break;
        }

        magazineSize = Mathf.RoundToInt((baseMagazineSize + Perks.MagazineBonus) * Perks.LoadoutGunMagMul);
        reloadTime = baseReloadTime * Perks.ReloadMul;
        fireInterval *= Perks.LoadoutGunRateMul;
        fireInterval *= Perks.GunFireRateMul;      // 过载核心：射速更快
    }

    /// <summary>
    /// 拿到进化卡后重建外观（枪身发光件、枪口能量环等）。
    /// 数值不用重建——FireRay 每发都从 Perks 读当前倍率。
    /// </summary>
    public void RebuildVisual()
    {
        StopReloadState();
        if (_rifleRoot != null)
        {
            RuntimeUtil.Kill(_rifleRoot);
            _rifleRoot = null;
            _magazine = null;
        }
        BuildRifle();
    }

    /// <summary>中断换弹动画（重建外观 / 切枪时调用，避免协程操作已销毁的弹匣）。</summary>
    void StopReloadState()
    {
        StopAllCoroutines();
        _reloading = false;
        _reloadT = -1f;
    }

    /// <summary>枪身旁的剩余弹药数字：VR 里平举或低头看枪就能看见（HUD 不再重复显示弹药）。</summary>
    void BuildAmmoLabel()
    {
        if (_rifleRoot == null) return;
        _ammoShown = null;
        var go = new GameObject("Ammo Label");
        go.transform.SetParent(_rifleRoot.transform, false);
        // 悬浮在手枪左上方；枪管朝 +Z，TextMesh 正面朝 -Z，正好面向持枪的玩家
        go.transform.localPosition = new Vector3(-0.078f, 0.115f, 0.11f);
        go.transform.localRotation = Quaternion.identity;
        var tm = go.AddComponent<TextMesh>();
        GameFont.Apply(tm);
        tm.fontSize = 64;
        tm.characterSize = 0.0056f;
        tm.anchor = TextAnchor.LowerCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = new Color(1f, 0.95f, 0.82f);
        _ammoText = tm;
        RefreshAmmoText();
    }

    void RefreshAmmoText()
    {
        if (_ammoText == null) return;
        string s = _reloading ? "换弹中" : (_ammo + "/" + magazineSize);
        if (s == _ammoShown) return;
        _ammoShown = s;
        _ammoText.text = s;
        if (_reloading) _ammoText.color = new Color(1f, 0.72f, 0.35f);
        else if (_ammo <= 0) _ammoText.color = new Color(1f, 0.35f, 0.30f);
        else if (_ammo <= Mathf.Max(1, magazineSize / 4)) _ammoText.color = new Color(1f, 0.78f, 0.38f);
        else _ammoText.color = new Color(1f, 0.95f, 0.82f);
    }

    /// <summary>拾荒者词条：击杀概率补弹药。</summary>
    public void RefillAmmo(int count)
    {
        if (count <= 0) return;
        _ammo = Mathf.Min(magazineSize, _ammo + count);
        _ammoShown = null;
        RefreshAmmoText();
    }

    /// <summary>词条变化后刷新弹匣容量与换弹速度。扩容时直接补满。</summary>
    public void ApplyPerks()
    {
        int prev = magazineSize;
        ApplyKindStats();
        if (magazineSize > prev) _ammo = magazineSize;
        else if (_ammo > magazineSize) _ammo = magazineSize;
    }

    void BuildRifle()
    {
        if (Hand == null) return;
        _rifleRoot = new GameObject("Rifle");
        _rifleRoot.transform.SetParent(Hand, false);
        _rifleRoot.transform.localPosition = new Vector3(0f, -0.02f, 0.16f);
        // 枪口瞄准后，这个俯仰角会直接变成弹道下偏，-8° 太明显，收到 -5°
        _rifleRoot.transform.localRotation = Quaternion.Euler(-5f, 0f, 0f);
        _rifleBasePos = _rifleRoot.transform.localPosition;
        _rifleBaseRot = _rifleRoot.transform.localRotation;
        _magazine = null;
        BuildAmmoLabel();

        // 等离子炮用的是设定稿做的面片，直接替代整套程序化几何
        if (Perks.IsPlasma)
        {
            BuildPlasmaShell();
            BuildReloadParts(ReloadStyle.Plasma);
            return;
        }

        // 有手枪模型就用模型；没有则继续走程序化几何
        if (BuildPistol())
        {
            if (Perks.IsOvercharge) BuildPistolEvoKit();
            else if (Perks.IsRailgun) BuildRailgunKit();
            BuildReloadParts(ReloadStyle.Pistol);
            return;
        }

        var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Receiver";
        body.transform.SetParent(_rifleRoot.transform, false);
        body.transform.localPosition = new Vector3(0f, 0f, 0.12f);
        body.transform.localScale = new Vector3(0.10f, 0.09f, 0.28f);
        RuntimeUtil.Kill(body.GetComponent<Collider>());
        // 枪身配色区分型号：突击偏冷蓝、霰弹偏木棕
        Color bodyColor = kind == GunKind.Assault ? new Color(0.14f, 0.17f, 0.24f)
                        : kind == GunKind.Shotgun ? new Color(0.30f, 0.19f, 0.12f)
                        : new Color(0.18f, 0.19f, 0.20f);
        body.GetComponent<Renderer>().sharedMaterial = GunMaterial(bodyColor);

        var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        barrel.name = "Barrel";
        barrel.transform.SetParent(_rifleRoot.transform, false);
        barrel.transform.localPosition = new Vector3(0f, 0.01f, 0.36f);
        barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        barrel.transform.localScale = new Vector3(0.022f, 0.16f, 0.022f);
        RuntimeUtil.Kill(barrel.GetComponent<Collider>());
        barrel.GetComponent<Renderer>().sharedMaterial = GunMaterial(new Color(0.28f, 0.29f, 0.31f));

        var stock = GameObject.CreatePrimitive(PrimitiveType.Cube);
        stock.name = "Stock";
        stock.transform.SetParent(_rifleRoot.transform, false);
        stock.transform.localPosition = new Vector3(0f, -0.03f, -0.06f);
        stock.transform.localScale = new Vector3(0.08f, 0.11f, 0.20f);
        RuntimeUtil.Kill(stock.GetComponent<Collider>());
        stock.GetComponent<Renderer>().sharedMaterial = GunMaterial(new Color(0.30f, 0.20f, 0.12f));

        var scope = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        scope.name = "Scope";
        scope.transform.SetParent(_rifleRoot.transform, false);
        scope.transform.localPosition = new Vector3(0f, 0.08f, 0.14f);
        scope.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        scope.transform.localScale = new Vector3(0.035f, 0.08f, 0.035f);
        RuntimeUtil.Kill(scope.GetComponent<Collider>());
        scope.GetComponent<Renderer>().sharedMaterial = GunMaterial(new Color(0.10f, 0.11f, 0.12f));

        var muzzleGo = new GameObject("Muzzle");
        muzzleGo.transform.SetParent(_rifleRoot.transform, false);
        muzzleGo.transform.localPosition = new Vector3(0f, 0.01f, 0.52f);
        _muzzle = muzzleGo.transform;

        // Muzzle flash: a small emissive sphere flashed for a few frames per shot.
        _flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _flash.name = "Muzzle Flash";
        RuntimeUtil.Kill(_flash.GetComponent<Collider>());
        _flash.transform.SetParent(_muzzle, false);
        _flash.transform.localScale = Vector3.one * 0.07f;
        Color flashCol = Perks.IsPlasma ? new Color(0.4f, 1f, 0.95f)
                       : Perks.IsOvercharge ? new Color(0.55f, 0.95f, 1f)
                       : Perks.IsRailgun ? new Color(1f, 0.45f, 0.82f)
                       : new Color(1f, 0.75f, 0.3f);
        _flash.GetComponent<Renderer>().sharedMaterial = Glow(flashCol, 2.2f);
        _flash.SetActive(false);

        BuildEvoKit();
        BuildReloadParts(ReloadStyle.Rifle);
    }

    /// <summary>
    /// 换弹用的可动弹匣：挂在枪身下（不同枪型位置/大小不同），
    /// 换弹时由 UpdateReloadAnim 驱动"落出—推入"。
    /// </summary>
    void BuildReloadParts(ReloadStyle style)
    {
        if (_rifleRoot == null) return;
        Vector3 pos, size;
        Color col;
        float glow = 0f;
        Quaternion rot;
        switch (style)
        {
            case ReloadStyle.Plasma:
                // 等离子炮：发光能量电池
                pos = new Vector3(0f, -0.052f, 0.15f);
                size = new Vector3(0.030f, 0.072f, 0.055f);
                col = new Color(0.35f, 0.95f, 0.85f);
                glow = 1.6f;
                rot = Quaternion.Euler(10f, 0f, 0f);
                break;
            case ReloadStyle.Pistol:
                // 手枪模型局部坐标：握把在 z≈0.02~0.11、底在 y≈-0.075
                pos = new Vector3(0f, -0.048f, 0.066f);
                size = new Vector3(0.022f, 0.085f, 0.034f);
                col = new Color(0.10f, 0.11f, 0.13f);
                rot = Quaternion.Euler(10f, 0f, 0f);
                break;
            default:
                pos = new Vector3(0f, -0.045f, 0.14f);
                size = new Vector3(0.05f, 0.095f, 0.10f);
                col = new Color(0.18f, 0.19f, 0.21f);
                rot = Quaternion.Euler(8f, 0f, 0f);
                break;
        }
        _magHomePos = pos;
        _magHomeRot = rot;

        _magazine = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _magazine.name = "Magazine";
        RuntimeUtil.Kill(_magazine.GetComponent<Collider>());
        _magazine.transform.SetParent(_rifleRoot.transform, false);
        _magazine.transform.localPosition = pos;
        _magazine.transform.localRotation = rot;
        _magazine.transform.localScale = size;
        _magazine.GetComponent<Renderer>().sharedMaterial =
            glow > 0f ? Glow(col, glow) : GunMaterial(col);

        // 底板：稍微外扩一点，换弹时在视野里更醒目
        var basePlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        basePlate.name = "MagBase";
        RuntimeUtil.Kill(basePlate.GetComponent<Collider>());
        basePlate.transform.SetParent(_magazine.transform, false);
        basePlate.transform.localPosition = new Vector3(0f, -0.5f, 0f);
        basePlate.transform.localScale = new Vector3(1.20f, 0.10f, 1.14f);
        basePlate.GetComponent<Renderer>().sharedMaterial =
            glow > 0f ? Glow(col, glow) : GunMaterial(new Color(0.34f, 0.35f, 0.38f));
    }

    /// <summary>
    /// 手枪模型（Resources/Weapons/pistol.obj）。模型是枪口朝 -X 导出的，旋转 90° 让枪口朝 +Z。
    /// 缩放到 30cm 长，并按包围盒把枪放到手上——模型的 pivot 不在握把上，硬编码位移会错。
    /// </summary>
    bool BuildPistol()
    {
        var prefab = Resources.Load<GameObject>("Weapons/pistol");
        if (prefab == null) return false;

        var model = Instantiate(prefab, _rifleRoot.transform, false);
        model.name = "Pistol";
        var mf = model.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            RuntimeUtil.Kill(model);
            return false;
        }

        Bounds mb = mf.sharedMesh.bounds;              // 未缩放：长度沿 X
        float s = 0.30f / Mathf.Max(0.01f, mb.size.x); // 目标长度 30cm
        model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        model.transform.localScale = Vector3.one * s;

        // 绕 Y 转 90° 后：z' = -x*s，y' = y*s
        float zMin = -mb.max.x * s;
        float zMax = -mb.min.x * s;
        float yMin = mb.min.y * s;
        model.transform.localPosition = new Vector3(0f, -0.075f - yMin, 0.02f - zMin);

        _pistolLen = zMax - zMin;
        _pistolZ0 = 0.02f;
        _pistolYTop = -0.075f + (mb.max.y - mb.min.y) * s;

        var mat = GunMaterial(new Color(0.21f, 0.22f, 0.24f));
        mat.SetFloat("_Glossiness", 0.30f);
        foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
            r.sharedMaterial = mat;

        var muzzleGo = new GameObject("Muzzle");
        muzzleGo.transform.SetParent(_rifleRoot.transform, false);
        muzzleGo.transform.localPosition = new Vector3(
            0f,
            -0.075f + (mb.max.y - mb.min.y) * s * 0.62f,
            0.02f + (zMax - zMin) * 0.94f);
        _muzzle = muzzleGo.transform;

        _flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _flash.name = "Muzzle Flash";
        RuntimeUtil.Kill(_flash.GetComponent<Collider>());
        _flash.transform.SetParent(_muzzle, false);
        _flash.transform.localScale = Vector3.one * 0.055f;
        _flash.GetComponent<Renderer>().sharedMaterial = Glow(new Color(1f, 0.75f, 0.3f), 0.9f);
        _flash.SetActive(false);
        return true;
    }

    /// <summary>过载核心：套筒上加两条冰蓝导轨、枪口加一个能量环。</summary>
    void BuildPistolEvoKit()
    {
        // 位置按手枪包围盒算，不能沿用程序化枪身的坐标
        float railY = _pistolYTop - 0.030f;
        float railZ = _pistolZ0 + _pistolLen * 0.58f;
        for (int side = -1; side <= 1; side += 2)
        {
            var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.name = "Energy Rail";
            rail.transform.SetParent(_rifleRoot.transform, false);
            rail.transform.localPosition = new Vector3(side * 0.030f, railY, railZ);
            rail.transform.localScale = new Vector3(0.004f, 0.011f, _pistolLen * 0.42f);
            RuntimeUtil.Kill(rail.GetComponent<Collider>());
            rail.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.35f, 0.88f, 1f), 0.95f);
        }

        if (_muzzle != null)
        {
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Muzzle Ring";
            ring.transform.SetParent(_muzzle, false);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localScale = new Vector3(0.027f, 0.010f, 0.027f);
            RuntimeUtil.Kill(ring.GetComponent<Collider>());
            ring.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.45f, 0.95f, 1f), 0.95f);
        }
    }

    /// <summary>湮灭射线：枪管上套 3 个洋红加速线圈 + 发光枪口核心。</summary>
    void BuildRailgunKit()
    {
        float y = _muzzle != null ? _muzzle.localPosition.y : 0.05f;
        float zMuzzle = _muzzle != null ? _muzzle.localPosition.z : 0.30f;
        for (int i = 0; i < 3; i++)
        {
            var coil = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coil.name = "Rail Coil";
            coil.transform.SetParent(_rifleRoot.transform, false);
            coil.transform.localPosition = new Vector3(0f, y, zMuzzle - 0.04f - i * 0.048f);
            coil.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            coil.transform.localScale = new Vector3(0.036f, 0.007f, 0.036f);
            RuntimeUtil.Kill(coil.GetComponent<Collider>());
            coil.GetComponent<Renderer>().sharedMaterial = Glow(new Color(1f, 0.35f, 0.78f), 1f);
        }
        if (_muzzle != null)
        {
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Rail Core";
            core.transform.SetParent(_muzzle, false);
            core.transform.localScale = Vector3.one * 0.030f;
            RuntimeUtil.Kill(core.GetComponent<Collider>());
            core.GetComponent<Renderer>().sharedMaterial = Glow(new Color(1f, 0.55f, 0.88f), 1f);
        }
        if (_flash != null)
            _flash.GetComponent<Renderer>().sharedMaterial = Glow(new Color(1f, 0.45f, 0.82f), 1f);
    }

    /// <summary>
    /// 等离子炮的 3D 模型（Resources/Weapons/ion_cannon.obj，高精度 8.6 万面主枪）。
    /// 从用户给的多部件武器包中分离出主枪，保留完整 PBR 贴图（diffuse/normal/metallic/roughness/emissive）。
    /// 模型长度沿 X、炮口朝 +X，旋转 -90° 让炮口朝 +Z，再按包围盒对到手上。
    /// </summary>
    bool BuildCannonModel()
    {
        var prefab = Resources.Load<GameObject>("Weapons/ion_cannon");
        if (prefab == null) return false;

        var model = Instantiate(prefab, _rifleRoot.transform, false);
        model.name = "Plasma Cannon";
        var mf = model.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            RuntimeUtil.Kill(model);
            return false;
        }

        Bounds mb = mf.sharedMesh.bounds;
        const float targetLen = 0.46f;
        float s = targetLen / Mathf.Max(0.01f, mb.size.x);
        model.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        model.transform.localScale = Vector3.one * s;

        // 绕 Y 转 -90°：x' = -z*s，z' = x*s
        float zMin = mb.min.x * s;
        float zMax = mb.max.x * s;
        float yMin = mb.min.y * s;
        model.transform.localPosition = new Vector3(0f, -0.10f - yMin, 0.02f - zMin);

        var mat = CannonMaterial();
        if (mat != null)
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                r.sharedMaterial = mat;

        var muzzleGo = new GameObject("Muzzle");
        muzzleGo.transform.SetParent(_rifleRoot.transform, false);
        muzzleGo.transform.localPosition = new Vector3(
            0f,
            -0.10f + (mb.max.y - mb.min.y) * s * 0.55f,
            0.02f + (zMax - zMin) * 0.96f);
        _muzzle = muzzleGo.transform;

        _flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _flash.name = "Muzzle Flash";
        RuntimeUtil.Kill(_flash.GetComponent<Collider>());
        _flash.transform.SetParent(_muzzle, false);
        _flash.transform.localScale = Vector3.one * 0.10f;
        _flash.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.4f, 1f, 0.9f), 0.95f);
        _flash.SetActive(false);
        return true;
    }

    static bool _cannonMatTried;
    static Material _cannonMat;

    static Material CannonMaterial()
    {
        if (_cannonMatTried) return _cannonMat;
        _cannonMatTried = true;

        // 高精度离子炮：官方 PBR 贴图（diffuse/normal/metallic/roughness/emissive），
        // 都从同一套模型导出、UV 对齐，不再用旧的设定稿面片贴图。
        var albedo = Resources.Load<Texture2D>("Weapons/ion_texture_diffuse");
        if (albedo == null) albedo = Resources.Load<Texture2D>("Weapons/cannon_albedo");
        if (albedo == null) return null;

        var m = new Material(Shader.Find("Standard"));
        m.mainTexture = albedo;
        var normal = Resources.Load<Texture2D>("Weapons/ion_texture_normal");
        if (normal != null)
        {
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
        }
        var emis = Resources.Load<Texture2D>("Weapons/ion_texture_emissive");
        if (emis != null)
        {
            m.EnableKeyword("_EMISSION");
            m.SetTexture("_EmissionMap", emis);
            m.SetColor("_EmissionColor", new Color(1f, 1f, 1f));
        }
        // 用固定金属度/光滑度：独立 metallic/roughness 灰度图直接塞进 Standard 的
        // _MetallicGlossMap 会因通道语义(R=金属/A=光滑)和 sRGB 解码错乱出现花斑，
        // 实测 diffuse+normal+emissive 已能还原枪体质感，金属/光滑用统一值即可。
        m.SetFloat("_Metallic", 0.55f);
        m.SetFloat("_Glossiness", 0.68f);
        _cannonMat = m;
        return m;
    }

    /// <summary>
    /// 等离子炮的外观：用设定稿的侧视图 + 顶视图做成十字卡片。
    /// 低头看枪看到顶面、抬枪时看到侧影，和真实持枪的观察方式一致。
    /// </summary>
    void BuildPlasmaShell()
    {
        if (BuildCannonModel()) return;

        var sideTex = WeaponCards.Load("cannon_side");
        var topTex = WeaponCards.Load("cannon_top");
        const float L = 0.46f;

        if (sideTex != null)
        {
            var side = new GameObject("Cannon Side");
            side.transform.SetParent(_rifleRoot.transform, false);
            side.transform.localPosition = new Vector3(0f, -0.062f, 0.02f);
            side.AddComponent<MeshFilter>().sharedMesh = WeaponCards.Side(sideTex, L, true);
            side.AddComponent<MeshRenderer>().sharedMaterial = Foliage.CutoutUnlit(sideTex);
        }

        if (topTex != null)
        {
            var top = new GameObject("Cannon Top");
            top.transform.SetParent(_rifleRoot.transform, false);
            top.transform.localPosition = new Vector3(0f, 0.022f, 0.02f);
            top.AddComponent<MeshFilter>().sharedMesh = WeaponCards.Top(topTex, L, true);
            top.AddComponent<MeshRenderer>().sharedMaterial = Foliage.CutoutUnlit(topTex);
        }

        var muzzleGo = new GameObject("Muzzle");
        muzzleGo.transform.SetParent(_rifleRoot.transform, false);
        muzzleGo.transform.localPosition = new Vector3(0f, 0.0f, 0.44f);
        _muzzle = muzzleGo.transform;

        _flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        _flash.name = "Muzzle Flash";
        RuntimeUtil.Kill(_flash.GetComponent<Collider>());
        _flash.transform.SetParent(_muzzle, false);
        _flash.transform.localScale = Vector3.one * 0.09f;
        _flash.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.4f, 1f, 0.9f), 0.9f);
        _flash.SetActive(false);
    }

    /// <summary>进化外观：过载=侧轨与枪口环，等离子=设定稿面片。</summary>
    void BuildEvoKit()
    {
        if (Perks.IsOvercharge)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rail.name = "Energy Rail";
                rail.transform.SetParent(_rifleRoot.transform, false);
                rail.transform.localPosition = new Vector3(side * 0.053f, 0.004f, 0.14f);
                rail.transform.localScale = new Vector3(0.006f, 0.020f, 0.20f);
                RuntimeUtil.Kill(rail.GetComponent<Collider>());
                rail.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.35f, 0.88f, 1f), 2.0f);
            }

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Muzzle Ring";
            ring.transform.SetParent(_rifleRoot.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.01f, 0.50f);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localScale = new Vector3(0.040f, 0.010f, 0.040f);
            RuntimeUtil.Kill(ring.GetComponent<Collider>());
            ring.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.45f, 0.95f, 1f), 2.6f);

            var ext = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ext.name = "Barrel Ext";
            ext.transform.SetParent(_rifleRoot.transform, false);
            ext.transform.localPosition = new Vector3(0f, 0.01f, 0.44f);
            ext.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ext.transform.localScale = new Vector3(0.019f, 0.06f, 0.019f);
            RuntimeUtil.Kill(ext.GetComponent<Collider>());
            ext.GetComponent<Renderer>().sharedMaterial = GunMaterial(new Color(0.32f, 0.34f, 0.38f));
        }
        else if (Perks.IsPlasma)
        {
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "Plasma Orb";
            orb.transform.SetParent(_rifleRoot.transform, false);
            orb.transform.localPosition = new Vector3(0f, 0.01f, 0.50f);
            orb.transform.localScale = Vector3.one * 0.052f;
            RuntimeUtil.Kill(orb.GetComponent<Collider>());
            orb.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.35f, 1f, 0.85f), 3.0f);

            for (int i = 0; i < 3; i++)
            {
                var coil = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coil.name = "Coil";
                coil.transform.SetParent(_rifleRoot.transform, false);
                coil.transform.localPosition = new Vector3(0f, 0.01f, 0.30f + i * 0.055f);
                coil.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                coil.transform.localScale = new Vector3(0.034f, 0.008f, 0.034f);
                RuntimeUtil.Kill(coil.GetComponent<Collider>());
                coil.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.45f, 0.85f, 1f), 2.0f);
            }
        }
        else if (Perks.IsRailgun)
        {
            // 湮灭射线：程序化兜底枪身上套洋红线圈
            for (int i = 0; i < 3; i++)
            {
                var coil = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coil.name = "Rail Coil";
                coil.transform.SetParent(_rifleRoot.transform, false);
                coil.transform.localPosition = new Vector3(0f, 0.01f, 0.30f + i * 0.055f);
                coil.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                coil.transform.localScale = new Vector3(0.034f, 0.008f, 0.034f);
                RuntimeUtil.Kill(coil.GetComponent<Collider>());
                coil.GetComponent<Renderer>().sharedMaterial = Glow(new Color(1f, 0.35f, 0.78f), 1f);
            }
        }
        else
        {
            // 未进化也给一个准星点，枪身不至于太素
            var dot = GameObject.CreatePrimitive(PrimitiveType.Cube);
            dot.name = "Sight Dot";
            dot.transform.SetParent(_rifleRoot.transform, false);
            dot.transform.localPosition = new Vector3(0f, 0.055f, 0.20f);
            dot.transform.localScale = new Vector3(0.012f, 0.008f, 0.012f);
            RuntimeUtil.Kill(dot.GetComponent<Collider>());
            dot.GetComponent<Renderer>().sharedMaterial = Glow(new Color(1f, 0.55f, 0.25f), 1.6f);
        }
    }

    static Material Glow(Color c, float intensity)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        m.EnableKeyword("_EMISSION");
        // 没有后处理 Bloom 时，emission 超过 1 会被直接截断成白色，
        // 所以把强度压在 1 以内，靠饱和的颜色本身发光。
        m.SetColor("_EmissionColor", c * Mathf.Min(intensity, 1f));
        return m;
    }

    static Material GunMaterial(Color c)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        return m;
    }

    void BuildCrosshair()
    {
        if (AimCamera == null) return;
        _crosshair = new GameObject("Crosshair");
        // 不再挂在相机上：改由枪口射线每帧定位，准星才和实际弹道一致
        for (int i = 0; i < 4; i++)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = "Cross Bar";
            bar.transform.SetParent(_crosshair.transform, false);
            float a = i * Mathf.PI * 0.5f;
            bar.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.014f, Mathf.Sin(a) * 0.014f, 0f);
            bar.transform.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
            bar.transform.localScale = new Vector3(0.008f, 0.002f, 0.001f);
            RuntimeUtil.Kill(bar.GetComponent<Collider>());
            var m = new Material(Shader.Find("Unlit/Color"));
            m.color = new Color(1f, 0.25f, 0.2f);
            bar.GetComponent<Renderer>().sharedMaterial = m;
        }
    }

    void Update()
    {
        // AMMO REGEN：弹匣未满且不在换弹时，每秒回 1 发。
        // 放在设备检测之前——没连手柄也应该回弹。
        if (Perks.Has(PerkId.AmmoRegen) && !_reloading && _ammo < magazineSize)
        {
            _regenAcc += Time.deltaTime;
            while (_regenAcc >= 1f)
            {
                _regenAcc -= 1f;
                if (_ammo < magazineSize) _ammo++;
            }
        }
        else
        {
            _regenAcc = 0f;
        }

        UpdateCrosshair();

        if (_flashTimer > 0f)
        {
            _flashTimer -= Time.deltaTime;
            if (_flashTimer <= 0f && _flash != null) _flash.SetActive(false);
        }

        // 枪身姿态（后坐力 + 换弹动作）和弹匣拆装动画：放在设备检测前，无手柄同样能播
        UpdateGunAnim(Time.deltaTime);
        // 等离子炮待机放电：枪口持续噼啪冒小电弧
        UpdatePlasmaIdle(Time.deltaTime);
        // 枪身旁的剩余弹药数字
        RefreshAmmoText();

        var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!right.isValid)
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            // 编辑器 / 桌面（无右手手柄）：F 或鼠标左键开火，右键瞄准，R 换弹
            if (Input.GetKey(KeyCode.F) || Input.GetMouseButton(0)) Fire();
            SetAim(Input.GetMouseButton(1));
            if (!_reloading && _ammo < magazineSize && Input.GetKeyDown(KeyCode.R)) StartReload();
#endif
            _noDeviceTime += Time.deltaTime;
            if (_noDeviceTime > 3f && !_warnedNoDevice)
            {
                _warnedNoDevice = true;
#if UNITY_EDITOR
                Debug.Log("[Rifle] 编辑器无右手手柄：F / 鼠标左键开火，右键瞄准，R 换弹。");
#else
                Debug.LogWarning("[Rifle] no right-hand XR device found; trigger cannot be read.");
#endif
            }
            return;
        }
        _noDeviceTime = 0f;
        LogSupportOnce(right);

        // Trigger: digital button usage OR the analog axis (PICO firmware differs).
        if (Pressed(right, CommonUsages.triggerButton) || Analog(right, CommonUsages.trigger, 0.55f))
            Fire();

        // Grip: aim / zoom.
        SetAim(Pressed(right, CommonUsages.gripButton) || Analog(right, CommonUsages.grip, 0.55f));

        // A / B reload.
        if (!_reloading && _ammo < magazineSize &&
            (Pressed(right, CommonUsages.primaryButton) || Pressed(right, CommonUsages.secondaryButton)))
            StartReload();
    }

    static bool Pressed(InputDevice device, InputFeatureUsage<bool> usage)
    {
        return device.TryGetFeatureValue(usage, out bool v) && v;
    }

    static bool Analog(InputDevice device, InputFeatureUsage<float> usage, float threshold)
    {
        return device.TryGetFeatureValue(usage, out float v) && v >= threshold;
    }

    /// <summary>One-shot diagnostic so the logcat shows what this PICO firmware exposes.</summary>
    static void LogSupportOnce(InputDevice d)
    {
        if (_loggedSupport) return;
        _loggedSupport = true;
        bool tb = d.TryGetFeatureValue(CommonUsages.triggerButton, out bool tbV);
        bool tf = d.TryGetFeatureValue(CommonUsages.trigger, out float tfV);
        bool gb = d.TryGetFeatureValue(CommonUsages.gripButton, out bool gbV);
        bool gf = d.TryGetFeatureValue(CommonUsages.grip, out float gfV);
        bool pb = d.TryGetFeatureValue(CommonUsages.primaryButton, out bool pbV);
        bool sb = d.TryGetFeatureValue(CommonUsages.secondaryButton, out bool sbV);
        Debug.Log("[Rifle] device=" + d.name +
                  " triggerButton=" + tb + "(" + tbV + ")" +
                  " trigger=" + tf + "(" + tfV.ToString("F2") + ")" +
                  " gripButton=" + gb + "(" + gbV + ")" +
                  " grip=" + gf + "(" + gfV.ToString("F2") + ")" +
                  " primary=" + pb + "(" + pbV + ")" +
                  " secondary=" + sb + "(" + sbV + ")");
    }

    void SetAim(bool on)
    {
        if (_aiming == on) return;
        _aiming = on;
        if (AimCamera != null) AimCamera.fieldOfView = on ? 40f : 70f;
        if (_crosshair != null) _crosshair.transform.localScale = Vector3.one * (on ? 0.6f : 1f);
    }

    void Fire()
    {
        if (_reloading) return;
        if (Time.time < _nextFire) return;
        if (_ammo <= 0) { StartReload(); return; }

        _nextFire = Time.time + fireInterval;
        _ammo--;
        _recoil = 0.05f;
        _flashTimer = 0.05f;
        if (_flash != null) _flash.SetActive(true);
        ShooterRig.Pulse(XRNode.RightHand, 0.5f, 0.06f);

        // 枪口射线瞄准：从枪口出发，沿枪管指向（带轻微吸附）
        Vector3 origin = MuzzleOrigin;
        Vector3 muzzlePos = _muzzle != null ? _muzzle.position : origin;
        Vector3 baseDir = AssistedDir(origin, MuzzleDir);

        // 湮灭射线（史诗进化）：整枪变成一道贯穿直线所有僵尸的激光
        if (Perks.IsRailgun)
        {
            FireRailgun(origin, muzzlePos, baseDir);
            if (_ammo % 10 == 0) Debug.Log("[Rifle] fired, ammo=" + _ammo);
            return;
        }

        // 弹丸数 = 枪种基础弹丸（霰弹枪 8）+ 双发词条；一次射击只扣 1 发弹药
        int pellets = _pellets + Perks.ExtraShots;
        float spread = _spreadDeg > 0f ? _spreadDeg : (pellets > 1 ? 2.5f : 0f);
        for (int s = 0; s < pellets; s++)
        {
            Vector3 dir = spread <= 0f
                ? baseDir
                : Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0f) * baseDir;
            Vector3 end = FireRay(origin, dir);
            // 霰弹枪 8 条曳光太乱也费，只画主弹丸
            if (s == 0 || pellets <= 3)
            {
                // 等离子炮：弹道是一道粗锯齿闪电（放电），其余枪种保持直线曳光
                if (Perks.IsPlasma)
                    LightningFX.Arc(muzzlePos, end, LightningFX.PlasmaColor, 0.10f, 0.14f, 0f, 0f);
                else
                    DrawTracer(muzzlePos, end);
            }
        }

        if (Perks.IsPlasma)
        {
            // 开火瞬间枪口劈出电火花 + 放电音效
            LightningFX.MuzzleArc(muzzlePos, MuzzleDir, LightningFX.PlasmaColor, 1.35f);
            GameSfx.PlayLightning();
        }

        if (_ammo % 10 == 0) Debug.Log("[Rifle] fired, ammo=" + _ammo);
    }

    /// <summary>等离子炮待机放电：只要拿着枪，枪口就隔一小段劈出细碎电弧。</summary>
    void UpdatePlasmaIdle(float dt)
    {
        if (!Perks.IsPlasma || _muzzle == null || _rifleRoot == null || !_rifleRoot.activeInHierarchy) return;
        _plasmaZapTimer -= dt;
        if (_plasmaZapTimer > 0f) return;
        _plasmaZapTimer = Random.Range(0.13f, 0.27f);
        LightningFX.MuzzleArc(_muzzle.position, _muzzle.forward, LightningFX.PlasmaColor, 0.62f);
    }

    /// <summary>单条射线的命中判定与伤害结算，返回终点用于画曳光。</summary>
    Vector3 FireRay(Vector3 origin, Vector3 dir)
    {
        Vector3 end = origin + dir * range;

        // Pick the nearest hit that is not part of the player rig. Starting the ray
        // inside the CharacterController used to swallow every shot.
        int n = Physics.RaycastNonAlloc(origin, dir, _hits, range, ~0, QueryTriggerInteraction.Ignore);
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var col = _hits[i].collider;
            if (col == null) continue;
            var root = col.transform.root;
            if (PlayerRoot != null && (root == PlayerRoot || root == transform.root)) continue;
            if (_hits[i].distance < bestDist) { bestDist = _hits[i].distance; best = i; }
        }

        if (best < 0) return end;

        var hit = _hits[best];
        end = hit.point;
        var zombie = hit.collider.GetComponentInParent<Zombie>();
        if (zombie != null && !zombie.IsDead)
        {
            bool head = zombie.IsHeadshot(hit.collider);
            float dmg = head ? damage * headshotMultiplier * Perks.HeadshotMul : damage;
            dmg *= Perks.BulletDamageMul;
            dmg *= Perks.BerserkMul();       // 狂怒：血越少伤害越高
            dmg *= Perks.GunEvoDamageMul;    // 进化：过载 / 等离子
            bool crit = Random.value < Perks.CritChance;
            if (crit) dmg *= 2f;

            zombie.TakeDamage(dmg, head, hit.point);

            // 弹跳弹：命中后向附近僵尸弹跳（金色电弧）
            if (Perks.HasRicochet)
                RicochetFrom(zombie, hit.point, dmg);

            // 冰霜弹：命中减速（冰蓝环 + 冰屑）
            if (Perks.Has(PerkId.FrostShot))
                zombie.ApplySlow(Perks.FrostSlowFactor, Perks.FrostDuration);

            // 等离子炮：命中点引发范围爆炸（主目标已吃过直击，这里只溅射其他僵尸）
            if (Perks.PlasmaRadius > 0f)
                Explode(hit.point, dmg * Perks.PlasmaDamageFrac, zombie);
            else if (Perks.ExplosiveRadius > 0f)
                SmallExplode(hit.point, dmg * Perks.ExplosiveFrac, zombie);

            if (Feedback != null)
            {
                // 已接入中文字体，伤害飘字可以用中文了
                string tag = (head ? "爆头 " : "") + (crit ? "暴击 " : "");
                Feedback.DamageText(hit.point, tag + "-" + Mathf.RoundToInt(dmg),
                    head ? new Color(1f, 0.35f, 0.2f) : new Color(1f, 0.9f, 0.4f));
                Feedback.HitBurst(hit.point, head ? Color.red : new Color(1f, 0.6f, 0.2f));
            }
        }
        else if (Feedback != null)
        {
            Feedback.HitBurst(hit.point, new Color(0.85f, 0.85f, 0.7f));
        }

        if (zombie == null && Perks.PlasmaRadius > 0f)
            Explode(hit.point, damage * Perks.PlasmaDamageFrac, null);
        else if (zombie == null && Perks.ExplosiveRadius > 0f)
            SmallExplode(hit.point, damage * Perks.ExplosiveFrac, null);

        return end;
    }

    /// <summary>爆裂弹：命中点小范围爆炸（橙色火球 + 双层冲击环），主目标已被直击故排除。</summary>
    void SmallExplode(Vector3 center, float dmg, Zombie primary)
    {
        float r = Perks.ExplosiveRadius;
        var cols = Physics.OverlapSphere(center, r, ~0, QueryTriggerInteraction.Ignore);
        _blastSeen.Clear();
        for (int i = 0; i < cols.Length; i++)
        {
            var z = cols[i].GetComponentInParent<Zombie>();
            if (z == null || z.IsDead || z == primary) continue;
            if (!_blastSeen.Add(z)) continue;
            z.TakeDamage(dmg, false, center);
        }
        CombatFX.Explosion(center, r, CombatFX.ExplosionColor);
        GameSfx.PlayExplosion();
    }

    /// <summary>弹跳弹：从命中点向附近未被打过的僵尸逐跳弹射，金色电弧 + 伤害逐跳衰减。</summary>
    void RicochetFrom(Zombie first, Vector3 hitPoint, float baseDmg, HashSet<Zombie> exclude = null)
    {
        _ricochetSeen.Clear();
        if (exclude != null) _ricochetSeen.UnionWith(exclude);  // 激光已直接命中的目标不再作为弹跳目标
        _ricochetSeen.Add(first);
        int before = _ricochetSeen.Count;
        Vector3 from = hitPoint;
        float dmg = baseDmg * Perks.RicochetFrac;
        int hops = Perks.RicochetHops;
        for (int hop = 0; hop < hops; hop++)
        {
            Zombie next = NearestZombie(from, Perks.RicochetRange, _ricochetSeen);
            if (next == null) break;
            _ricochetSeen.Add(next);
            Vector3 to = next.ChestWorld;
            LightningFX.Arc(from, to, RicochetColor, 0.06f, 0.16f, 0f, hop * 0.04f);
            CombatFX.Sparks(to, RicochetColor, 4, 2.6f, 0.05f, 0.26f);
            next.TakeDamage(dmg, false, to);
            from = to;
            dmg *= 0.8f;
        }
        if (_ricochetSeen.Count > before) GameSfx.PlayLightning(true);
    }

    /// <summary>找 from 周围 range 内最近的活僵尸（排除 used 集合）。</summary>
    static Zombie NearestZombie(Vector3 from, float range, HashSet<Zombie> used)
    {
        Zombie best = null;
        float bestD = range * range;
        var list = Zombie.Active;
        for (int i = 0; i < list.Count; i++)
        {
            var z = list[i];
            if (z == null || z.IsDead || !z.isActiveAndEnabled || used.Contains(z)) continue;
            float d = (z.transform.position - from).sqrMagnitude;
            if (d < bestD) { bestD = d; best = z; }
        }
        return best;
    }

    /// <summary>
    /// 湮灭射线（史诗进化）：一道贯穿直线路径上所有僵尸的激光束，
    /// 每只僵尸只结算一次伤害，遇到地形/树石等场景碰撞体则停在那里。
    /// </summary>
    void FireRailgun(Vector3 origin, Vector3 muzzlePos, Vector3 dir)
    {
        int n = Physics.RaycastNonAlloc(origin, dir, _hits, range, ~0, QueryTriggerInteraction.Ignore);
        _railBuf.Clear();
        for (int i = 0; i < n; i++)
        {
            var col = _hits[i].collider;
            if (col == null) continue;
            var root = col.transform.root;
            if (PlayerRoot != null && (root == PlayerRoot || root == transform.root)) continue;
            _railBuf.Add(_hits[i]);
        }
        _railBuf.Sort((a, b) => a.distance.CompareTo(b.distance));

        Vector3 beamEnd = origin + dir * range;
        _railSet.Clear();
        _railRicochetEx.Clear();
        for (int i = 0; i < _railBuf.Count; i++)
        {
            var hit = _railBuf[i];
            var zombie = hit.collider.GetComponentInParent<Zombie>();
            if (zombie == null)
            {
                // 被地形/树/岩石挡住，光束到此为止
                beamEnd = hit.point;
                break;
            }
            if (zombie.IsDead) continue;          // 尸体不挡光
            if (!_railSet.Add(zombie)) continue;  // 同一只僵尸的头/身碰撞体只算一次

            bool head = zombie.IsHeadshot(hit.collider);
            float dmg = head ? damage * headshotMultiplier * Perks.HeadshotMul : damage;
            dmg *= Perks.BulletDamageMul;
            dmg *= Perks.BerserkMul();
            dmg *= Perks.GunEvoDamageMul;
            bool crit = Random.value < Perks.CritChance;
            if (crit) dmg *= 2f;

            zombie.TakeDamage(dmg, head, hit.point);

            // 弹跳弹：激光贯穿的每个命中点都触发弹跳（排除激光自身贯穿的目标）
            if (Perks.HasRicochet)
            {
                _railRicochetEx.Add(zombie);
                RicochetFrom(zombie, hit.point, dmg, _railRicochetEx);
            }

            if (Feedback != null)
            {
                string tag = (head ? "爆头 " : "") + (crit ? "暴击 " : "");
                Feedback.DamageText(hit.point, tag + "-" + Mathf.RoundToInt(dmg),
                    head ? new Color(1f, 0.35f, 0.2f) : new Color(1f, 0.9f, 0.4f));
                Feedback.HitBurst(hit.point, head ? Color.red : new Color(1f, 0.6f, 0.2f));
            }
        }

        // 激光视觉：枪口 → 光束终点（双层加色亮线 + 末端火花 + 枪口电花）
        CombatFX.LaserBeam(muzzlePos, beamEnd, CombatFX.LaserColor, 0.11f, 0.17f);
        LightningFX.MuzzleArc(muzzlePos, dir, CombatFX.LaserColor, 1.2f);
        GameSfx.PlayLaser();
    }

    /// <summary>等离子炮的溅射伤害与放电连锁表现。</summary>
    void Explode(Vector3 center, float dmg, Zombie primary)
    {
        float r = Perks.PlasmaRadius;
        var cols = Physics.OverlapSphere(center, r, ~0, QueryTriggerInteraction.Ignore);
        var seen = new HashSet<Zombie>();
        var zapped = new List<Zombie>();
        for (int i = 0; i < cols.Length; i++)
        {
            var z = cols[i].GetComponentInParent<Zombie>();
            if (z == null || z.IsDead || z == primary) continue;
            if (!seen.Add(z)) continue;
            zapped.Add(z);
        }

        // 由近及远排好：闪电连锁按这个顺序一跳一跳传过去
        zapped.Sort((a, b) =>
            (a.ChestWorld - center).sqrMagnitude.CompareTo((b.ChestWorld - center).sqrMagnitude));

        var chain = new List<Vector3>(zapped.Count);
        for (int i = 0; i < zapped.Count; i++)
        {
            chain.Add(zapped[i].ChestWorld);
            zapped[i].TakeDamage(dmg, false, center);
        }

        // 放电表现：爆点扩张电环 + 放射电花 + 命中点向被波及僵尸的链式电弧
        Vector3 viewPos = AimCamera != null ? AimCamera.transform.position : center + Vector3.back;
        LightningFX.PlasmaBlast(center, r, chain, viewPos, LightningFX.PlasmaColor);
        if (zapped.Count > 0) GameSfx.PlayLightning(true);

        StartCoroutine(BlastVisual(center, r));
    }

    /// <summary>爆心亮核：短促缩小消失，不遮挡外层电弧与电环。</summary>
    IEnumerator BlastVisual(Vector3 center, float radius)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "Plasma Core";
        RuntimeUtil.Kill(go.GetComponent<Collider>());
        go.transform.position = center;
        go.GetComponent<Renderer>().sharedMaterial = Glow(new Color(0.72f, 1f, 0.98f), 1f);

        float t = 0f;
        const float dur = 0.11f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            go.transform.localScale = Vector3.one * Mathf.Lerp(0.34f, 0.05f, k);
            yield return null;
        }
        RuntimeUtil.Kill(go);
    }

    void DrawTracer(Vector3 from, Vector3 to)
    {
        var go = new GameObject("Tracer");
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.startWidth = 0.018f;
        line.endWidth = 0.004f;
        line.material = new Material(Shader.Find("Sprites/Default"));
        // 进化后曳光变色：等离子青绿、过载冰蓝、原始橙黄
        Color hot = Perks.IsPlasma ? new Color(0.45f, 1f, 0.9f)
                  : Perks.IsOvercharge ? new Color(0.55f, 0.92f, 1f)
                  : new Color(1f, 0.85f, 0.4f);
        line.startColor = new Color(hot.r, hot.g, hot.b, 0.95f);
        line.endColor = new Color(hot.r * 0.7f, hot.g * 0.5f, hot.b * 0.4f, 0f);
        Destroy(go, 0.06f);
    }

    /// <summary>
    /// 准星贴到枪口射线的落点上。枪口瞄准后准星必然偏离头显中心，
    /// 所以它不能固定在眼前，得跟着弹道走；大小按距离补偿，远处也看得见。
    /// </summary>
    /// <summary>
    /// 轻微吸附：准星附近的小角度内有僵尸头部时，把弹道往它那边偏一点。
    /// 只做"轻推"而不是"锁定"——完全锁定会让玩家失去指向感，也容易吸到不想打的目标。
    /// </summary>
    Vector3 AssistedDir(Vector3 origin, Vector3 raw)
    {
        if (!aimAssist) return raw;
        var list = Zombie.Active;
        if (list.Count == 0) return raw;

        float bestAngle = aimAssistDegrees;
        Vector3 bestTarget = Vector3.zero;
        bool found = false;

        for (int i = 0; i < list.Count; i++)
        {
            var z = list[i];
            if (z == null || !z.isActiveAndEnabled || z.IsDead) continue;

            // 头部与胸口里选更接近准星的那个，矮个子僵尸瞄身体也能被吸到
            Vector3 head = z.HeadWorld;
            Vector3 chest = z.ChestWorld;
            Vector3 target = Vector3.Angle(raw, head - origin) <= Vector3.Angle(raw, chest - origin) ? head : chest;
            Vector3 to = target - origin;
            float d = to.magnitude;
            if (d < 0.4f || d > aimAssistRange) continue;

            float ang = Vector3.Angle(raw, to);
            if (ang < bestAngle)
            {
                bestAngle = ang;
                bestTarget = target;
                found = true;
            }
        }

        if (!found) return raw;

        Vector3 toward = (bestTarget - origin).normalized;
        // 越接近准星吸得越实
        float t = aimAssistStrength * Mathf.Lerp(1f, 0.55f, bestAngle / Mathf.Max(0.01f, aimAssistDegrees));
        return Vector3.Slerp(raw, toward, t).normalized;
    }

    void UpdateCrosshair()
    {
        // 只带刀时枪和准星都收起来了，没必要每帧打射线
        if (_crosshair == null || !_crosshair.activeInHierarchy) return;

        Vector3 origin = MuzzleOrigin;
        Vector3 dir = AssistedDir(origin, MuzzleDir);
        float dist = 30f;
        RaycastHit hit;
        if (Physics.Raycast(origin, dir, out hit, range, ~0, QueryTriggerInteraction.Ignore))
        {
            bool self = PlayerRoot != null && hit.transform.IsChildOf(PlayerRoot);
            if (!self) dist = hit.distance;
        }

        Vector3 point = origin + dir * dist;
        _crosshair.transform.position = point;

        Vector3 cam = AimCamera != null ? AimCamera.transform.position : origin;
        Vector3 away = point - cam;
        if (away.sqrMagnitude > 0.0001f)
        {
            _crosshair.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
            // 抵近/远处保持差不多的视觉大小
            float k = Mathf.Clamp(dist / 1.2f, 0.5f, 6f);
            _crosshair.transform.localScale = Vector3.one * k;
        }
    }

    static float Ease(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    /// <summary>
    /// 每帧驱动枪身姿态（后坐力 + 换弹内翻回正 + 上膛顿挫）与弹匣落出/推入动画。
    /// 放在手柄检测前，编辑器 / 无手柄时同样能播放。
    /// </summary>
    void UpdateGunAnim(float dt)
    {
        if (_recoil > 0f) _recoil = Mathf.MoveTowards(_recoil, 0f, dt * 0.5f);

        float tilt = 0f;
        float rackKick = 0f;
        if (_reloading && _reloadT >= 0f)
        {
            _reloadT = Mathf.Clamp01(_reloadT + dt / Mathf.Max(0.15f, reloadTime));
            float t = _reloadT;
            float tin = Ease(t / ReloadTiltIn);
            float tout = Ease((t - ReloadTiltOut) / (1f - ReloadTiltOut));
            tilt = tin * (1f - tout);

            if (_magazine != null)
            {
                bool show = true;
                Vector3 mp = _magHomePos;
                Quaternion mr = _magHomeRot;
                if (t >= ReloadMagOut0 && t < ReloadMagOut1)
                {
                    // 旧弹匣脱出：沿握把方向向下加速滑出，略微翻转
                    float p = (t - ReloadMagOut0) / (ReloadMagOut1 - ReloadMagOut0);
                    float e = p * p;
                    mp += new Vector3(0f, -MagDrop * e, -0.008f * p);
                    mr = _magHomeRot * Quaternion.Euler(-14f * p, 0f, 7f * p);
                }
                else if (t >= ReloadMagOut1 && t < ReloadMagIn0)
                {
                    show = false;
                }
                else if (t >= ReloadMagIn0 && t < ReloadMagIn1)
                {
                    // 新弹匣从下方推入：减速到位
                    float p = (t - ReloadMagIn0) / (ReloadMagIn1 - ReloadMagIn0);
                    float e = 1f - (1f - p) * (1f - p);
                    mp += new Vector3(0f, -MagDrop * (1f - e), -0.008f * (1f - e));
                    mr = _magHomeRot * Quaternion.Euler(-14f * (1f - e), 0f, 7f * (1f - e));
                }
                else if (t >= ReloadMagIn1 && t < ReloadMagIn1 + 0.10f)
                {
                    // 到位后轻轻回弹一下
                    float k = 1f - (t - ReloadMagIn1) / 0.10f;
                    mp += new Vector3(0f, -0.007f * Mathf.Sin((t - ReloadMagIn1) * 90f) * k, 0f);
                }
                _magazine.SetActive(show);
                _magazine.transform.localPosition = mp;
                _magazine.transform.localRotation = mr;
            }

            // 音效 / 震动手感按进度各触发一次
            if (!_sfxMagOut && t >= ReloadMagOut0)
            {
                _sfxMagOut = true;
                GameSfx.PlayReloadMagOut();
                ShooterRig.Pulse(XRNode.RightHand, 0.16f, 0.05f);
            }
            if (!_sfxMagIn && t >= ReloadMagIn1)
            {
                _sfxMagIn = true;
                GameSfx.PlayReloadMagIn();
                ShooterRig.Pulse(XRNode.RightHand, 0.28f, 0.06f);
            }
            if (t >= ReloadRack0 && t < ReloadRack1)
            {
                if (!_sfxRack)
                {
                    _sfxRack = true;
                    GameSfx.PlayReloadRack();
                    ShooterRig.Pulse(XRNode.RightHand, 0.38f, 0.08f);
                }
                // 上膛时枪身小幅前后顿挫
                float p = (t - ReloadRack0) / (ReloadRack1 - ReloadRack0);
                rackKick = Mathf.Sin(p * Mathf.PI) * 0.022f;
            }
        }

        if (_rifleRoot != null)
        {
            // 基准姿势 + 后坐力 + 换弹时抬枪内翻（把弹匣井转向玩家）+ 上膛顿挫
            Vector3 pos = _rifleBasePos
                        + Vector3.back * (_recoil + rackKick)
                        + ReloadPosePos * tilt;
            Quaternion rot = _rifleBaseRot * Quaternion.Euler(ReloadPoseEuler * tilt);
            _rifleRoot.transform.localPosition = pos;
            _rifleRoot.transform.localRotation = rot;
        }
    }

    void StartReload()
    {
        if (_reloading) return;
        StartCoroutine(ReloadRoutine());
    }

    IEnumerator ReloadRoutine()
    {
        _reloading = true;
        _reloadT = 0f;
        _sfxMagOut = _sfxMagIn = _sfxRack = false;
        if (_magazine != null)
        {
            _magazine.SetActive(true);
            _magazine.transform.localPosition = _magHomePos;
            _magazine.transform.localRotation = _magHomeRot;
        }
        ShooterRig.Pulse(XRNode.RightHand, 0.22f, 0.1f);

        // 用帧循环计时，保证计时与 _reloadT 动画进度严格同步
        float elapsed = 0f;
        while (elapsed < reloadTime)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        // 收尾：弹匣复位、补满弹药；枪身回正在 UpdateGunAnim 中随 _reloading=false 自动完成
        if (_magazine != null)
        {
            _magazine.SetActive(true);
            _magazine.transform.localPosition = _magHomePos;
            _magazine.transform.localRotation = _magHomeRot;
        }
        _ammo = magazineSize;
        _reloading = false;
        _reloadT = -1f;
        ShooterRig.Pulse(XRNode.RightHand, 0.4f, 0.1f);
    }
}
