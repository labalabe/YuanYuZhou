package com.picodev.zombie.run;

import com.picodev.zombie.rank.RankDtos.LeaderboardEntry;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.jdbc.support.GeneratedKeyHolder;
import org.springframework.jdbc.support.KeyHolder;
import org.springframework.stereotype.Repository;

import java.sql.PreparedStatement;
import java.sql.Statement;
import java.sql.Timestamp;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.Optional;

@Repository
public class RunDao {

    public record RunRow(long id, long playerId, long seed, int depth, int kills,
                         int durationS, int score, Timestamp finishedAt) {
        public boolean isFinished() {
            return finishedAt != null;
        }
    }

    private record BoardRow(long playerId, String username, int bestScore,
                            int totalRuns, int maxDepth, String lastPlayed) {
    }

    private final JdbcTemplate jdbc;

    public RunDao(JdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    public long insertStart(long playerId, long seed) {
        KeyHolder keyHolder = new GeneratedKeyHolder();
        jdbc.update(conn -> {
            PreparedStatement ps = conn.prepareStatement(
                    "INSERT INTO runs (player_id, seed, depth, finished_at) VALUES (?, ?, 0, NULL)",
                    Statement.RETURN_GENERATED_KEYS);
            ps.setLong(1, playerId);
            ps.setLong(2, seed);
            return ps;
        }, keyHolder);
        Number key = keyHolder.getKey();
        if (key == null) {
            throw new IllegalStateException("创建对局失败");
        }
        return key.longValue();
    }

    public Optional<RunRow> findById(long runId) {
        List<RunRow> rows = jdbc.query(
                "SELECT id, player_id, seed, depth, kills, duration_s, score, finished_at FROM runs WHERE id = ?",
                (rs, i) -> new RunRow(
                        rs.getLong("id"),
                        rs.getLong("player_id"),
                        rs.getLong("seed"),
                        rs.getInt("depth"),
                        rs.getInt("kills"),
                        rs.getInt("duration_s"),
                        rs.getInt("score"),
                        rs.getTimestamp("finished_at")),
                runId);
        return rows.stream().findFirst();
    }

    public void finish(long runId, int depth, int kills, int durationS, int score) {
        jdbc.update("""
                UPDATE runs
                   SET depth = ?, kills = ?, duration_s = ?, score = ?, finished_at = NOW()
                 WHERE id = ? AND finished_at IS NULL
                """, depth, kills, durationS, score, runId);
    }

    public void insertBuild(long runId, String perkJson, String weaponPath) {
        jdbc.update("""
                INSERT INTO run_builds (run_id, perk_ids, weapon_path)
                VALUES (?, CAST(? AS JSON), ?)
                ON DUPLICATE KEY UPDATE perk_ids = VALUES(perk_ids), weapon_path = VALUES(weapon_path)
                """, runId, perkJson, weaponPath);
    }

    /** 已完成局的累计击杀，用于局外解锁判定 */
    public int totalKills(long playerId) {
        Integer v = jdbc.queryForObject("""
                SELECT COALESCE(SUM(kills), 0) FROM runs
                 WHERE player_id = ? AND finished_at IS NOT NULL
                """, Integer.class, playerId);
        return v == null ? 0 : v;
    }

    public int bestScore(long playerId) {
        Integer v = jdbc.queryForObject("""
                SELECT COALESCE(MAX(score), 0) FROM runs
                 WHERE player_id = ? AND finished_at IS NOT NULL
                """, Integer.class, playerId);
        return v == null ? 0 : v;
    }

    public int totalRuns(long playerId) {
        Integer v = jdbc.queryForObject("""
                SELECT COUNT(*) FROM runs
                 WHERE player_id = ? AND finished_at IS NOT NULL
                """, Integer.class, playerId);
        return v == null ? 0 : v;
    }

    public List<String> unlockedKeys(long playerId) {
        return jdbc.queryForList(
                "SELECT unlock_key FROM unlocks WHERE player_id = ?", String.class, playerId);
    }

    public void addUnlock(long playerId, String key) {
        jdbc.update("INSERT IGNORE INTO unlocks (player_id, unlock_key) VALUES (?, ?)", playerId, key);
    }

    public List<Map<String, Object>> recentRuns(long playerId, int limit) {
        return jdbc.queryForList("""
                SELECT id, depth, kills, duration_s, score, finished_at
                  FROM runs
                 WHERE player_id = ? AND finished_at IS NOT NULL
                 ORDER BY finished_at DESC
                 LIMIT ?
                """, playerId, limit);
    }

    /**
     * 排行榜。显式 ORDER BY：视图里的 ORDER BY 在外层查询中不保证生效。
     * rank 按 bestScore 降序、并列时先达成者在前。
     */
    public List<LeaderboardEntry> leaderboard(int top) {
        List<BoardRow> rows = jdbc.query("""
                SELECT player_id, username, best_score, total_runs, max_depth,
                       DATE_FORMAT(last_played, '%Y-%m-%d %H:%i:%s') AS last_played
                  FROM v_leaderboard
                 ORDER BY best_score DESC, last_played ASC, player_id ASC
                 LIMIT ?
                """,
                (rs, i) -> new BoardRow(
                        rs.getLong("player_id"),
                        rs.getString("username"),
                        rs.getInt("best_score"),
                        rs.getInt("total_runs"),
                        rs.getInt("max_depth"),
                        rs.getString("last_played")),
                top);
        List<LeaderboardEntry> out = new ArrayList<>(rows.size());
        for (int i = 0; i < rows.size(); i++) {
            BoardRow r = rows.get(i);
            out.add(new LeaderboardEntry(i + 1, r.playerId(), r.username(), r.bestScore(),
                    r.totalRuns(), r.maxDepth(), r.lastPlayed()));
        }
        return out;
    }

    /** 我的名次（1 开始）。没有已完成对局时返回 null。 */
    public Integer playerRank(long playerId) {
        Integer best = jdbc.queryForObject("""
                SELECT COALESCE(MAX(score), 0) FROM runs
                 WHERE player_id = ? AND finished_at IS NOT NULL
                """, Integer.class, playerId);
        if (best == null || best <= 0) {
            return null;
        }
        Integer rank = jdbc.queryForObject("""
                SELECT COUNT(*) + 1 FROM (
                    SELECT player_id, MAX(score) AS best
                      FROM runs
                     WHERE finished_at IS NOT NULL
                     GROUP BY player_id
                ) t WHERE t.best > ?
                """, Integer.class, best);
        return rank == null ? 1 : rank;
    }

    /** 已上榜（至少完成过一局）的玩家数 */
    public int totalPlayers() {
        Integer v = jdbc.queryForObject(
                "SELECT COUNT(DISTINCT player_id) FROM runs WHERE finished_at IS NOT NULL",
                Integer.class);
        return v == null ? 0 : v;
    }
}
