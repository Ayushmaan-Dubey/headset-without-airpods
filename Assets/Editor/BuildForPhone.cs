using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Sets everything up and makes the Xcode project. build.sh runs this, so nothing has to be clicked in Unity.
// It can also be run by hand: Headset > Build for iPhone.
public static class BuildForPhone
{
    const string Model = "Assets/Room/MyRoom.obj";
    const string Texture = "Assets/Room/MyRoomTexture.jpg";
    const string RoomMaterial = "Assets/Room/MyRoomMaterial.mat";
    const string ScenePath = "Assets/Scenes/Headset.unity";
    const string Output = "Build/iPhone";

    [MenuItem("Headset/Build for iPhone")]
    public static void Go()
    {
        try
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
                throw new Exception("iOS Build Support isn't installed. Add it in Unity Hub > Installs > gear > Add modules.");
            SetUpGraphics();
            MakeScene();
            SetUpApp();
            Directory.CreateDirectory(Output);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Output,
                target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("The build failed with " + report.summary.totalErrors + " errors.");
            Debug.Log("HEADSET BUILD OK");
        }
        catch (Exception e)
        {
            Debug.LogError("HEADSET BUILD FAILED: " + e.Message + "\n" + e.StackTrace);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    // One simple, sharp look on every quality level.
    static void SetUpGraphics()
    {
        var look = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        if (look == null) throw new Exception("Assets/Settings/Mobile_RPAsset.asset is missing.");
        look.renderScale = 1f;       // full sharpness
        look.msaaSampleCount = 4;    // smooth edges, cheap on iPhones
        look.supportsHDR = false;
        look.supportsCameraDepthTexture = false;
        look.supportsCameraOpaqueTexture = false;
        EditorUtility.SetDirty(look);
        GraphicsSettings.defaultRenderPipeline = look;
        int now = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = look;
        }
        QualitySettings.SetQualityLevel(now, false);
        AssetDatabase.SaveAssets();
    }

    static void MakeScene()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        var picture = AssetImporter.GetAtPath(Texture) as TextureImporter;
        if (model == null || picture == null) throw new Exception("The room scan is missing from Assets/Room.");
        if (picture.maxTextureSize != 8192) { picture.maxTextureSize = 8192; picture.SaveAndReimport(); }

        var mat = AssetDatabase.LoadAssetAtPath<Material>(RoomMaterial);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(mat, RoomMaterial);
        }
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Texture));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Cull", 0f);   // show both sides, so there are no see-through walls
        EditorUtility.SetDirty(mat);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var room = (GameObject)PrefabUtility.InstantiatePrefab(model);
        room.name = "My Room";
        foreach (MeshRenderer r in room.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            // CHANGED: new. Makes the room solid, so the controller can't walk you through things.
            r.gameObject.AddComponent<MeshCollider>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
        }

        var head = new GameObject("Head").AddComponent<HeadsetRoom>();
        head.transform.position = new Vector3(0f, head.eyeHeight, 0f);
        head.window = MakeCamera("Window", head.transform);
        head.leftEye = MakeCamera("Left eye", head.transform);
        head.rightEye = MakeCamera("Right eye", head.transform);
        head.window.tag = "MainCamera";
        head.gameObject.AddComponent<AudioListener>();

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    static Camera MakeCamera(string name, Transform head)
    {
        var cam = new GameObject(name).AddComponent<Camera>();
        cam.transform.SetParent(head, false);
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 60f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.1f, 0.1f, 0.12f);
        cam.allowHDR = false;
        return cam;
    }

    static void SetUpApp()
    {
        PlayerSettings.companyName = "Ayush";
        PlayerSettings.productName = "Headset Room";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.ayushmaandubey.headsetroom");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft; // matches the maths in HeadMath.cs
        PlayerSettings.statusBarHidden = true;
        PlayerSettings.enableFrameTimingStats = true; // CHANGED: new, for the work times on screen
        PlayerSettings.iOS.targetOSVersionString = "15.0";
        PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
        PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneOnly;
        PlayerSettings.iOS.requiresFullScreen = true;
        PlayerSettings.iOS.hideHomeButton = true;
        PlayerSettings.iOS.cameraUsageDescription = "Used to track where you walk in the room. Nothing is saved or sent.";
        PlayerSettings.iOS.appleEnableAutomaticSigning = true;
        string team = Environment.GetEnvironmentVariable("HEADSET_TEAM");
        if (!string.IsNullOrEmpty(team)) PlayerSettings.iOS.appleDeveloperTeamID = team;
        AssetDatabase.SaveAssets();
    }
}
