using System.Collections.Generic;
using UnityEngine;

/// <summary>强化卡池。普通=数值，稀有=机制，史诗=武器进化。</summary>
public enum PerkId
{
    // --- 普通：通用 ---
    Lifesteal, IronSkin, Dodge, Regen, Swift, Crit,
    // --- 普通：枪系 ---
    Pierce, DoubleShot, MagSize, FastReload, ExplosiveRounds, FrostShot, HawkEye, Scavenger,
    // --- 普通：刀系 ---
    SwordEnchant, SwiftStrike, BladeReach, FlameBlade, Executioner,
    // --- 稀有：通用 ---
    Berserk, Thorns, Chain, CorpseBurst, Shockwave, TimeField, Meteor, FrostNova,
    // --- 稀有：枪系 ---
    AmmoRegen, Ricochet,
    // --- 稀有：刀系 ---
    SwordWave, Boomerang, SwordAura,
    // --- 史诗：武器进化（同一把武器只能选一条线）---
    GunOvercharge, GunPlasma, GunRailgun,
    SwordEnergy, SwordRift, SwordStorm, SwordTempest,
}

public enum Rarity { Common, Rare, Epic }

/// <summary>卡牌归属的武器体系。Shared 两边都能拿。</summary>
public enum PerkPool { Shared, Gun, Sword }

/// <summary>
/// 词条数据与聚合属性。静态类，因为它只是本局的状态，不需要挂在场景对象上。
/// 卡池按武器分池：只持刀时不会出现枪卡，反之亦然。
/// </summary>
public static class Perks
{
    public struct Def
    {
        public PerkId Id;
        public string Name;
        public string Desc;
        public Rarity Rarity;
        public PerkPool Pool;

        public Def(PerkId id, string name, string desc, Rarity rarity, PerkPool pool)
        {
            Id = id;
            Name = name;
            Desc = desc;
            Rarity = rarity;
            Pool = pool;
        }
    }

