package com.picodev.zombie.coop;

import org.springframework.context.annotation.Configuration;
import org.springframework.web.socket.config.annotation.EnableWebSocket;
import org.springframework.web.socket.config.annotation.WebSocketConfigurer;
import org.springframework.web.socket.config.annotation.WebSocketHandlerRegistry;

/** 把合作房间中继挂到 /ws/coop?token=<JWT>。 */
@Configuration
@EnableWebSocket
public class CoopConfig implements WebSocketConfigurer {

    private final CoopWsHandler handler;

    public CoopConfig(CoopWsHandler handler) {
        this.handler = handler;
    }

    @Override
    public void registerWebSocketHandlers(WebSocketHandlerRegistry registry) {
        registry.addHandler(handler, "/ws/coop")
                .setAllowedOriginPatterns("*");
    }
}
