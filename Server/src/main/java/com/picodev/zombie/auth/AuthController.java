package com.picodev.zombie.auth;

import com.picodev.zombie.auth.AuthDtos.AuthResp;
import com.picodev.zombie.auth.AuthDtos.DeviceLoginReq;
import com.picodev.zombie.auth.AuthDtos.LoginReq;
import com.picodev.zombie.auth.AuthDtos.PairBindReq;
import com.picodev.zombie.auth.AuthDtos.PairPollResp;
import com.picodev.zombie.auth.AuthDtos.PairStartResp;
import com.picodev.zombie.auth.AuthDtos.RegisterReq;
import com.picodev.zombie.config.AuthInterceptor;
import jakarta.validation.Valid;
import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.PostMapping;
import org.springframework.web.bind.annotation.RequestAttribute;
import org.springframework.web.bind.annotation.RequestBody;
import org.springframework.web.bind.annotation.RequestParam;
import org.springframework.web.bind.annotation.RestController;

@RestController
public class AuthController {

    private final AuthService authService;

    public AuthController(AuthService authService) {
        this.authService = authService;
    }

    @PostMapping("/api/auth/register")
    public AuthResp register(@Valid @RequestBody RegisterReq req) {
        return authService.register(req);
    }

    @PostMapping("/api/auth/login")
    public AuthResp login(@Valid @RequestBody LoginReq req) {
        return authService.login(req);
    }

    /** 头显：设备免密登录（首次自动建号，之后固定返回同一账号） */
    @PostMapping("/api/auth/device-login")
    public AuthResp deviceLogin(@Valid @RequestBody DeviceLoginReq req) {
        return authService.deviceLogin(req);
    }

    /** 头显：申请配对码 */
    @PostMapping("/api/auth/pair/request")
    public PairStartResp requestPair() {
        return authService.requestPair();
    }

    /** 头显：轮询配对状态 */
    @GetMapping("/api/auth/pair/poll")
    public PairPollResp pollPair(@RequestParam String code, @RequestParam String deviceToken) {
        return authService.pollPair(code, deviceToken);
    }

    /** 网页端：已登录用户输码绑定头显 */
    @PostMapping("/api/pair/bind")
    public void bindPair(@Valid @RequestBody PairBindReq req,
                         @RequestAttribute(AuthInterceptor.ATTR_PLAYER_ID) long playerId) {
        authService.bindPair(req.code(), playerId);
    }
}
