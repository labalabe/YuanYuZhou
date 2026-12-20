using System.Collections.Generic;
using UnityEngine;

/// <summary>僵尸类型。数值差异写在 Zombie.TypeInfo 里，每种类型有各自体型的 3D 模型。</summary>
public enum ZombieType
{
    Ranger,      // 普通僵尸：基准，标准体型
    Lumberjack,  // 大型僵尸：血厚、慢、个头大（壮硕模型）
    Hiker,       // 小型灵活僵尸：脆、快、个头小（瘦小模型）
    Boss,        // 隐藏关卡 BOSS：树妖巨人，身高约树的一半
}

/// <summary>
/// Small zombie: walks toward the player with a stepping gait, stops and detours
/// around obstacles, attacks in melee, takes sword/gun damage.
///
/// 外观用 3D 模型（Resources/Zombie/ 下三套原始高精度模型 + 各自专属贴图，不再减面）：
///   Ranger → zombie_low_new（标准体型，15万面，警长）
///   Lumberjack → zombie_big（高壮体型，2万面，背心壮汉）
///   Hiker → zombie_small（瘦小体型，2万面，夹克瘦子）
/// 模型没有骨骼，走路靠 ZombieWalk 顶点着色器驱动髋/膝/肩摆动；旧 OBJ / 程序化分体模型保留为兜底。
/// </summary>
public class Zombie : MonoBehaviour
{
    public ZombieGameManager Game { get; private set; }
    public bool IsDead { get; private set; }

    public static bool useImportedModel = true;
    /// <summary>普通僵尸身高（m）。之前 1.2m 太矮，VR 玩家平视打不到，改为接近成人身高。</summary>
    public static float targetHeight = 1.70f;

    public ZombieType Type { get; private set; }

    // ---------- 联机（主机权威）----------
    /// <summary>主机分配的僵尸网络 id；0 表示本机单机僵尸。</summary>
    public int NetId { get; set; }
    /// <summary>远端同步的僵尸：不跑本地 AI，只由 zsync 消息搬运位置。</summary>
    public bool NetworkGhost { get; set; }
    /// <summary>同步给队友的当前血量（用于命中反馈）。</summary>
    public float HealthForSync { get { return _health; } }
    public float SpeedForSync { get { return _speed; } }

    /// <summary>场上活着的僵尸（瞄准吸附、爆炸查找都要用）。</summary>
    public static readonly List<Zombie> Active = new List<Zombie>();

    /// <summary>头部命中盒的世界坐标，吸附以它为目标点。</summary>
    public Vector3 HeadWorld
    {
        get { return _headCol != null ? _headCol.transform.position : transform.position + Vector3.up * (targetHeight * 0.86f); }
    }

    /// <summary>胸口（身体命中盒中心）的世界坐标，用作辅助瞄准的备选目标点。</summary>
    public Vector3 ChestWorld
    {
        get { return _bodyCol != null ? _bodyCol.transform.position : transform.position + Vector3.up * (targetHeight * 0.55f); }
    }

    void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
    void OnDisable()
    {
        Active.Remove(this);
        // 兜底：对象池回收/场景切换时如果还停在受击闪白的纯白材质上，这里恢复原材质，
        // 否则同类型复用模型时会直接以白色材质刷出来（"白模"）。
        RestoreMaterials();
        _flashTimer = 0f;
    }

    struct TypeStats
    {
        public float HpMul;
        public float SpeedMul;
        public float HeightMul;
        public TypeStats(float hp, float sp, float h) { HpMul = hp; SpeedMul = sp; HeightMul = h; }
    }

    /// <summary>BOSS 身高（m）：森林松树高约 9~13m（均值 11m），取一半。</summary>
    public const float BossHeight = 5.5f;

    static readonly TypeStats[] TypeInfo =
    {
        new TypeStats(1.00f, 1.00f, 1.00f),   // 普通僵尸：基准，1.70m
        new TypeStats(1.70f, 0.85f, 1.22f),   // 大型僵尸：厚血慢速、高壮（约 2.07m）
        new TypeStats(0.70f, 1.35f, 0.86f),   // 小型灵活僵尸：脆但快、瘦小（约 1.46m）
        new TypeStats(1.00f, 0.60f, BossHeight / 1.70f),  // BOSS：血量由波次给定、移动缓慢、约 5.5m
    };

    const int TypeCount = 4;
    const float ModelHeight = 1.9f;          // 模型原始身高（m），按 targetHeight 归一化缩放
    static readonly Color[] TypeTint =
    {
        Color.white,                          // 普通僵尸：原色
        new Color(0.95f, 0.88f, 0.80f),       // 大型僵尸：略偏暗暖
        new Color(0.90f, 0.98f, 0.88f),       // 小型灵活僵尸：略偏浅绿
        new Color(0.88f, 1.00f, 0.92f),       // BOSS：略偏青绿，突出胸口发光心核
    };