    public static readonly Def[] All =
    {
        // 普通 · 通用
        new Def(PerkId.Lifesteal,    "吸血",   "每次击杀回 4 血",   Rarity.Common, PerkPool.Shared),
        new Def(PerkId.IronSkin,     "铁皮",   "生命上限 +25",      Rarity.Common, PerkPool.Shared),
        new Def(PerkId.Dodge,        "闪避",   "20% 概率完全免伤",  Rarity.Common, PerkPool.Shared),
        new Def(PerkId.Regen,        "再生",   "进营地回 20 血",    Rarity.Common, PerkPool.Shared),
        new Def(PerkId.Swift,        "疾行",   "移速 +15%",        Rarity.Common, PerkPool.Shared),
        new Def(PerkId.Crit,         "暴击",   "15% 概率双倍伤害",  Rarity.Common, PerkPool.Shared),

        // 普通 · 枪系
        new Def(PerkId.Pierce,       "穿甲",   "子弹伤害 +25%",     Rarity.Common, PerkPool.Gun),
        new Def(PerkId.DoubleShot,   "双发",   "每次射击多 1 弹丸", Rarity.Common, PerkPool.Gun),
        new Def(PerkId.MagSize,      "扩容",   "弹匣 +15 发",       Rarity.Common, PerkPool.Gun),
        new Def(PerkId.FastReload,   "快换",   "换弹时间 -40%",     Rarity.Common, PerkPool.Gun),
        new Def(PerkId.ExplosiveRounds, "爆裂弹", "命中引发小范围爆炸", Rarity.Common, PerkPool.Gun),
        new Def(PerkId.FrostShot,    "冰霜弹", "命中减速 40% 2.5秒", Rarity.Common, PerkPool.Gun),
        new Def(PerkId.HawkEye,      "鹰眼",   "爆头伤害 +60%",     Rarity.Common, PerkPool.Gun),
        new Def(PerkId.Scavenger,    "拾荒者", "击杀 25% 概率补 1 发", Rarity.Common, PerkPool.Gun),

        // 普通 · 刀系
        new Def(PerkId.SwordEnchant, "附魔",   "刀伤 +40%",        Rarity.Common, PerkPool.Sword),
        new Def(PerkId.SwiftStrike,  "疾斩",   "挥砍速度 +22%",     Rarity.Common, PerkPool.Sword),
        new Def(PerkId.BladeReach,   "刃域",   "挥砍范围 +18%",     Rarity.Common, PerkPool.Sword),
        new Def(PerkId.FlameBlade,   "烈焰附魔", "命中点燃 持续灼烧",   Rarity.Common, PerkPool.Sword),
        new Def(PerkId.Executioner,  "处决",   "残血僵尸 刀伤+60%", Rarity.Common, PerkPool.Sword),

        // 稀有 · 通用
        new Def(PerkId.Berserk,      "狂怒",   "血越少 伤害越高",   Rarity.Rare,   PerkPool.Shared),
        new Def(PerkId.Thorns,       "荆棘",   "被咬时反弹 15 点",  Rarity.Rare,   PerkPool.Shared),
        new Def(PerkId.Chain,        "连锁",   "击杀时向周围放电",  Rarity.Rare,   PerkPool.Shared),
        new Def(PerkId.CorpseBurst,  "尸爆术", "击杀时尸体爆裂",    Rarity.Rare,   PerkPool.Shared),
        new Def(PerkId.Shockwave,    "震荡波", "每 6 秒震退周围僵尸", Rarity.Rare,  PerkPool.Shared),
        new Def(PerkId.TimeField,    "时缓力场", "每 8 秒减速周围僵尸", Rarity.Rare, PerkPool.Shared),
        new Def(PerkId.Meteor,       "天火陨石", "每 8 秒天降火球",   Rarity.Rare,   PerkPool.Shared),
        new Def(PerkId.FrostNova,    "冰霜新星", "被咬时冰封周围僵尸", Rarity.Rare,  PerkPool.Shared),

        // 稀有 · 枪系
        new Def(PerkId.AmmoRegen,    "弹药再生", "每秒自动回 1 发",  Rarity.Rare,   PerkPool.Gun),
        new Def(PerkId.Ricochet,     "弹跳弹", "命中后弹向附近僵尸",  Rarity.Rare,   PerkPool.Gun),

        // 稀有 · 刀系
        new Def(PerkId.SwordWave,    "剑气",   "挥刀射出飞行剑气",  Rarity.Rare,   PerkPool.Sword),
        new Def(PerkId.Boomerang,    "回旋刃", "挥刀掷出回旋飞刃",  Rarity.Rare,   PerkPool.Sword),
        new Def(PerkId.SwordAura,    "周身剑阵", "6 把飞剑环绕，持续切割近身僵尸", Rarity.Rare, PerkPool.Sword),

        // 史诗 · 枪系进化（三选一）
        new Def(PerkId.GunOvercharge, "过载核心", "射速+30% 伤害+25%", Rarity.Epic, PerkPool.Gun),
        new Def(PerkId.GunPlasma,     "等离子炮", "命中引发范围爆炸",  Rarity.Epic, PerkPool.Gun),
        new Def(PerkId.GunRailgun,    "湮灭射线", "子弹化为贯穿激光",  Rarity.Epic, PerkPool.Gun),

        // 史诗 · 刀系进化（三选一）
        new Def(PerkId.SwordEnergy,   "能量刃",   "更长更痛 金色刀光", Rarity.Epic, PerkPool.Sword),
        new Def(PerkId.SwordRift,     "裂空刃",   "挥砍自带剑气",     Rarity.Epic, PerkPool.Sword),
        new Def(PerkId.SwordStorm,    "剑刃风暴", "挥砍绽放环形剑气",  Rarity.Epic, PerkPool.Sword),
        new Def(PerkId.SwordTempest,  "万剑归宗", "剑阵进阶：12 把飞剑 + 自动剑气", Rarity.Epic, PerkPool.Sword),
    };

