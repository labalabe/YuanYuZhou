package com.picodev.zombie.run;

import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.picodev.zombie.common.ApiException;
import com.picodev.zombie.run.RunDtos.FinishReq;
import com.picodev.zombie.run.RunDtos.FinishResp;
import com.picodev.zombie.run.RunDtos.LayerConfig;
import com.picodev.zombie.run.RunDtos.StartResp;
import com.picodev.zombie.run.RunDao.RunRow;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.List;

@Service
public class RunService {

    /** 难度曲线。放在服务端，客户端只能照单执行。与客户端 Layers 五层数值保持一致。 */
    private static final List<LayerConfig> LAYERS = List.of(
            new LayerConfig(1, 12, 0.55, 60, 0),
            new LayerConfig(2, 16, 0.75, 90, 0),
            new LayerConfig(3, 18, 0.85, 120, 0),
            new LayerConfig(4, 16, 0.95, 170, 0),
            new LayerConfig(5, 8, 1.05, 240, 0)
    );

    private static final int TIME_BUDGET_SECONDS = 600;

    private final RunDao runDao;
    private final ObjectMapper objectMapper;
    private final SecureRandom random = new SecureRandom();

    public RunService(RunDao runDao, ObjectMapper objectMapper) {
        this.runDao = runDao;
        this.objectMapper = objectMapper;
    }

    @Transactional
    public StartResp start(long playerId) {
        // seed 落库为 BIGINT UNSIGNED，必须保证非负；& Long.MAX_VALUE 保留 63 位随机性
        long seed = random.nextLong() & Long.MAX_VALUE;
        long runId = runDao.insertStart(playerId, seed);
        return new StartResp(runId, seed, LAYERS);
    }

    @Transactional
    public FinishResp finish(long playerId, FinishReq req) {
        RunRow run = runDao.findById(req.runId())
                .orElseThrow(() -> ApiException.notFound("对局不存在"));

        if (run.playerId() != playerId) {
            throw ApiException.forbidden("无权结算他人对局");
        }
        if (run.isFinished()) {
            throw ApiException.conflict("该局已结算");
        }
        if (req.kills() > req.durationS() * 5 + 20) {
            throw ApiException.badRequest("数据异常：击杀数与时长不匹配");
        }

        int score = resolveScore(req);

        runDao.finish(req.runId(), req.depth(), req.kills(), req.durationS(), score,
                req.hidden(), req.bossCleared());
        runDao.insertBuild(req.runId(),
                writePerks(req.perkIds()),
                req.weaponPath() == null ? "both" : req.weaponPath());

        int totalKills = runDao.totalKills(playerId);
        List<String> newUnlocks = evaluateUnlocks(playerId, totalKills, req.depth());

        Integer rank = runDao.playerRank(playerId);
        return new FinishResp(score, runDao.bestScore(playerId), runDao.totalRuns(playerId), newUnlocks,
                rank == null ? 0 : rank, runDao.totalPlayers());
    }

    /**
     * 分数以客户端上报的游戏内结算分为准，保证网页显示与游戏结算一致。
     * 仅做宽松的合理性校验：上报分须在服务端公式的合理倍数区间内，
     * 越界（伪造或旧客户端未上报）时回退到服务端公式，避免刷榜。
     */
    int resolveScore(FinishReq req) {
        int reported = req.score();
        int baseline = computeScore(req.kills(), req.depth(), req.durationS(), req.remainingHp());
        int upper = Math.max(baseline, 1) * 10 + 100000;
        if (reported >= 0 && reported <= upper) {
            return reported;
        }
        return baseline;
    }

    /** 服务端兜底公式：客户端未上报分数时的回退值。 */
    int computeScore(int kills, int depth, int durationS, int remainingHp) {
        int timeBonus = Math.max(0, (TIME_BUDGET_SECONDS - durationS) * 2);
        return kills * 100 + depth * 500 + remainingHp * 10 + timeBonus;
    }

    private List<String> evaluateUnlocks(long playerId, int totalKills, int depth) {
        List<String> owned = runDao.unlockedKeys(playerId);
        List<String> candidates = new ArrayList<>();
        if (totalKills >= 60) {
            candidates.add("chain");
        }
        if (totalKills >= 150) {
            candidates.add("crit");
        }
        if (totalKills >= 300) {
            candidates.add("lifesteal");
        }
        if (depth >= 4) {
            candidates.add("iron_skin");
        }
        List<String> fresh = candidates.stream()
                .filter(k -> !owned.contains(k))
                .toList();
        fresh.forEach(k -> runDao.addUnlock(playerId, k));
        return fresh;
    }

    private String writePerks(List<String> perkIds) {
        try {
            return objectMapper.writeValueAsString(perkIds == null ? List.of() : perkIds);
        } catch (JsonProcessingException e) {
            throw ApiException.badRequest("词条数据格式错误");
        }
    }
}
