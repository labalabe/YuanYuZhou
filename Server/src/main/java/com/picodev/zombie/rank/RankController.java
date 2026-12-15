package com.picodev.zombie.rank;

import com.picodev.zombie.config.AuthInterceptor;
import com.picodev.zombie.rank.RankDtos.LeaderboardEntry;
import com.picodev.zombie.rank.RankDtos.MyRank;
import com.picodev.zombie.run.RunDao;
import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.RequestAttribute;
import org.springframework.web.bind.annotation.RequestParam;
import org.springframework.web.bind.annotation.RestController;

import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

@RestController
public class RankController {

    private final RunDao runDao;

    public RankController(RunDao runDao) {
        this.runDao = runDao;
    }

    /** 公开接口，无需登录。返回带 rank 的排行榜（按 bestScore 降序） */
    @GetMapping("/api/leaderboard")
    public List<LeaderboardEntry> leaderboard(@RequestParam(defaultValue = "20") int top) {
        int limit = Math.max(1, Math.min(100, top));
        return runDao.leaderboard(limit);
    }

    /** 我的排名（需登录）：rank=0 表示未上榜 */
    @GetMapping("/api/leaderboard/me")
    public MyRank myRank(@RequestAttribute(AuthInterceptor.ATTR_PLAYER_ID) long playerId) {
        Integer rank = runDao.playerRank(playerId);
        return new MyRank(rank == null ? 0 : rank, runDao.bestScore(playerId), runDao.totalPlayers());
    }

    @GetMapping("/api/player/me/stats")
    public Map<String, Object> myStats(@RequestAttribute(AuthInterceptor.ATTR_PLAYER_ID) long playerId) {
        Integer rank = runDao.playerRank(playerId);
        Map<String, Object> body = new LinkedHashMap<>();
        body.put("bestScore", runDao.bestScore(playerId));
        body.put("totalRuns", runDao.totalRuns(playerId));
        body.put("totalKills", runDao.totalKills(playerId));
        body.put("rank", rank == null ? 0 : rank);
        body.put("totalPlayers", runDao.totalPlayers());
        body.put("unlocks", runDao.unlockedKeys(playerId));
        body.put("recentRuns", runDao.recentRuns(playerId, 20));
        return body;
    }
}