    static readonly Dictionary<PerkId, int> Owned = new Dictionary<PerkId, int>();

    /// <summary>本局已经出现过的卡（选了没选都算）：一局内同一张卡不重复出现。</summary>
    static readonly HashSet<PerkId> SeenThisRun = new HashSet<PerkId>();

    // ---- 开局武器配置带来的基础倍率（由 GameManager 设置）----
    public static float LoadoutSwordMul = 1f;
    public static float LoadoutGunMagMul = 1f;
    public static float LoadoutGunRateMul = 1f;
    public static float LoadoutMoveMul = 1f;

    public static void Reset()
    {
        Owned.Clear();
        SeenThisRun.Clear();
        LoadoutSwordMul = 1f;
        LoadoutGunMagMul = 1f;
        LoadoutGunRateMul = 1f;
        LoadoutMoveMul = 1f;
        PlayerHpRatio = 1f;
    }

    public static void Add(PerkId id)
    {
        Owned.TryGetValue(id, out int n);
        Owned[id] = n + 1;
    }

    public static int Count(PerkId id)
    {
        return Owned.TryGetValue(id, out int n) ? n : 0;
    }

    public static bool Has(PerkId id)
    {
        return Count(id) > 0;
    }

    public static IEnumerable<PerkId> Acquired { get { return Owned.Keys; } }

    /// <summary>本局已获得的词条总层数（HUD 显示用）。</summary>
    public static int TotalOwned
    {
        get
        {
            int n = 0;
            foreach (var v in Owned.Values) n += v;
            return n;
        }
    }

    // ---- 武器进化状态 ----
    public static bool IsOvercharge { get { return Has(PerkId.GunOvercharge); } }
    public static bool IsPlasma { get { return Has(PerkId.GunPlasma); } }
    public static bool IsRailgun { get { return Has(PerkId.GunRailgun); } }
    public static bool IsEnergyBlade { get { return Has(PerkId.SwordEnergy); } }
    public static bool IsRiftBlade { get { return Has(PerkId.SwordRift); } }
    public static bool IsStormBlade { get { return Has(PerkId.SwordStorm); } }
    public static bool IsSwordTempest { get { return Has(PerkId.SwordTempest); } }
    public static bool HasGunEvo { get { return IsOvercharge || IsPlasma || IsRailgun; } }
    public static bool HasSwordEvo { get { return IsEnergyBlade || IsRiftBlade || IsStormBlade || IsSwordTempest; } }

    // ---- 聚合属性：武器、玩家、结算都从这里读 ----

    public static float BulletDamageMul { get { return 1f + 0.25f * Count(PerkId.Pierce); } }
    public static float SwordDamageMul { get { return 1f + 0.40f * Count(PerkId.SwordEnchant); } }
    public static float ReloadMul { get { return Mathf.Pow(0.6f, Count(PerkId.FastReload)); } }
    public static float MoveSpeedMul { get { return 1f + 0.15f * Count(PerkId.Swift); } }
    public static float CritChance { get { return 0.15f * Count(PerkId.Crit); } }
    public static float DodgeChance { get { return 0.20f * Count(PerkId.Dodge); } }
    public static int MagazineBonus { get { return 15 * Count(PerkId.MagSize); } }
    public static int LifestealPerKill { get { return 4 * Count(PerkId.Lifesteal); } }
    public static int RegenPerFloor { get { return 20 * Count(PerkId.Regen); } }
    public static int ExtraShots { get { return Count(PerkId.DoubleShot); } }
    public static float BonusMaxHealth { get { return 25f * Count(PerkId.IronSkin); } }
    public static int ThornsDamage { get { return 15 * Count(PerkId.Thorns); } }