    static readonly string[] TypeModelPath =
    {
        "Zombie/zombie_low_new",
        "Zombie/zombie_big",
        "Zombie/zombie_small",
        "Boss/boss",
    };

    /// <summary>每种僵尸的专属 diffuse 贴图（不再减面，保留脸部细节）。</summary>
    static readonly string[] TypeTexturePath =
    {
        "Zombie/zombie_new_albedo",      // 普通（警长）
        "Zombie/zombie_big_albedo",      // 大型（背心壮汉）
        "Zombie/zombie_small_albedo",    // 小型（夹克瘦子）
        "Boss/boss_albedo",              // BOSS（树妖巨人）
    };
    static Texture2D[] _typeTextures;
    static GameObject[] _typeModelPrefabs;
    static GameObject _oldModelPrefab;
    static Material[] _typeMats;
    static Mesh[] _typeMeshes;
    static ZombieRig.RigParams[] _typeRigs;
    static bool _modelChecked;

    Transform _player;
    float _speed;
    float _maxHealth;
    float _health;
    float _attackTimer;
    float _flashTimer;
    float _deadTimer;
    Renderer[] _renderers;
    Material[][] _origMaterials;
    Material _sharedSkin;
    Material _sharedSuit;
    Collider _bodyCol;
    Collider _headCol;

    // Articulated body parts (procedural fallback only).
    Transform _legL, _legR, _armL, _armR, _torso;
    // Imported mesh root: swayed / leaned by transform, limbs animated in ZombieWalk shader.
    Transform _modelRoot;
    float _walkPhase;
    float _walkBlend;
    MaterialPropertyBlock _walkBlock;
    float _walkAmp = 34f;

    // Obstacle avoidance state.
    bool _detouring;
    float _detourSide = 1f;
    float _stopTimer;

    // 词条状态：冰霜减速 / 烈焰灼烧 / 震荡击退
    float _slowTimer;
    float _slowMul = 1f;
    float _burnTimer;
    float _burnDps;
    float _burnTick;
    float _burnFxTimer;
    Vector3 _knockVel;

    static Material _skinMat, _suitMat, _tieMat, _eyeMat;
    static Material _hitFlash;
    static readonly Dictionary<int, Material[]> _flashBuffers = new Dictionary<int, Material[]>();

    /// <summary>Per-submesh white material array for the hit flash, cached by length.</summary>
    static Material[] FlashBuffer(int length)
    {
        if (_flashBuffers.TryGetValue(length, out var buf)) return buf;
        buf = new Material[length];
        for (int i = 0; i < length; i++) buf[i] = _hitFlash;
        _flashBuffers[length] = buf;
        return buf;
    }

    static void EnsureMaterials()
    {
        if (_skinMat != null) return;
        _skinMat = Mat(new Color(0.42f, 0.66f, 0.32f));
        _suitMat = Mat(new Color(0.42f, 0.33f, 0.24f));
        _tieMat = Mat(new Color(0.62f, 0.08f, 0.08f));
        _eyeMat = Mat(new Color(0.05f, 0.05f, 0.08f));
    }

    void Awake()
    {
        BuildVisual();
        CaptureRenderers();
    }

    /// <summary>记录外观 renderer 与原始材质，供受击闪白后精确还原。</summary>
    void CaptureRenderers()
    {
        _renderers = GetComponentsInChildren<Renderer>();
        // Snapshot the original materials (per renderer, may be multi-submesh) so
        // the hit flash can be undone exactly.
        _origMaterials = new Material[_renderers.Length][];
        for (int i = 0; i < _renderers.Length; i++)
            _origMaterials[i] = _renderers[i].sharedMaterials;
    }

    // ---- 3D 模型外观 ---------------------------------------------------------

    static void EnsureModel()
    {
        if (_modelChecked) return;
        _modelChecked = true;
        _typeModelPrefabs = new GameObject[TypeCount];
        for (int i = 0; i < TypeCount; i++)
        {
            _typeModelPrefabs[i] = Resources.Load<GameObject>(TypeModelPath[i]);
            if (_typeModelPrefabs[i] == null)
                Debug.LogWarning("[Zombie] model not found at Resources/" + TypeModelPath[i]);
        }
        // 某类型模型缺失时用普通僵尸模型顶替（BOSS 缺失时退回大型僵尸，体型更接近）
        if (_typeModelPrefabs[0] != null)
        {
            if (_typeModelPrefabs[3] == null) _typeModelPrefabs[3] = _typeModelPrefabs[1];
            for (int i = 1; i < TypeCount; i++)
                if (_typeModelPrefabs[i] == null) _typeModelPrefabs[i] = _typeModelPrefabs[0];
        }
        else
        {
            _oldModelPrefab = Resources.Load<GameObject>("Zombie/zombie_low");
            Debug.LogWarning("[Zombie] model not found at Resources/Zombie/zombie_low_new, using fallback.");
        }
    }

