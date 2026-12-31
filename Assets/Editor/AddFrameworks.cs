#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

// Adds Apple's ARKit and motion libraries to the Xcode project, because PhoneSensors.mm uses them.
public static class AddFrameworks
{
    [PostProcessBuild]
    public static void After(BuildTarget target, string folder)
    {
        if (target != BuildTarget.iOS) return;
        string path = PBXProject.GetPBXProjectPath(folder);
        var project = new PBXProject();
        project.ReadFromFile(path);
        string framework = project.GetUnityFrameworkTargetGuid();
        project.AddFrameworkToProject(framework, "ARKit.framework", false);
        project.AddFrameworkToProject(framework, "CoreMotion.framework", false);
        project.WriteToFile(path);

        string infoPath = Path.Combine(folder, "Info.plist");
        var info = new PlistDocument();
        info.ReadFromFile(infoPath);
        info.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
        // CHANGED: new. iOS asks you once before an app may talk to your Mac.
        info.root.SetString("NSLocalNetworkUsageDescription", "Used to reach your Mac, where the agents think.");
        info.WriteToFile(infoPath);
    }
}
#endif
