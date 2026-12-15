package com.picodev.zombie.rank;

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
            String lastPlayed
    ) {
    }

    /** 我的排名：rank=0 表示还没有已完成的对局（未上榜） */
    public record MyRank(int rank, int bestScore, int totalPlayers) {
    }
}
