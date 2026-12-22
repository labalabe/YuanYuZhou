package com.picodev.zombie.run;

import jakarta.validation.constraints.Max;
import jakarta.validation.constraints.Min;
import jakarta.validation.constraints.NotNull;

import java.util.List;

public final class RunDtos {

    private RunDtos() {
    }

    /** 单层配置，客户端据此刷怪。数值由服务端决定，客户端不可篡改难度。 */
    public record LayerConfig(int layer, int zombieCount, double speed, int zombieHp, int bossHp) {
    }

    public record StartResp(long runId, long seed, List<LayerConfig> layers) {
    }

    public record FinishReq(
            @NotNull(message = "runId 不能为空") Long runId,
            @Min(value = 1, message = "depth 至少为 1")
            @Max(value = 5, message = "depth 最多为 5")
            int depth,
            @Min(value = 0, message = "kills 不能为负") int kills,
            @Min(value = 0, message = "durationS 不能为负") int durationS,
            @Min(value = 0, message = "remainingHp 不能为负") int remainingHp,
            @Min(value = 0, message = "score 不能为负") int score,
            boolean hidden,
            boolean bossCleared,
            List<String> perkIds,
            String weaponPath
    ) {
    }

    /** score 采信客户端上报的游戏内结算分（经合理性校验）；rank=0 表示未上榜，totalPlayers 为已上榜人数 */
    public record FinishResp(int score, int bestScore, int totalRuns, List<String> newUnlocks,
                             int rank, int totalPlayers) {
    }
}