    // 刀系数值
    /// <summary>挥砍冷却倍率：疾斩每层 ×0.78。</summary>
    public static float SwingCooldownMul { get { return Mathf.Pow(0.78f, Count(PerkId.SwiftStrike)); } }
    /// <summary>刃域带来的挥砍范围倍率。</summary>
    public static float BladeReachMul { get { return 1f + 0.18f * Count(PerkId.BladeReach); } }
    /// <summary>能量刃：刀身更长、伤害更高。</summary>
    public static float SwordEvoDamageMul { get { return IsEnergyBlade ? 1.40f : (IsRiftBlade ? 1.12f : (IsStormBlade ? 1.15f : (IsSwordTempest ? 1.20f : 1f))); } }
    public static float SwordEvoReachMul { get { return IsEnergyBlade ? 1.25f : (IsStormBlade ? 1.12f : (IsSwordTempest ? 1.10f : 1f)); } }
    /// <summary>裂空刃：挥砍自带剑气，且剑气更强。</summary>
    public static bool WaveAlways { get { return Has(PerkId.SwordWave) || IsRiftBlade; } }
    public static float WaveDamageMul { get { return IsRiftBlade ? 1.40f : 1f; } }

    /// <summary>周身剑阵：稀有卡开启，万剑归宗进化后自动获得并强化。</summary>
    public static bool HasSwordAura { get { return Has(PerkId.SwordAura) || IsSwordTempest; } }
    public static int SwordAuraCount { get { return IsSwordTempest ? 12 : 6; } }
    public static float SwordAuraRadius { get { return IsSwordTempest ? 3.2f : 2.4f; } }
    public static float SwordAuraDamage
    {
        get { return (IsSwordTempest ? 26f : 16f) * Mathf.Max(1, Count(PerkId.SwordAura)); }
    }
    public static float SwordAuraInterval { get { return IsSwordTempest ? 0.60f : 0.85f; } }
    /// <summary>万剑归宗：每 2.5 秒自动向最近僵尸发射一道剑气。</summary>
    public static float SwordAuraAutoWaveInterval { get { return IsSwordTempest ? 2.5f : 0f; } }

    // 枪系数值
    /// <summary>过载核心：射速更快、伤害更高；湮灭射线：射速更慢、伤害更高。</summary>
    public static float GunFireRateMul { get { return IsOvercharge ? 0.77f : (IsRailgun ? 1.5f : 1f); } }
    public static float GunEvoDamageMul { get { return IsOvercharge ? 1.25f : (IsPlasma ? 1.10f : (IsRailgun ? 1.30f : 1f)); } }
    /// <summary>等离子炮：命中点范围爆炸。</summary>
    public static float PlasmaRadius { get { return IsPlasma ? 1.8f : 0f; } }
    public static float PlasmaDamageFrac { get { return 0.55f; } }

    // ---- 新词条：带特效的机制卡 ----
    /// <summary>爆裂弹（枪）：命中引发小范围爆炸（已有等离子炮进化时由等离子接管，不重复触发）。</summary>
    public static float ExplosiveRadius { get { return Has(PerkId.ExplosiveRounds) ? 1.6f : 0f; } }
    public static float ExplosiveFrac { get { return 0.45f; } }

    /// <summary>冰霜弹（枪）：命中使僵尸减速。</summary>
    public static float FrostSlowFactor { get { return Has(PerkId.FrostShot) ? 0.60f : 1f; } }
    public static float FrostDuration { get { return 2.5f; } }

    /// <summary>烈焰附魔（刀）：命中点燃僵尸，持续灼烧。</summary>
    public static float FlameDps { get { return Has(PerkId.FlameBlade) ? 12f * Mathf.Max(1, Count(PerkId.FlameBlade)) : 0f; } }
    public static float FlameDuration { get { return 3.0f; } }

    /// <summary>回旋刃（刀）：挥砍时掷出回旋飞刃。</summary>
    public static bool HasBoomerang { get { return Has(PerkId.Boomerang); } }
    public static float BoomerangFrac { get { return 0.80f; } }

