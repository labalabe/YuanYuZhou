using UnityEditor;
using UnityEngine;

/// <summary>
/// Batch-mode entry point: configure PICO, switch to Android, build APK.
/// Used by: Unity.exe -batchMode -executeMethod ZombieBuildRunner.BuildAll
/// The real project lives at a path with non-ASCII characters, which Unity's
/// Android toolchain rejects, so the build runs from an ASCII copy.
/// </summary>
public static class ZombieBuildRunner
{
    public static void BuildAll()
    {
        try
        {
            BallShooterBuilder.ConfigurePico();

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Debug.Log("[ZombieBuildRunner] switching active target to Android...");
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                Debug.Log("[ZombieBuildRunner] active target now = " + EditorUserBuildSettings.activeBuildTarget);
            }

            string result = BallShooterBuilder.BuildAndroid();
            Debug.Log("[ZombieBuildRunner] RESULT=" + result);
            EditorApplication.Exit(result == "Succeeded" ? 0 : 1);
        }
        catch (System.Exception e)
        {
            Debug.LogError("[ZombieBuildRunner] EXCEPTION: " + e);
            EditorApplication.Exit(2);
        }
    }
}
