using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 预览工具（UiPreview / WeaponPreview / ForestPreview / 各种 ModelPreview）都靠
/// NewScene(EmptyScene) 造临时场景，跑完会把编辑器当前场景留成一个未保存的
/// "Untitled"，里面还挂着 3 把预览武器 / 森林 / 僵尸。
/// 这时按 Play，ZombieGameManager 的 [RuntimeInitializeOnLoadMethod] 又会自启动
/// 生成一整套 rig + 森林，两套东西叠在一起，看起来就是"进游戏一堆零件"。
///
/// 这里在进入 Play 前把场景切回唯一的正式场景（SampleScene，本身是空的，
/// 所有内容都是运行时生成的），彻底消除预览工具的副作用。
/// </summary>
[InitializeOnLoad]
public static class PreviewSceneGuard
{
    public const string GameScene = "Assets/Scenes/SampleScene.unity";

    static PreviewSceneGuard()
    {
        EditorApplication.playModeStateChanged -= OnPlayMode;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    static void OnPlayMode(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingEditMode) return;
        var s = EditorSceneManager.GetActiveScene();
        if (!string.IsNullOrEmpty(s.path) && s.path == GameScene) return;

        Debug.Log("[PreviewSceneGuard] 检测到预览残留场景（" +
                  (string.IsNullOrEmpty(s.path) ? "Untitled" : s.path) +
                  "），进 Play 前切回 " + GameScene);
        EditorSceneManager.OpenScene(GameScene);
    }

    /// <summary>预览工具渲染完也可以主动调一次，立即恢复编辑器场景。</summary>
    [MenuItem("Tools/ZombieForest/⑬ 恢复游戏场景")]
    public static void Restore()
    {
        var s = EditorSceneManager.GetActiveScene();
        if (!string.IsNullOrEmpty(s.path) && s.path == GameScene)
        {
            Debug.Log("[PreviewSceneGuard] 已经是游戏场景");
            return;
        }
        EditorSceneManager.OpenScene(GameScene);
        Debug.Log("[PreviewSceneGuard] 已恢复 " + GameScene);
    }
}
