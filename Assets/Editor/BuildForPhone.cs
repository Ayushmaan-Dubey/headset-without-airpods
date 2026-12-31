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
    const string MacFile = "Assets/Private/mac.txt";       // where the Mac is, and the secret code. build.sh makes it

    // CHANGED: new. The agents' bodies, with their clothes in the same order as in the character file.
    static readonly string[][] People =
    {
        new[] { "Advisor", "body", "head", "hair" },
        new[] { "Scout", "body", "head", "helmet" },
        new[] { "Skeptic", "head", "hair", "body", "stetoskop" }
    };

    [MenuItem("Headset/Build for iPhone")]
    public static void Go()
    {
        try
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
                throw new Exception("iOS Build Support isn't installed. Add it in Unity Hub > Installs > gear > Add modules.");
            SetUpGraphics();
            foreach (string[] p in People) ImportPerson(p[0]);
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
        AddAgents(head);

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    // CHANGED: new. Same import settings as on the Mac, but without the moves, because the Mac sends those.
    static void ImportPerson(string who)
    {
        string folder = "Assets/Characters/" + who + "/";
        var model = AssetImporter.GetAtPath(folder + who + ".fbx") as ModelImporter;
        if (model == null) throw new Exception("The " + who + "'s body is missing from " + folder);
        if (model.animationType != ModelImporterAnimationType.Legacy || model.materialImportMode != ModelImporterMaterialImportMode.None || !model.importBlendShapes)
        {
            model.animationType = ModelImporterAnimationType.Legacy;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importBlendShapes = true;
            model.SaveAndReimport();
        }
        foreach (string file in Directory.GetFiles(folder))
        {
            var t = AssetImporter.GetAtPath(folder + Path.GetFileName(file)) as TextureImporter;
            if (t == null) continue;
            bool bumps = file.EndsWith("_normal.jpg"), hair = file.EndsWith("_hair.png");
            if (bumps && t.textureType != TextureImporterType.NormalMap) { t.textureType = TextureImporterType.NormalMap; t.SaveAndReimport(); }
            if (hair && !t.alphaIsTransparency) { t.alphaIsTransparency = true; t.SaveAndReimport(); }
        }
    }

    // Materials are saved as files, so Unity knows to put their shaders in the app.
    static Material Save(Material m, string name)
    {
        Directory.CreateDirectory("Assets/Made");
        string path = "Assets/Made/" + name + ".mat";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static Material Cloth(string who, string part)
    {
        string start = "Assets/Characters/" + who + "/" + who + "_" + part;
        bool hair = part == "hair";
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(hair ? start + ".png" : start + "_color.jpg"));
        m.SetFloat("_Smoothness", 0.15f);
        var bumps = hair ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(start + "_normal.jpg");
        if (bumps != null) { m.SetTexture("_BumpMap", bumps); m.EnableKeyword("_NORMALMAP"); }
        if (hair)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.4f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = 2450;
        }
        return Save(m, who + "_" + part);
    }

    static void AddAgents(HeadsetRoom head)
    {
        // Light for the characters. The room itself already has its light baked into the photos.
        var sun = new GameObject("Light").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.None;
        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);

        var guests = new GameObject("Agents").AddComponent<RoomGuests>();
        guests.you = head;
        head.guests = guests;
        guests.mac = AssetDatabase.LoadAssetAtPath<TextAsset>(MacFile);
        if (guests.mac == null) Debug.LogWarning("No Mac address, so the agents can't join. Use build.sh to make it.");
        guests.plain = Save(new Material(Shader.Find("Universal Render Pipeline/Unlit")), "Plain");
        var see = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        see.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0.7f));
        see.SetFloat("_Surface", 1f);
        see.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        see.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        see.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        see.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        see.SetFloat("_ZWrite", 0f);
        see.SetOverrideTag("RenderType", "Transparent");
        see.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        see.renderQueue = 2990; // just before the letters
        guests.panel = Save(see, "Panel");

        guests.guests = new RoomGuests.Guest[People.Length];
        for (int i = 0; i < People.Length; i++)
        {
            string who = People[i][0];
            var holder = new GameObject(who + " model").transform;
            var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/" + who + "/" + who + ".fbx"));
            body.transform.SetParent(holder, false);
            var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin == null) throw new Exception("The " + who + " has no skin.");
            var mats = new Material[skin.sharedMaterials.Length];
            for (int k = 0; k < mats.Length; k++) mats[k] = Cloth(who, People[i][Mathf.Min(k + 1, People[i].Length - 1)]);
            skin.sharedMaterials = mats;
            skin.updateWhenOffscreen = true;
            skin.shadowCastingMode = ShadowCastingMode.Off;
            foreach (Animation a in body.GetComponentsInChildren<Animation>()) UnityEngine.Object.DestroyImmediate(a);
            guests.guests[i] = new RoomGuests.Guest { who = who, model = holder, skin = skin };
        }

        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "Scout phone";
        UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
        box.transform.localScale = new Vector3(0.15f, 0.075f, 0.01f);
        var black = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        black.SetColor("_BaseColor", new Color(0.03f, 0.03f, 0.04f));
        box.GetComponent<Renderer>().sharedMaterial = Save(black, "Black");
        guests.scoutPhone = box.transform;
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