    /// <summary>按类型取步态网格：给没有骨骼的模型烘焙腿/手臂/小腿权重（每个类型只做一次）。</summary>
    static Mesh RiggedMesh(int ti)
    {
        if (_typeMeshes == null)
        {
            _typeMeshes = new Mesh[TypeCount];
            _typeRigs = new ZombieRig.RigParams[TypeCount];
        }
        if (_typeMeshes[ti] != null) return _typeMeshes[ti];
        if (_typeModelPrefabs == null || _typeModelPrefabs[ti] == null) return null;
        var mf = _typeModelPrefabs[ti].GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return null;
        _typeMeshes[ti] = ZombieRig.Bake(mf.sharedMesh, ti, out _typeRigs[ti]);
        return _typeMeshes[ti];
    }

    /// <summary>按类型取材质：专属漫反射贴图 + 程序化步态着色器，用 color 微调色调区分各类型。</summary>
    static Material TypeMaterial(ZombieType type)
    {
        int i = Mathf.Clamp((int)type, 0, TypeCount - 1);
        if (_typeMats == null) _typeMats = new Material[TypeCount];
        if (_typeMats[i] != null) return _typeMats[i];

        if (_typeTextures == null) _typeTextures = new Texture2D[TypeCount];
        var tex = _typeTextures[i];
        if (tex == null)
        {
            tex = Resources.Load<Texture2D>(TypeTexturePath[i]);
            if (tex == null) tex = Resources.Load<Texture2D>("Zombie/zombie_new_albedo");
            _typeTextures[i] = tex;
        }
        var walkShader = Shader.Find("ZombieForest/ZombieWalk");
        Material mat;
        if (walkShader != null && _typeRigs != null)
        {
            mat = new Material(walkShader);
            mat.mainTexture = tex;
            mat.color = TypeTint[i];
            mat.SetFloat("_Glossiness", 0.12f);
            mat.SetFloat("_Metallic", 0f);
            var rp = _typeRigs[i];
            mat.SetFloat("_HipY", rp.hipY);
            mat.SetFloat("_KneeY", rp.kneeY);
            mat.SetFloat("_HipZ", rp.hipZ);
            mat.SetFloat("_LegLen", rp.legLen);
            mat.SetFloat("_ShoulderY", rp.shoulderY);
            mat.SetFloat("_ShoulderZ", rp.shoulderZ);
        }
        else
        {
            // 兜底：着色器缺失时退回静态 Standard 材质（仍保留躯干摆动）
            mat = new Material(Shader.Find("Standard"));
            mat.mainTexture = tex;
            mat.color = TypeTint[i];
            mat.SetFloat("_Glossiness", 0.12f);
            mat.SetFloat("_Metallic", 0f);
        }
        _typeMats[i] = mat;
        return mat;
    }

