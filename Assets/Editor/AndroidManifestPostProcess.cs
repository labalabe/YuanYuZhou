using System.IO;
using UnityEditor.Android;

/// <summary>
/// 构建后处理：给 AndroidManifest 加上 android:usesCleartextTraffic="true"。
/// Android 9+（targetSdk 28+）默认禁止明文 HTTP，而游戏后端是局域网 http://...:8080，
/// 不加这一项 UnityWebRequest 会被系统直接拒绝（Cleartext HTTP traffic not permitted）。
/// 只改构建产物（Library/Bee 下的 Gradle manifest），不影响仓库里的其他配置。
/// </summary>
public class AndroidManifestPostProcess : IPostGenerateGradleAndroidProject
{
    public int callbackOrder { get { return 1; } }

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        // path = <Gradle>/launcher；主配置与库模块的 manifest 都要补
        string launcherManifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        string libManifest = Path.Combine(Path.GetDirectoryName(path), "unityLibrary", "src", "main", "AndroidManifest.xml");
        Patch(launcherManifest);
        Patch(libManifest);
    }

    static void Patch(string file)
    {
        if (!File.Exists(file)) return;
        string text = File.ReadAllText(file);
        if (text.Contains("usesCleartextTraffic")) return;
        if (text.Contains("<application "))
            text = text.Replace("<application ", "<application android:usesCleartextTraffic=\"true\" ");
        else
            text = text.Replace("<application>", "<application android:usesCleartextTraffic=\"true\">");
        File.WriteAllText(file, text);
    }
}
