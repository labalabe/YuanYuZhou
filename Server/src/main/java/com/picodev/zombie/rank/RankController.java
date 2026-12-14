package com.picodev.zombie.rank;

import com.picodev.zombie.config.AuthInterceptor;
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

    /** 公开接口，无需登录 */
    @GetMapping("/api/leaderboard")
    public List<Map<String, Object>> leaderboard(@RequestParam(defaultValue = "20") int top) {
        int limit = Math.max(1, Math.min(100, top));
        return runDao.leaderboard(limit);
    }

    @GetMapping("/api/player/me/stats")
    public Map<String, Object> myStats(@RequestAttribute(AuthInterceptor.ATTR_PLAYER_ID) long playerId) {
        Map<String, Object> body = new LinkedHashMap<>();
        body.put("bestScore", runDao.bestScore(playerId));
        body.put("totalRuns", runDao.totalRuns(playerId));
        body.put("totalKills", runDao.totalKills(playerId));
        body.put("unlocks", runDao.unlockedKeys(playerId));
        body.put("recentRuns", runDao.recentRuns(playerId, 20));
        return body;
    }
}