    /// <summary>
    /// 3D 模型外观：按类型选模型（普通=zombie_low_new / 大型=zombie_big / 小型=zombie_small），
    /// 共用漫反射贴图，按类型身高缩放和色调区分。
    /// 返回 false 表示没有可用模型，交给程序化分体兜底。
    /// </summary>
    bool BuildModelVisual(ZombieType type)
    {
        EnsureModel();
        int ti = Mathf.Clamp((int)type, 0, TypeCount - 1);
        var prefab = _typeModelPrefabs != null ? _typeModelPrefabs[ti] : null;
        if (prefab != null)
        {
            if (_modelRoot != null)
            {
                // 先摘出层级，避免旧模型在本帧 Destroy 前被 CaptureRenderers 抓到
                _modelRoot.SetParent(null, false);
                RuntimeUtil.Kill(_modelRoot.gameObject);
            }

            var inst = Instantiate(prefab, transform);
            inst.name = "Zombie Model";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            float h = targetHeight * TypeInfo[ti].HeightMul;
            inst.transform.localScale = Vector3.one * (h / ModelHeight);

            // 换成带步态权重的网格副本（uv2/uv3/uv4），所有同类型僵尸共用
            var rigged = RiggedMesh(ti);
            if (rigged != null)
            {
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                    if (mf.sharedMesh != null) mf.sharedMesh = rigged;
            }

            var mat = TypeMaterial(type);
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
                r.sharedMaterial = mat;

            _modelRoot = inst.transform;
            CaptureRenderers();
            return true;
        }

        // 旧 OBJ（无贴图、双色蒙皮）兜底
        if (useImportedModel && _oldModelPrefab != null)
        {
            if (_modelRoot != null)
            {
                _modelRoot.SetParent(null, false);
                RuntimeUtil.Kill(_modelRoot.gameObject);
            }
            var inst = Instantiate(_oldModelPrefab, transform);
            inst.name = "Zombie Model";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one * (targetHeight / 0.2527f);
            _modelRoot = inst.transform;
            if (!ApplyTwoTone(inst))
            {
                foreach (var r in inst.GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = _sharedSkin;
            }
            CaptureRenderers();
            return true;
        }
        return false;
    }

    /// <summary>命中盒按类型身高缩放，否则小个子僵尸的"头"会飘在头顶上。</summary>
    void ApplyHitboxScale(float heightMul)
    {
        float h = targetHeight * heightMul;
        if (_headCol != null)
        {
            _headCol.transform.localPosition = new Vector3(0f, h * 0.86f, 0.01f);
            ((SphereCollider)_headCol).radius = h * 0.158f;
        }
        if (_bodyCol != null)
        {
            _bodyCol.transform.localPosition = new Vector3(0f, h * 0.47f, 0f);
            var cap = _bodyCol as CapsuleCollider;
            if (cap != null)
            {
                cap.height = h * 0.93f;
                cap.radius = h * 0.23f;
            }
        }
    }

    static GameObject Part(string name, PrimitiveType type, Transform parent,
                            Vector3 localPos, Vector3 localScale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        Object.Destroy(go.GetComponent<Collider>());
        return go;
    }

    void BuildVisual()
    {
        EnsureMaterials();
        _sharedSkin = _skinMat;
        _sharedSuit = _suitMat;

        // 优先用 3D 模型（带贴图）；没有模型才退回程序化分体
        if (!BuildModelVisual(Type))
        {
            // ---- articulated PvZ-style zombie, ~1.2 m tall ----
            _torso = new GameObject("Body").transform;
            _torso.SetParent(transform, false);

            // Hips / suit torso: capsule 0.35..0.95.
            Part("Torso", PrimitiveType.Capsule, _torso,
                 new Vector3(0f, 0.62f, 0f), new Vector3(0.42f, 0.33f, 0.34f), _sharedSuit);
            // Red tie on the chest.
            Part("Tie", PrimitiveType.Cube, _torso,
                 new Vector3(0f, 0.70f, 0.185f), new Vector3(0.07f, 0.24f, 0.03f), _tieMat);
            // Head: green sphere with dark cartoon eyes.
            Part("Head", PrimitiveType.Sphere, _torso,
                 new Vector3(0f, 1.10f, 0.02f), Vector3.one * 0.34f, _sharedSkin);
            Part("EyeL", PrimitiveType.Sphere, _torso,
                 new Vector3(-0.075f, 1.14f, 0.165f), Vector3.one * 0.055f, _eyeMat);
            Part("EyeR", PrimitiveType.Sphere, _torso,
                 new Vector3(0.075f, 1.14f, 0.165f), Vector3.one * 0.055f, _eyeMat);

            // Legs: hip pivots at y=0.55 so they swing around the X axis like knees/hips.
            _legL = new GameObject("LegL").transform;
            _legL.SetParent(_torso, false);
            _legL.localPosition = new Vector3(-0.115f, 0.55f, 0f);
            Part("LegMeshL", PrimitiveType.Capsule, _legL,
                 new Vector3(0f, -0.27f, 0f), new Vector3(0.15f, 0.27f, 0.15f), _sharedSuit);
            _legR = new GameObject("LegR").transform;
            _legR.SetParent(_torso, false);
            _legR.localPosition = new Vector3(0.115f, 0.55f, 0f);
            Part("LegMeshR", PrimitiveType.Capsule, _legR,
                 new Vector3(0f, -0.27f, 0f), new Vector3(0.15f, 0.27f, 0.15f), _sharedSuit);

            // Arms: shoulder pivots, rotated forward in a classic zombie reach.
            _armL = new GameObject("ArmL").transform;
            _armL.SetParent(_torso, false);
            _armL.localPosition = new Vector3(-0.245f, 0.90f, 0f);
            _armL.localRotation = Quaternion.Euler(-72f, 0f, 8f);
            Part("ArmMeshL", PrimitiveType.Capsule, _armL,
                 new Vector3(0f, -0.22f, 0f), new Vector3(0.11f, 0.22f, 0.11f), _sharedSuit);
            _armR = new GameObject("ArmR").transform;
            _armR.SetParent(_torso, false);
            _armR.localPosition = new Vector3(0.245f, 0.90f, 0f);
            _armR.localRotation = Quaternion.Euler(-72f, 0f, -8f);
            Part("ArmMeshR", PrimitiveType.Capsule, _armR,
                 new Vector3(0f, -0.22f, 0f), new Vector3(0.11f, 0.22f, 0.11f), _sharedSuit);
        }

        // Separate head collider enables headshot detection.
        var headGo = new GameObject("Head Hitbox");
        headGo.transform.SetParent(transform, false);
        headGo.transform.localPosition = new Vector3(0f, 1.03f, 0.02f);
        _headCol = headGo.AddComponent<SphereCollider>();
        ((SphereCollider)_headCol).radius = 0.19f;

        var bodyGo = new GameObject("Body Hitbox");
        bodyGo.transform.SetParent(transform, false);
        bodyGo.transform.localPosition = new Vector3(0f, 0.56f, 0f);
        var cap = bodyGo.AddComponent<CapsuleCollider>();
        cap.height = 1.12f;
        cap.radius = 0.28f;
        _bodyCol = cap;
    }

    // ---- two-tone skinning for the untextured print model -------------------
    // The OBJ has no materials, so split it into two submeshes by height:
    // head (upper ~22%) gets zombie skin, the rest gets the brown suit.
    static Mesh _twoToneMesh;
    static Material[] _twoToneMats;

    static bool ApplyTwoTone(GameObject model)
    {
        var mf = model.GetComponentInChildren<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return false;

        if (_twoToneMesh == null)
        {
            try
            {
                var src = mf.sharedMesh;
                var verts = src.vertices;              // needs Read/Write on the model
                if (verts.Length == 0) return false;

                float minY = float.MaxValue, maxY = float.MinValue;
                for (int i = 0; i < verts.Length; i++)
                {
                    float y = verts[i].y;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
                float cut = Mathf.Lerp(minY, maxY, 0.78f);

                int[] tris = src.triangles;
                var head = new List<int>(tris.Length / 4);
                var body = new List<int>(tris.Length);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    float cy = (verts[tris[i]].y + verts[tris[i + 1]].y + verts[tris[i + 2]].y) / 3f;
                    var dst = cy >= cut ? head : body;
                    dst.Add(tris[i]);
                    dst.Add(tris[i + 1]);
                    dst.Add(tris[i + 2]);
                }

                var mesh = Object.Instantiate(src);
                mesh.name = "ZombieTwoTone";
                mesh.subMeshCount = 2;
                mesh.SetTriangles(body, 0, false);
                mesh.SetTriangles(head, 1, false);
                mesh.RecalculateBounds();
                _twoToneMesh = mesh;
                _twoToneMats = new[] { _suitMat, _skinMat };
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Zombie] two-tone skin failed, using flat colour: " + e.Message);
                _twoToneMesh = new Mesh();   // sentinel so we don't retry every spawn
                _twoToneMats = null;
            }
        }

        if (_twoToneMesh == null || _twoToneMats == null) return false;
        mf.sharedMesh = _twoToneMesh;
        var mr = mf.GetComponent<MeshRenderer>();
        if (mr != null) mr.sharedMaterials = _twoToneMats;
        return true;
    }

