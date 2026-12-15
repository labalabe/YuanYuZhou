using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 僵尸强化牌：营地三选一里与词条并列出现的「风险牌」。
/// 玩家主动选它 → 之后各层僵尸更强（血 / 速 / 伤害 / 数量），
/// 但本局积分按倍率放大（积分加成或倍数，直接写在卡面描述里）。
/// 一局内每种强化牌最多选一次（Roll 只从未选过的里抽）；Reset() 每局清空。
/// </summary>
public enum ZombieBuffId
{
    Frenzy,     // 狂暴：移速
    ThickHide,  // 铁骨：血量
    Horde,      // 尸潮：数量
    Bloodlust,  // 嗜血：伤害
}

public static class ZombieBuffs
{
    public class Def
    {
        public ZombieBuffId Id;
        public string Name;
        public string Desc;
        public float HpAdd;      // 僵尸血量加成（0.25 = +25%）
        public float SpeedAdd;
        public float DamageAdd;
        public int CountAdd;
        public float ScoreMul;   // 本局积分倍率（乘算）

        public Def(ZombieBuffId id, string name, string desc,
                   float hpAdd, float speedAdd, float damageAdd, int countAdd, float scoreMul)
        {
            Id = id; Name = name; Desc = desc;
            HpAdd = hpAdd; SpeedAdd = speedAdd; DamageAdd = damageAdd;
            CountAdd = countAdd; ScoreMul = scoreMul;
        }
    }

    public static readonly Def[] All =
    {
        // 描述里的积分写「+30%」或「×1.5」两种写法，实现上都折算成 ScoreMul 连乘
        new Def(ZombieBuffId.Frenzy,    "狂暴", "僵尸移速 +15%　积分 +30%",  0f,    0.15f, 0f,    0, 1.30f),
        new Def(ZombieBuffId.ThickHide, "铁骨", "僵尸血量 +25%　积分 ×1.5",  0.25f, 0f,    0f,    0, 1.50f),
        new Def(ZombieBuffId.Horde,     "尸潮", "每层多刷 3 只　积分 ×1.35", 0f,    0f,    0f,    3, 1.35f),
        new Def(ZombieBuffId.Bloodlust, "嗜血", "僵尸伤害 +25%　积分 +25%",  0f,    0f,    0.25f, 0, 1.25f),
    };

    static readonly HashSet<ZombieBuffId> Picked = new HashSet<ZombieBuffId>();
    static float _hpMul = 1f, _speedMul = 1f, _damageMul = 1f, _scoreMul = 1f;
    static int _countAdd;

    public static float HpMul { get { return _hpMul; } }
    public static float SpeedMul { get { return _speedMul; } }
    public static float DamageMul { get { return _damageMul; } }
    public static float ScoreMul { get { return _scoreMul; } }
    public static int CountAdd { get { return _countAdd; } }
    public static int PickedCount { get { return Picked.Count; } }

    public static void Reset()
    {
        Picked.Clear();
        _hpMul = 1f;
        _speedMul = 1f;
        _damageMul = 1f;
        _scoreMul = 1f;
        _countAdd = 0;
    }

    public static Def Find(ZombieBuffId id)
    {
        for (int i = 0; i < All.Length; i++)
            if (All[i].Id == id) return All[i];
        return null;
    }

    public static void Add(ZombieBuffId id)
    {
        if (!Picked.Add(id)) return;          // 一局内同一种强化只生效一次
        var d = Find(id);
        if (d == null) return;
        _hpMul += d.HpAdd;
        _speedMul += d.SpeedAdd;
        _damageMul += d.DamageAdd;
        _countAdd += d.CountAdd;
        _scoreMul *= d.ScoreMul;
    }

    /// <summary>抽一张本局还没选过的强化牌；抽空返回 null（此时营地出 3 张普通词条）。</summary>
    public static Def Roll()
    {
        var avail = new List<Def>();
        for (int i = 0; i < All.Length; i++)
            if (!Picked.Contains(All[i].Id)) avail.Add(All[i]);
        if (avail.Count == 0) return null;
        return avail[Random.Range(0, avail.Count)];
    }
}
