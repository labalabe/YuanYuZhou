using UnityEngine;

/// <summary>
/// 运行时小工具。主要解决一件事：编辑模式（预览工具）下 Unity 不允许 Destroy，
/// 必须用 DestroyImmediate，否则每个构建方法都会刷一屏错误。
/// </summary>
public static class RuntimeUtil
{
    public static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Object.Destroy(o);
        else Object.DestroyImmediate(o);
    }
}