    static Material Mat(Color c)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        return m;
    }

    public void Init(ZombieGameManager game, Transform player, float speed, float health,
                     Vector3 pos, ZombieType type)
    {
        var st = TypeInfo[(int)type];

        Game = game;
        NetId = 0;
        NetworkGhost = false;
        _player = player;
        _speed = speed * st.SpeedMul;
        _maxHealth = health * st.HpMul;
        _health = _maxHealth;
        IsDead = false;
        _attackTimer = Random.Range(0.3f, 1.1f);
        // 对象池复用：先把上一轮可能残留的受击闪白材质还原（击杀那一击会闪白后立刻进池，
        // 不还原的话同类型复用模型就会保持纯白材质出场）。
        RestoreMaterials();
        _flashTimer = 0f;
        _deadTimer = 0f;
        _walkPhase = Random.Range(0f, Mathf.PI * 2f);
        _detouring = false;
        _stopTimer = 0f;
        // 对象池复用：清掉上一只僵尸身上的减速 / 灼烧 / 击退状态
        _slowTimer = 0f;
        _slowMul = 1f;
        _burnTimer = 0f;
        _burnDps = 0f;
        _burnTick = 0f;
        _burnFxTimer = 0f;
        _knockVel = Vector3.zero;

        // 对象池复用：类型变了就换模型（缩放 / 色调按类型区分）
        if (type != Type || _modelRoot == null)
        {
            Type = type;
            BuildModelVisual(type);
        }
        ApplyHitboxScale(st.HeightMul);

        transform.position = pos;
        transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        transform.localScale = Vector3.one;
        if (_torso != null) _torso.localPosition = Vector3.zero;
        _walkBlend = 0f;
        if (_modelRoot != null)
        {
            _modelRoot.localPosition = Vector3.zero;
            _modelRoot.localRotation = Quaternion.identity;
        }
        gameObject.SetActive(true);
        // 出场先摆正到站立 A-pose（步态参数清零，避免复用上一局残留的相位/摆动）
        ApplyWalkPose(_walkPhase, 0f, 0.4f);
        if (_modelRoot != null) ApplyHighlight(0f);   // 清掉对象池复用残留的轮廓高亮
        if (_bodyCol != null) _bodyCol.enabled = true;
        if (_headCol != null) _headCol.enabled = true;
    }

    void Update()
    {
        if (IsDead)
        {
            // 阵亡僵尸体也要把没播完的闪白还原，避免白模尸体/白模进对象池
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f) RestoreMaterials();
            }
            _deadTimer -= Time.deltaTime;
            transform.Rotate(0f, 0f, 120f * Time.deltaTime);
            if (_deadTimer <= 0f)
            {
                RestoreMaterials();
                gameObject.SetActive(false);
            }
            return;
        }

        // 联机队友看到的僵尸由主机发来的 zsync 驱动，本地不跑 AI（否则会走偏）
        if (NetworkGhost)
        {
            _walkPhase += Time.deltaTime * 1.8f;
            ApplyWalkPose(_walkPhase, 0.12f, 0.35f);
            return;
        }

        if (_player == null) return;
        Vector3 toPlayer = _player.position - transform.position;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;

        // ---- 词条状态：减速 / 击退 / 灼烧 ----
        float slowMul = 1f;
        if (_slowTimer > 0f)
        {
            _slowTimer -= Time.deltaTime;
            if (_slowTimer > 0f) slowMul = _slowMul;
            else _slowMul = 1f;
        }
        if (_knockVel.sqrMagnitude > 0.0001f)
        {
            Vector3 kp = transform.position + _knockVel * Time.deltaTime;
            kp.x = Mathf.Clamp(kp.x, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
            kp.z = Mathf.Clamp(kp.z, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
            kp.y = ForestBuilder.TerrainHeight(kp.x, kp.z);
            transform.position = kp;
            _knockVel = Vector3.Lerp(_knockVel, Vector3.zero, 1f - Mathf.Exp(-6f * Time.deltaTime));
        }
        if (_burnTimer > 0f)
        {
            _burnTimer -= Time.deltaTime;
            _burnTick -= Time.deltaTime;
            _burnFxTimer -= Time.deltaTime;
            if (_burnFxTimer <= 0f)
            {
                _burnFxTimer = 0.2f;
                CombatFX.FlamePuff(ChestWorld + Vector3.up * 0.08f, 0.7f);
            }
            if (_burnTick <= 0f)
            {
                _burnTick = 0.5f;
                TakeBurnDamage(_burnDps * 0.5f);
                if (IsDead) return;
            }
            if (_burnTimer <= 0f) { _burnDps = 0f; _burnTick = 0f; _burnFxTimer = 0f; }
        }

        Vector3 moveDir = Vector3.zero;
        float actualSpeed = 0f;
        if (dist > 0.01f)
        {
            Vector3 dir = toPlayer / dist;
            moveDir = ChooseMoveDir(dir);
            if (moveDir.sqrMagnitude > 0.001f)
            {
                actualSpeed = _speed * slowMul;
                var p = transform.position + moveDir * (actualSpeed * Time.deltaTime);
                p.x = Mathf.Clamp(p.x, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
                p.z = Mathf.Clamp(p.z, -ForestBuilder.MoveLimit, ForestBuilder.MoveLimit);
                p.y = ForestBuilder.TerrainHeight(p.x, p.z);
                transform.position = p;
                transform.rotation = Quaternion.Slerp(transform.rotation,
                    Quaternion.LookRotation(moveDir), 6f * Time.deltaTime);
            }
        }
        AnimateWalk(moveDir.sqrMagnitude > 0.001f, actualSpeed);

        _attackTimer -= Time.deltaTime;
        // BOSS 手臂长、动作慢：攻击距离与伤害都放大，其余沿用僵尸逻辑
        bool boss = Type == ZombieType.Boss;
        float reach = boss ? 2.9f : 1.35f;
        if (dist < reach && _attackTimer <= 0f)
        {
            _attackTimer = (boss ? 1.6f : 1.2f) / ZombieBuffs.AttackRateMul;   // 狂乱：攻速 +30% → 间隔变短
            int dmg = Mathf.RoundToInt((boss ? 24f : 10f) * ZombieBuffs.DamageMul);
            if (Game != null) Game.DamagePlayer(dmg, this);
        }

        // 命中轮廓高亮衰减：导入模型走 _walkBlock 的 _Highlight，不再替换纯白材质
        if (_flashTimer > 0f)
        {
            _flashTimer -= Time.deltaTime;
            if (_modelRoot != null)
                ApplyHighlight(_flashTimer > 0f ? Mathf.Clamp01(_flashTimer / 0.18f) : 0f);
            else if (_flashTimer <= 0f && _renderers != null)
                RestoreMaterials();
        }
    }

    /// <summary>命中轮廓高亮强度（0~1），通过步态 PropertyBlock 传给 ZombieWalk 着色器。</summary>
    void ApplyHighlight(float amount)
    {
        if (_renderers == null || _renderers.Length == 0) return;
        if (_walkBlock == null) _walkBlock = new MaterialPropertyBlock();
        _walkBlock.SetFloat("_Highlight", amount);
        for (int i = 0; i < _renderers.Length; i++)
            if (_renderers[i] != null) _renderers[i].SetPropertyBlock(_walkBlock);
    }

    /// Stop briefly when an obstacle is ahead, then walk around it.
    Vector3 ChooseMoveDir(Vector3 dir)
    {
        const float ahead = 0.95f;
        if (!ForestBuilder.ObstacleAt(transform.position + dir * ahead))
        {
            _detouring = false;
            return dir;
        }

        if (!_detouring)
        {
            _detouring = true;
            _stopTimer = 0.35f; // stop for a beat before going around
            // Prefer the side that is already more open.
            Vector3 right = new Vector3(dir.z, 0f, -dir.x);
            _detourSide = ForestBuilder.ObstacleAt(transform.position + (dir + right * 0.7f).normalized * ahead) ? -1f : 1f;
        }

        if (_stopTimer > 0f)
        {
            _stopTimer -= Time.deltaTime;
            return Vector3.zero;
        }

        float[] angles = { 50f, 95f, 140f, -50f, -95f, -140f };
        for (int i = 0; i < angles.Length; i++)
        {
            float a = angles[i] * _detourSide;
            var cand = Quaternion.Euler(0f, a, 0f) * dir;
            if (!ForestBuilder.ObstacleAt(transform.position + cand * 1.1f))
                return cand;
        }
        return Quaternion.Euler(0f, 180f, 0f) * dir; // fully boxed in: turn around
    }

    /// <summary>
    /// 拟人化步行：四肢摆动在 ZombieWalk 顶点着色器里做（髋摆、膝弯、反向摆臂、支撑脚贴地下沉），
    /// 这里负责步频计算与躯干重心（前倾、左右换重心、髋部扭转）。
    /// _walkSpeed 为本帧实际水平移动速度。
    /// </summary>
    void AnimateWalk(bool walking, float speed)
    {
        if (_modelRoot != null)
        {
            float dt = Time.deltaTime;
            float height = targetHeight * TypeInfo[(int)Type].HeightMul;
            // 步幅随速度略变；步频 = 速度 / 单步长，让脚的向后速度与地面移动基本一致（不再滑冰）
            float stride = Mathf.Lerp(0.30f, 0.46f, Mathf.InverseLerp(0.45f, 1.15f, speed));
            float legLen = 0.50f * height;
            float stepLen = Mathf.Max(0.25f, 2f * legLen * Mathf.Sin(stride));
            float cycleRate = Mathf.Clamp(speed / stepLen, 0.45f, 2.1f);

            _walkBlend = Mathf.MoveTowards(_walkBlend, walking ? 1f : 0f, dt * 4.5f);
            if (walking || _walkBlend > 0.001f)
                _walkPhase += cycleRate * Mathf.PI * 2f * dt;
            if (_walkPhase > Mathf.PI * 2f) _walkPhase -= Mathf.PI * 2f;

            float s = Mathf.Sin(_walkPhase);
            float blend = _walkBlend;
            // 躯干：微微前倾；双脚分开时略压深一点，重心左右转移 + 髋部反向小幅扭转
            _modelRoot.localPosition = Vector3.zero;
            _modelRoot.localRotation = Quaternion.Euler(
                5.5f * blend + Mathf.Abs(s) * 1.5f * blend,
                s * 3.0f * blend,
                -s * 2.6f * blend);

            ApplyWalkPose(_walkPhase, blend, stride);
            return;
        }

        if (_torso == null || _legL == null) return;
        if (walking) _walkPhase += (_speed * 3.2f + 0.8f) * Time.deltaTime;
        float swingDeg = walking ? Mathf.Sin(_walkPhase) * _walkAmp : 0f;
        _legL.localRotation = Quaternion.Slerp(_legL.localRotation, Quaternion.Euler(swingDeg, 0f, 0f), 12f * Time.deltaTime);
        _legR.localRotation = Quaternion.Slerp(_legR.localRotation, Quaternion.Euler(-swingDeg, 0f, 0f), 12f * Time.deltaTime);

        // Subtle bob synced with the steps.
        float bob = walking ? Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.045f : 0f;
        _torso.localPosition = new Vector3(0f, bob, 0f);

        // Arms sway a little around the zombie reach pose.
        if (_armL != null)
        {
            float sway = Mathf.Sin(_walkPhase) * 5f;
            _armL.localRotation = Quaternion.Euler(-72f + sway, 0f, 8f);
            _armR.localRotation = Quaternion.Euler(-72f - sway, 0f, -8f);
        }
    }

    /// <summary>把本帧步态参数通过 MaterialPropertyBlock 交给 ZombieWalk 着色器（每个僵尸相位独立）。</summary>
    void ApplyWalkPose(float phase, float amount, float stride)
    {
        if (_renderers == null || _renderers.Length == 0) return;
        if (_walkBlock == null) _walkBlock = new MaterialPropertyBlock();
        _walkBlock.SetFloat("_WalkPhase", phase);
        _walkBlock.SetFloat("_WalkAmt", amount);
        _walkBlock.SetFloat("_StrideAngle", stride);
        for (int i = 0; i < _renderers.Length; i++)
            if (_renderers[i] != null) _renderers[i].SetPropertyBlock(_walkBlock);
    }

    void RestoreMaterials()
    {
        if (_renderers == null || _origMaterials == null) return;
        int n = Mathf.Min(_renderers.Length, _origMaterials.Length);
        for (int i = 0; i < n; i++)
            if (_renderers[i] != null && _origMaterials[i] != null)
                _renderers[i].sharedMaterials = _origMaterials[i];
    }

    public bool IsHeadshot(Collider hitCollider)
    {
        return hitCollider == _headCol;
    }

    /// <summary>当前血量比例（0..1），处决等词条判断用。</summary>
    public float HealthFrac { get { return _maxHealth > 0f ? Mathf.Clamp01(_health / _maxHealth) : 0f; } }

    /// <summary>冰霜弹：减速（duration 秒内移动速度乘 mul），重复命中刷新时间取更强减速。
    /// fx=false 时不喷冰环（范围减速技能由调用方统一播特效）。</summary>
    public void ApplySlow(float mul, float duration, bool fx = true)
    {
        if (IsDead) return;
        _slowMul = _slowTimer > 0f ? Mathf.Min(_slowMul, mul) : mul;
        _slowTimer = Mathf.Max(_slowTimer, duration);
        if (fx) CombatFX.FrostBurst(ChestWorld, 0.9f);
    }

    /// <summary>烈焰附魔：点燃，持续灼烧（dps × duration），重复命中刷新时间取更高 dps。</summary>
    public void ApplyBurn(float dps, float duration)
    {
        if (IsDead) return;
        _burnDps = Mathf.Max(_burnDps, dps);
        _burnTimer = Mathf.Max(_burnTimer, duration);
        if (_burnTick <= 0f || _burnTick > 0.2f) _burnTick = 0.12f;   // 立刻跳一次
        CombatFX.FlamePuff(ChestWorld, 1f);
    }

    /// <summary>震荡波：沿 dir 施加水平击退初速，在 Update 中衰减消散。</summary>
    public void Knockback(Vector3 dir, float strength)
    {
        if (IsDead) return;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-5f) return;
        _knockVel += dir.normalized * strength;
    }

    /// <summary>持续伤害（灼烧跳字）：不掉闪白、不触发受击音效与命中加分，但致死时正常结算。</summary>
    public void TakeBurnDamage(float damage)
    {
        if (IsDead) return;
        float dealt = Mathf.Min(damage, _health);
        _health -= damage;
        if (Game != null) Game.OnDamageDealt(dealt, this);
        if (_health <= 0f) Die();
    }

    public void TakeDamage(float damage, bool headshot, Vector3 hitPoint, bool fromNetwork = false)
    {
        if (IsDead) return;
        if (!fromNetwork) CoopBridge.ReportHit(this, damage, headshot, hitPoint);
        // BOSS 关按实际造成的伤害算积分（溢出部分不计），交给 Manager 统一结算
        float dealt = Mathf.Min(damage, _health);
        _health -= damage;
        _flashTimer = 0.18f;   // 轮廓高亮持续更久一点，让标记看得清
        GameSfx.PlayZombieHit(headshot);
        // 导入模型用 ZombieWalk 的 Fresnel 轮廓高亮（保留贴图）；只有程序化兜底模型才用纯白闪白
        if (_renderers != null && _modelRoot == null)
        {
            if (_hitFlash == null) _hitFlash = Mat(Color.white);
            foreach (var r in _renderers)
                if (r != null) r.sharedMaterials = FlashBuffer(r.sharedMaterials.Length);
        }
        if (Game != null)
        {
            Game.OnZombieHit(this, headshot, hitPoint);
            Game.OnDamageDealt(dealt, this);
        }
        if (_health <= 0f) Die();
    }

    void Die()
    {
        IsDead = true;
        _deadTimer = 1.6f;
        // 致命一击会先把材质换成纯白闪帧；这里立刻还原，尸体保持正常颜色，
        // 也保证 1.6s 后回收进对象池时不是白模。导入模型还要清掉轮廓高亮。
        _flashTimer = 0f;
        if (_modelRoot != null) ApplyHighlight(0f);
        RestoreMaterials();
        if (_bodyCol != null) _bodyCol.enabled = false;
        if (_headCol != null) _headCol.enabled = false;
        if (!NetworkGhost) CoopBridge.ReportDeath(this);
        // BOSS 倒下时给一次大范围爆裂表现（小僵尸沿用原逻辑）
        if (Type == ZombieType.Boss && !NetworkGhost)
        {
            CombatFX.Explosion(ChestWorld, 2.2f, CombatFX.MeteorColor);
            CombatFX.ShockRing(transform.position + Vector3.up * 0.12f, 4.5f,
                               CombatFX.ExplosionColor, 0.16f, 0.55f);
            GameSfx.PlayExplosion();
        }
        if (Game != null) Game.OnZombieKilled(this);
    }

    /// <summary>队友收到主机的 zdead：只做本地表现，不计分、不再上报。</summary>
    public void DieFromNetwork()
    {
        if (IsDead) return;
        IsDead = true;
        _deadTimer = 0.5f;
        _flashTimer = 0f;
        RestoreMaterials();
        if (_bodyCol != null) _bodyCol.enabled = false;
        if (_headCol != null) _headCol.enabled = false;
    }

    public void Deactivate()
    {
        RestoreMaterials();
        _flashTimer = 0f;
        gameObject.SetActive(false);
    }
}
