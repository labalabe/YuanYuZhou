package com.picodev.zombie.run;

import com.picodev.zombie.config.AuthInterceptor;
import com.picodev.zombie.run.RunDtos.FinishReq;
import com.picodev.zombie.run.RunDtos.FinishResp;
import com.picodev.zombie.run.RunDtos.StartResp;
import jakarta.validation.Valid;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.RequestAttribute;
import org.springframework.web.bind.annotation.RequestBody;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

@RestController
@RequestMapping("/api/runs")
public class RunController {

    private final RunService runService;

    public RunController(RunService runService) {
        this.runService = runService;
    }

    @PostMapping("/start")
    public StartResp start(@RequestAttribute(AuthInterceptor.ATTR_PLAYER_ID) long playerId) {
        return runService.start(playerId);
    }

    @PostMapping("/finish")
    public FinishResp finish(@RequestAttribute(AuthInterceptor.ATTR_PLAYER_ID) long playerId,
                             @Valid @RequestBody FinishReq req) {
        return runService.finish(playerId, req);
    }
}
