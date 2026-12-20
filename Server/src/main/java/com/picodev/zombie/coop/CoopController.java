package com.picodev.zombie.coop;

import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

import java.util.List;
import java.util.Map;

/** 供网页/客户端查看当前可加入的合作房间。 */
@RestController
@RequestMapping("/api/rooms")
public class CoopController {

    private final CoopWsHandler handler;

    public CoopController(CoopWsHandler handler) {
        this.handler = handler;
    }

    @GetMapping
    public List<Map<String, Object>> list() {
        return handler.roomList();
    }
}