    /// <summary>尸爆术（通用）：击杀时尸体爆裂，波及周围僵尸（不再连锁递归）。</summary>
    public static float CorpseBurstRadius { get { return Has(PerkId.CorpseBurst) ? 2.6f : 0f; } }
    public static float CorpseBurstDamage { get { return 45f * Mathf.Max(1, Count(PerkId.CorpseBurst)); } }

    /// <summary>震荡波（通用）：定时向四周释放冲击波，伤害并震退僵尸。</summary>
    public static float ShockwaveInterval { get { return Has(PerkId.Shockwave) ? 6f : 0f; } }
    public static float ShockwaveRadius { get { return 3.8f; } }
    public static float ShockwaveDamage { get { return 26f * Mathf.Max(1, Count(PerkId.Shockwave)); } }
    public static float ShockwaveKnockback { get { return 9f; } }

    /// <summary>鹰眼（枪）：爆头伤害倍率。</summary>
    public static float HeadshotMul { get { return Has(PerkId.HawkEye) ? 1.6f : 1f; } }

    /// <summary>拾荒者（枪）：击杀概率补 1 发弹药。</summary>
    public static float ScavengerChance { get { return Has(PerkId.Scavenger) ? 0.25f : 0f; } }

    /// <summary>处决（刀）：对残血（<50%）僵尸的刀伤倍率。</summary>
    public static float ExecuteMul { get { return Has(PerkId.Executioner) ? 1.6f : 1f; } }

    /// <summary>弹跳弹（枪）：命中后向附近僵尸弹跳（金色电弧）。</summary>
    public static bool HasRicochet { get { return Has(PerkId.Ricochet); } }
    public static float RicochetFrac { get { return 0.55f; } }
    public static float RicochetRange { get { return 3.2f; } }
    public static int RicochetHops { get { return 2; } }

    /// <summary>时缓力场（通用）：定时减速周围僵尸（紫环）。</summary>
    public static float TimeFieldInterval { get { return Has(PerkId.TimeField) ? 8f : 0f; } }
    public static float TimeFieldRadius { get { return 4.2f; } }
    public static float TimeFieldSlow { get { return 0.50f; } }
    public static float TimeFieldDuration { get { return 3f; } }

    /// <summary>天火陨石（通用）：定时天降火球轰击随机僵尸。</summary>
    public static float MeteorInterval { get { return Has(PerkId.Meteor) ? 8f : 0f; } }
    public static float MeteorRadius { get { return 2.6f; } }
    public static float MeteorDamage { get { return 60f; } }

    /// <summary>冰霜新星（通用）：被咬时冰封（减速）周围僵尸。</summary>
    public static float FrostNovaRadius { get { return Has(PerkId.FrostNova) ? 3.5f : 0f; } }
    public static float FrostNovaSlow { get { return 0.40f; } }
    public static float FrostNovaDuration { get { return 3f; } }
    public static float FrostNovaCooldown { get { return 1.5f; } }

    /// <summary>
    /// 玩家当前血量比例，由 ZombieGameManager 每帧写入。
    /// 放在这里是为了让武器不必持有 GameManager 引用就能算狂怒。
    /// </summary>
    public static float PlayerHpRatio = 1f;

    /// <summary>连锁：击杀时向周围单位放电。</summary>
    public static float ChainDamage { get { return 22f * Count(PerkId.Chain); } }
    public static float ChainRadius { get { return 3.2f + 0.6f * Mathf.Max(0, Count(PerkId.Chain) - 1); } }

    /// <summary>狂怒：血量越低伤害越高，满血 1.0，残血最高 1.6。</summary>
    public static float BerserkMul(float hpRatio)
    {
        int n = Count(PerkId.Berserk);
        if (n <= 0) return 1f;
        return 1f + Mathf.Clamp01(1f - hpRatio) * 0.6f * n;
    }

    /// <summary>用当前血量的重载版本，武器直接调这个。</summary>
    public static float BerserkMul()
    {
        return BerserkMul(PlayerHpRatio);
    }

    // ---- 抽取 ----

