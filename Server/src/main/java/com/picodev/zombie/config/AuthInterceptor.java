package com.picodev.zombie.config;

import com.picodev.zombie.common.ApiException;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.HttpServletResponse;
import org.springframework.stereotype.Component;
import org.springframework.web.servlet.HandlerInterceptor;

/**
 * 从 Authorization: Bearer xxx 解析 playerId，写入 request attribute。
 * 后续 Controller 用 @RequestAttribute("playerId") 直接取，无需重复解析。
 */
@Component
public class AuthInterceptor implements HandlerInterceptor {

    public static final String ATTR_PLAYER_ID = "playerId";

    private final JwtService jwtService;

    public AuthInterceptor(JwtService jwtService) {
        this.jwtService = jwtService;
    }

    @Override
    public boolean preHandle(HttpServletRequest request, HttpServletResponse response, Object handler) {
        if ("OPTIONS".equalsIgnoreCase(request.getMethod())) {
            return true;
        }
        String header = request.getHeader("Authorization");
        if (header == null || !header.startsWith("Bearer ")) {
            throw ApiException.unauthorized("缺少登录凭证");
        }
        long playerId = jwtService.parsePlayerId(header.substring(7).trim());
        request.setAttribute(ATTR_PLAYER_ID, playerId);
        return true;
    }
}
