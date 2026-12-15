package com.picodev.zombie.auth;

import jakarta.validation.constraints.NotBlank;
import jakarta.validation.constraints.Pattern;
import jakarta.validation.constraints.Size;

public final class AuthDtos {

    private AuthDtos() {
    }

    public record RegisterReq(
            @NotBlank(message = "用户名不能为空")
            @Pattern(regexp = "^[A-Za-z0-9_]{3,20}$", message = "用户名需为 3-20 位字母数字下划线")
            String username,

            @NotBlank(message = "密码不能为空")
            @Size(min = 6, max = 64, message = "密码长度需在 6-64 位之间")
            String password
    ) {
    }

    public record LoginReq(
            @NotBlank(message = "用户名不能为空") String username,
            @NotBlank(message = "密码不能为空") String password
    ) {
    }

    public record AuthResp(String token, long playerId, String username) {
    }

    /** 头显设备登录：只传设备唯一标识，首次自动建号 */
    public record DeviceLoginReq(
            @NotBlank(message = "deviceId 不能为空")
            @Size(min = 8, max = 64, message = "deviceId 长度需在 8-64 位之间")
            String deviceId
    ) {
    }

    /** 头显请求配对码时返回，deviceToken 由头显本地保存，用于后续轮询 */
    public record PairStartResp(String code, String deviceToken, int expiresInSeconds) {
    }

    /** 网页端输码绑定 */
    public record PairBindReq(
            @NotBlank(message = "配对码不能为空")
            @Pattern(regexp = "^\\d{6}$", message = "配对码为 6 位数字")
            String code
    ) {
    }

    /** 头显轮询结果。paired=false 时其余字段为 null */
    public record PairPollResp(boolean paired, String token, Long playerId, String username) {
    }
}
