using UnityEngine;

/// <summary>
/// 中文字体入口。TextMesh 默认用的 Arial 不含中文字形，写中文会变成方块，
/// 所以卡面/HUD 统一走这里取字体。
///
/// 字体文件放在 Resources/Fonts/SimHei.ttf（黑体，笔画粗、VR 近距离易读）。
/// 找不到时返回 null，调用方保持默认字体——最坏情况是显示英文，不会白屏或报错。
/// </summary>
public static class GameFont
{
    static Font _cjk;
    static bool _warned;

    public static Font CJK
    {
        get
        {
            // 引用失效时重试加载（编辑器里静态缓存在重启 Play 后可能已经失效）
            if (_cjk == null)
            {
                _cjk = Resources.Load<Font>("Fonts/SimHei");
                if (_cjk == null && !_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[GameFont] 未找到 Resources/Fonts/SimHei.ttf，中文将无法显示。");
                }
            }
            return _cjk;
        }
    }

    /// <summary>
    /// 给 TextMesh 换上中文字体。动态字体的材质必须一起换，
    /// 否则字形生成了但渲染仍用旧字体材质，表现为空白。
    /// </summary>
    public static void Apply(TextMesh tm)
    {
        if (tm == null) return;
        var f = CJK;
        if (f == null) return;
        tm.font = f;
        var r = tm.GetComponent<MeshRenderer>();
        if (r != null) r.sharedMaterial = f.material;
    }
}