    /// <summary>史诗进化卡：同一把武器只能走一条线，拿过就不再出现。</summary>
    static bool IsExclusive(PerkId id)
    {
        switch (id)
        {
            case PerkId.GunOvercharge:
            case PerkId.GunPlasma:
            case PerkId.GunRailgun:
                return HasGunEvo;
            case PerkId.SwordEnergy:
            case PerkId.SwordRift:
            case PerkId.SwordStorm:
            case PerkId.SwordTempest:
                return HasSwordEvo;
            case PerkId.SwordWave:
                // 裂空刃自带剑气（WaveAlways），拿到裂空刃后剑气卡就不再出现
                return IsRiftBlade;
            default:
                return false;
        }
    }

    // 稀有度抽取权重：普通 20.8% / 稀有 50.0% / 史诗 29.2%（单张卡）。
    // 三选一里至少出现一张史诗的概率 ≈ 64%，至少一张稀有及以上 ≈ 96%。
    // 想再调手感只改这三个常量（比例即概率），不必改抽取逻辑。
    public const float WeightCommon = 1f;
    public const float WeightRare   = 2.4f;
    public const float WeightEpic   = 1.4f;

    /// <summary>
    /// 按稀有度抽候选：优先稀有/史诗，高档抽空时按剩余权重归一。
    /// 先定档位再档内取卡；某档不可用（武器体系过滤、进化互斥）或已抽空时，
    /// 其余可用档按权重归一，不会退回全池把稀有度打乱。
    /// 不再保底普通：否则第一格 100% 普通会让三档概率重新失衡。
    /// 一局内出现过的卡不再进池（无论选没选），每次三选一的 3 张互不重复；新一局 Reset 清空。
    /// </summary>
    public static List<Def> RollChoices(int n, bool hasSword = true, bool hasGun = true)
    {
        var pool = new List<Def>();
        foreach (var d in All)
        {
            // 只出现当前武器体系的卡
            if (d.Pool == PerkPool.Gun && !hasGun) continue;
            if (d.Pool == PerkPool.Sword && !hasSword) continue;
            if (IsExclusive(d.Id)) continue;
            // 一局内同一张卡不重复出现（选过或只是出现过都算）
            if (SeenThisRun.Contains(d.Id)) continue;
            pool.Add(d);
        }

        var picked = new List<Def>();

        while (picked.Count < n && pool.Count > 0)
        {
            bool hasC = pool.Exists(d => d.Rarity == Rarity.Common);
            bool hasR = pool.Exists(d => d.Rarity == Rarity.Rare);
            bool hasE = pool.Exists(d => d.Rarity == Rarity.Epic);

            float wc = hasC ? WeightCommon : 0f;
            float wr = hasR ? WeightRare : 0f;
            float we = hasE ? WeightEpic : 0f;
            float r = Random.value * (wc + wr + we);

            Rarity want = r < we ? Rarity.Epic
                        : r < we + wr ? Rarity.Rare
                        : Rarity.Common;

            var tier = pool.FindAll(d => d.Rarity == want);
            if (tier.Count == 0) tier = pool;      // 该档已抽空，退回全池
            var pick = tier[Random.Range(0, tier.Count)];
            picked.Add(pick);
            SeenThisRun.Add(pick.Id);              // 出现即记入，本局不再出现
            pool.Remove(pick);
        }
        return picked;
    }

    /// <summary>进化卡的强调色：枪系青、刀系金，和普通/稀有拉开层次。</summary>
    public static Color RarityColor(Rarity r)
    {
        switch (r)
        {
            case Rarity.Rare: return new Color(0.35f, 0.72f, 1f);
            case Rarity.Epic: return new Color(1f, 0.78f, 0.35f);
            // 普通档用冷灰蓝而不是红色：三张全是普通卡时，红色会让整屏看起来
            // 像"三个危险警告"，看不出稀有度阶梯。
            default: return new Color(0.55f, 0.63f, 0.74f);
        }
    }
}
