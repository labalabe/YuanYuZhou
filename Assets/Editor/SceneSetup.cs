using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 一键把主场景配置成可调试状态：放入 GameManager，并标脏保存。
/// 世界本身由 ZombieGameManager 在运行时生成（ForestBuilder / ShooterRig / 敌人池），
/// 所以场景里只需要一个挂载点，播放时 Hierarchy 里就能看到全部运行时对象。
/// </summary>
public static class SceneSetup
{
    const string ScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Tools/ZombieForest/① 设置主场景", false, 1)]
    public static void Setup()
    {
        if (!EditorUtility.DisplayDialog(
                "设置主场景",
                "将打开 " + ScenePath + " 并在其中放置 GameManager。\n\n当前未保存的场景改动会丢失，请先保存。",
                "继续", "取消"))
            return;

        if (System.IO.File.Exists(ScenePath))
            EditorSceneManager.OpenScene(ScenePath);
        else
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 清掉重复的 Manager（包括之前手动加的）
        foreach (var old in Object.FindObjectsOfType<ZombieGameManager>())
            Object.DestroyImmediate(old.gameObject);

        var go = new GameObject("GameManager");
        var gm = go.AddComponent<ZombieGameManager>();
        gm.baseMaxHealth = 100f;
        gm.nextFloorDelay = 2.2f;

        EnsureFolder("Assets/Scenes");
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);

        // 确保打包会用这个场景
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        Selection.activeGameObject = go;
        Debug.Log("[SceneSetup] 主场景已就绪：" + ScenePath + "（已在 Build Settings 中启用）");
    }

    [MenuItem("Tools/ZombieForest/② 打开主场景", false, 2)]
    public static void OpenMainScene()
    {
        if (!System.IO.File.Exists(ScenePath))
        {
            EditorUtility.DisplayDialog("提示", "还没有主场景，请先执行「① 设置主场景」。", "好");
            return;
        }
        EditorSceneManager.OpenScene(ScenePath);
    }

    /// <summary>
    /// 在编辑模式下生成一份森林，方便看地形起伏、树的位置和出生点。
    /// 生成物不保存进场景——运行时 GameManager 会重新生成一份。
    /// </summary>
    [MenuItem("Tools/ZombieForest/③ 生成森林预览（不保存）", false, 3)]
    public static void PreviewForest()
    {
        ClearPreviewObjects();
        ForestBuilder.Build();

        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.pivot = new Vector3(0f, 2f, 0f);
            SceneView.lastActiveSceneView.size = 22f;
            SceneView.lastActiveSceneView.Repaint();
        }
        SceneView.RepaintAll();
        Debug.Log("[SceneSetup] 森林预览已生成。注意：不要保存场景，否则地形会被写进场景文件。\n" +
                  "看够了执行「④ 清理预览」。");
    }

    [MenuItem("Tools/ZombieForest/④ 清理预览", false, 4)]
    public static void ClearPreview()
    {
        int n = ClearPreviewObjects();
        SceneView.RepaintAll();
        Debug.Log("[SceneSetup] 已清理 " + n + " 个预览对象。");
    }

    static int ClearPreviewObjects()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        int n = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "GameManager") continue;
            Object.DestroyImmediate(root);
            n++;
        }
        return n;
    }

    static void EnsureFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
        {
            var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            var leaf = System.IO.Path.GetFileName(path);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
