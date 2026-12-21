package com.picodev.zombie.rank;

import java.util.List;

/**
 * 排行榜相关 DTO。字段统一 camelCase，Unity 客户端用 JsonUtility 直接反序列化。
 */
public final class RankDtos {

    private RankDtos() {
    }

    /** 排行榜条目：rank 从 1 开始，按 bestScore 降序 */
    public record LeaderboardEntry(
            int rank,
            long playerId,
            String username,
            int bestScore,
            int totalRuns,
            int maxDepth,
            int hiddenRuns,
            int bossClears,
            String lastPlayed
    ) {
    }

    /** 我的排名：rank=0 表示还没有已完成的对局（未上榜） */
    public record MyRank(int rank, int bestScore, int totalPlayers) {
    }

    /** 按玩家名查到的排名卡片（公开查询，字段与排行榜条目一致但不含内部 playerId） */
    public record PlayerCard(
            int rank,
            String username,
            int bestScore,
            int totalRuns,
            int maxDepth,
            int hiddenRuns,
            int bossClears,
            String lastPlayed
    ) {
    }

    /** 某个结束层数的对局数 */
    public record DepthCount(int depth, int runs) {
    }

    /** 某种武器流派的完成局数（both / sword / rifle） */
    public record WeaponCount(String path, int runs) {
    }

    /** 最近完成的对局 */
    public record RecentRun(
            long id,
            String username,
            int score,
            int depth,
            int kills,
            int durationS,
            boolean hidden,
            boolean bossCleared,
            String finishedAt
    ) {
    }

    /** 网页看板概览：汇总指标 + 层数/流派分布 + 最近对局 */
    public record Overview(
            int players,
            int totalRuns,
            int totalKills,
            int topScore,
            int avgScore,
            int avgDurationS,
            int hiddenRuns,
            int bossClears,
            List<DepthCount> depthCounts,
            List<WeaponCount> weaponCounts,
            List<RecentRun> recentRuns
    ) {
    }
}
