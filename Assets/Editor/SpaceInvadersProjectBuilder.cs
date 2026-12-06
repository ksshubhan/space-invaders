using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Rebuilds every scene, prefab and animation of the game from code.
//
// The original Unity project (scenes, prefabs and inspector settings) was lost, so this
// script recreates them from the scripts in Assets/Scripts and from the screenshots and
// testing video in the project write-up. Run it from the menu:
//
//     Space Invaders > Rebuild Scenes and Prefabs
//
// It is safe to run more than once: everything it generates is overwritten.
public static class SpaceInvadersProjectBuilder
{
    private const string ScenesDir = "Assets/Scenes";
    private const string PrefabsDir = "Assets/Prefabs";
    private const string SpritesDir = "Assets/Sprites";
    private const string AnimationsDir = "Assets/Animations";
    private const string FontsDir = "Assets/Fonts";

    private const int UILayer = 5;
    private const int PlayerLayer = 8;
    private const int InvaderLayer = 9;
    private const int LaserLayer = 10;
    private const int MissileLayer = 11;
    private const int BoundaryLayer = 12;
    private const int BunkerLayer = 13;

    private static readonly Color Green = new Color(0f, 1f, 0f, 1f);

    // Scenes in build order. StartScreen must be first.
    private static readonly string[] SceneOrder =
    {
        "StartScreen", "RegisterScreen", "LoginScreen", "WelcomeScreen", "OptionsScreen",
        "SettingsScreen", "StoreScreen", "GameModeScreen", "SpaceInvaders", "MazeScreen",
        "StatsandScoresScreen", "StatsScreen", "GlobalStatsScreen", "PlayerStatsScreen",
        "HighscoresScreen", "CongratsScreen", "InstructionsScreen"
    };

    private static Font uiFont;
    private static Font hudFont;
    private static Font inputFont;
    private static float hudFontScale = 1f;
    private static Sprite uiSprite;
    private static GameObject mainPrefab;
    private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

    [InitializeOnLoadMethod]
    private static void OfferFirstBuild()
    {
        if (Application.isBatchMode)
        {
            return;
        }

        EditorApplication.delayCall += () =>
        {
            const string key = "SpaceInvadersProjectBuilder.Offered";
            if (File.Exists(ScenesDir + "/StartScreen.unity") || SessionState.GetBool(key, false))
            {
                return;
            }

            SessionState.SetBool(key, true);
            if (EditorUtility.DisplayDialog(
                "Space Invaders",
                "The scenes and prefabs have not been generated yet.\n\nBuild them now? " +
                "(You can also do this later from the menu: Space Invaders > Rebuild Scenes and Prefabs.)",
                "Build now", "Later"))
            {
                BuildAll();
            }
        };
    }

    [MenuItem("Space Invaders/Rebuild Scenes and Prefabs")]
    public static void BuildAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Space Invaders", "Stop Play mode before rebuilding the scenes.", "OK");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        try
        {
            EditorUtility.DisplayProgressBar("Space Invaders", "Preparing project settings and sprites...", 0.05f);
            EnsureFolder(ScenesDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder(AnimationsDir);
            ConfigureTagsAndLayers();
            ConfigurePhysics();
            ConfigureSprites();
            LoadFonts();

            // Work in an empty scene so that temporary objects never leak into a saved scene.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            EditorUtility.DisplayProgressBar("Space Invaders", "Building prefabs...", 0.15f);
            mainPrefab = BuildMainPrefab();
            GamePrefabs prefabs = BuildGamePrefabs();

            var builders = new Dictionary<string, Action>
            {
                { "StartScreen", BuildStartScreen },
                { "RegisterScreen", BuildRegisterScreen },
                { "LoginScreen", BuildLoginScreen },
                { "WelcomeScreen", BuildWelcomeScreen },
                { "OptionsScreen", BuildOptionsScreen },
                { "SettingsScreen", BuildSettingsScreen },
                { "StoreScreen", () => BuildStoreScreen(prefabs) },
                { "GameModeScreen", BuildGameModeScreen },
                { "SpaceInvaders", () => BuildSpaceInvadersScene(prefabs) },
                { "MazeScreen", () => BuildMazeScene(prefabs) },
                { "StatsandScoresScreen", BuildStatsAndScoresScreen },
                { "StatsScreen", BuildStatsScreen },
                { "GlobalStatsScreen", BuildGlobalStatsScreen },
                { "PlayerStatsScreen", BuildPlayerStatsScreen },
                { "HighscoresScreen", BuildHighscoresScreen },
                { "CongratsScreen", BuildCongratsScreen },
                { "InstructionsScreen", BuildInstructionsScreen }
            };

            var buildScenes = new List<EditorBuildSettingsScene>();
            for (int i = 0; i < SceneOrder.Length; i++)
            {
                string name = SceneOrder[i];
                EditorUtility.DisplayProgressBar("Space Invaders", "Building scene " + name + "...", 0.2f + 0.75f * i / SceneOrder.Length);

                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                builders[name]();
                string path = ScenesDir + "/" + name + ".unity";
                EditorSceneManager.SaveScene(scene, path);
                buildScenes.Add(new EditorBuildSettingsScene(path, true));
            }

            EditorBuildSettings.scenes = buildScenes.ToArray();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.OpenScene(ScenesDir + "/StartScreen.unity");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        Debug.Log("Space Invaders: rebuilt " + SceneOrder.Length + " scenes in " + ScenesDir + ". Open StartScreen and press Play.");
    }

    // ------------------------------------------------------------------------------------
    // Project settings
    // ------------------------------------------------------------------------------------

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static void ConfigureTagsAndLayers()
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
        {
            Debug.LogError("Space Invaders: could not open the TagManager settings.");
            return;
        }

        var tagManager = new SerializedObject(assets[0]);

        SerializedProperty tags = tagManager.FindProperty("tags");
        foreach (string tag in new[] { "Wall", "Invader", "Collectable" })
        {
            bool found = false;
            for (int i = 0; i < tags.arraySize; i++)
            {
                if (tags.GetArrayElementAtIndex(i).stringValue == tag)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                tags.arraySize++;
                tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
            }
        }

        SerializedProperty layers = tagManager.FindProperty("layers");
        var wanted = new Dictionary<int, string>
        {
            { PlayerLayer, "Player" }, { InvaderLayer, "Invader" }, { LaserLayer, "Laser" },
            { MissileLayer, "Missile" }, { BoundaryLayer, "Boundary" }, { BunkerLayer, "Bunker" }
        };
        foreach (KeyValuePair<int, string> layer in wanted)
        {
            layers.GetArrayElementAtIndex(layer.Key).stringValue = layer.Value;
        }

        tagManager.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }

    private static void ConfigurePhysics()
    {
        // The player's own laser must not hit the player, an invader's missile must not hit
        // the invaders, and projectiles pass through each other.
        Physics2D.IgnoreLayerCollision(LaserLayer, PlayerLayer, true);
        Physics2D.IgnoreLayerCollision(LaserLayer, LaserLayer, true);
        Physics2D.IgnoreLayerCollision(LaserLayer, MissileLayer, true);
        Physics2D.IgnoreLayerCollision(MissileLayer, InvaderLayer, true);
        Physics2D.IgnoreLayerCollision(MissileLayer, MissileLayer, true);
        Physics2D.IgnoreLayerCollision(InvaderLayer, InvaderLayer, true);
        Physics2D.IgnoreLayerCollision(PlayerLayer, PlayerLayer, true);
    }

    private static void ConfigureSprites()
    {
        sprites.Clear();

        // name, pixels per unit, readable, custom pivot (or null for centre)
        ImportSprite("Invader_01-1", 16f, false, null);
        ImportSprite("Invader_01-2", 16f, false, null);
        ImportSprite("Invader_02-1", 16f, false, null);
        ImportSprite("Invader_02-2", 16f, false, null);
        ImportSprite("Invader_03-1", 16f, false, null);
        ImportSprite("Invader_03-2", 16f, false, null);
        ImportSprite("MysteryShip", 16f, false, null);
        ImportSprite("Player", 16f, false, null);
        ImportSprite("Laser", 16f, false, null);
        ImportSprite("Missile", 16f, false, null);
        ImportSprite("Bunker", 16f, true, null);
        ImportSprite("Splat", 16f, true, null);
        ImportSprite("Square", 4f, false, null);
        ImportSprite("MazeShip", 320f, false, null);
        // The pellet is drawn off-centre in its 128 x 128 image, so the pivot is moved onto it.
        ImportSprite("PowerPellet", 170f, false, new Vector2(68f / 128f, 1f - 52f / 128f));
        ImportSprite("Trophy", 128f, false, null);

        uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
    }

    private static void ImportSprite(string name, float pixelsPerUnit, bool readable, Vector2? pivot)
    {
        string path = SpritesDir + "/" + name + ".png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError("Space Invaders: missing sprite " + path);
            return;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = pixelsPerUnit;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.isReadable = readable;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Clamp;

        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        if (pivot.HasValue)
        {
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot.Value;
        }
        else
        {
            settings.spriteAlignment = (int)SpriteAlignment.Center;
        }
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();

        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null)
        {
            Debug.LogError("Space Invaders: could not load sprite " + path);
            return;
        }

        sprites[name] = sprite;
    }

    private static Sprite GetSprite(string name)
    {
        Sprite sprite;
        if (!sprites.TryGetValue(name, out sprite))
        {
            Debug.LogError("Space Invaders: sprite '" + name + "' has not been imported.");
        }

        return sprite;
    }

    private static void LoadFonts()
    {
        inputFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

        // Menu font used by the original game.
        uiFont = AssetDatabase.LoadAssetAtPath<Font>(FontsDir + "/upheavtt.ttf");
        if (uiFont == null)
        {
            Debug.LogWarning("Space Invaders: " + FontsDir + "/upheavtt.ttf not found, using Arial instead.");
            uiFont = inputFont;
        }

        // The original HUD digits used bit5x3.ttf. It is not bundled with the repository; if it
        // is added to Assets/Fonts it is picked up here, otherwise the menu font is used.
        hudFont = AssetDatabase.LoadAssetAtPath<Font>(FontsDir + "/bit5x3.ttf");
        if (hudFont != null)
        {
            hudFontScale = 1f;
        }
        else
        {
            hudFont = uiFont;
            hudFontScale = 0.83f;
        }
    }

    // ------------------------------------------------------------------------------------
    // Small helpers
    // ------------------------------------------------------------------------------------

    private static void SetRef(UnityEngine.Object target, string property, UnityEngine.Object value)
    {
        var serialized = new SerializedObject(target);
        SerializedProperty prop = serialized.FindProperty(property);
        if (prop == null)
        {
            Debug.LogError("Space Invaders: " + target.GetType().Name + " has no serialized field '" + property + "'.");
            return;
        }

        prop.objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetRefArray(UnityEngine.Object target, string property, UnityEngine.Object[] values)
    {
        var serialized = new SerializedObject(target);
        SerializedProperty prop = serialized.FindProperty(property);
        if (prop == null)
        {
            Debug.LogError("Space Invaders: " + target.GetType().Name + " has no serialized field '" + property + "'.");
            return;
        }

        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
        {
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetVector2Int(UnityEngine.Object target, string property, Vector2Int value)
    {
        var serialized = new SerializedObject(target);
        SerializedProperty prop = serialized.FindProperty(property);
        if (prop == null)
        {
            Debug.LogError("Space Invaders: " + target.GetType().Name + " has no serialized field '" + property + "'.");
            return;
        }

        prop.vector2IntValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetFloat(UnityEngine.Object target, string property, float value)
    {
        var serialized = new SerializedObject(target);
        SerializedProperty prop = serialized.FindProperty(property);
        if (prop == null)
        {
            Debug.LogError("Space Invaders: " + target.GetType().Name + " has no serialized field '" + property + "'.");
            return;
        }

        prop.floatValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject SavePrefab(GameObject root, string name)
    {
        string path = PrefabsDir + "/" + name + ".prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject SpriteObject(string name, Transform parent, string spriteName, Color color, int sortingOrder)
    {
        var go = new GameObject(name);
        if (parent != null)
        {
            go.transform.SetParent(parent, false);
        }

        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = GetSprite(spriteName);
        renderer.color = color;
        renderer.sortingOrder = sortingOrder;
        return go;
    }

    // ------------------------------------------------------------------------------------
    // UI helpers. All menus use a 1920 x 1080 reference canvas with the origin at its centre.
    // ------------------------------------------------------------------------------------

    private static GameObject UIObject(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = UILayer;
        go.transform.SetParent(parent, false);
        return go;
    }

    private static RectTransform RectOf(GameObject go)
    {
        return go.GetComponent<RectTransform>();
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
    }

    private static Text MakeText(Transform parent, string name, string content, int size, Vector2 position,
        TextAnchor alignment = TextAnchor.MiddleCenter, Font font = null)
    {
        GameObject go = UIObject(name, parent);
        var text = go.AddComponent<Text>();
        text.font = font != null ? font : uiFont;
        text.fontSize = size;
        text.text = content;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false;
        text.raycastTarget = false;
        Place(RectOf(go), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, Vector2.zero);
        return text;
    }

    // A transparent button that turns dark grey under the mouse and white when clicked,
    // as described in the UI design section of the write-up.
    private static Button MakeButton(Transform parent, string name, string label, int size, Vector2 position, Vector2 boxSize)
    {
        GameObject go = UIObject(name, parent);
        var image = go.AddComponent<Image>();
        image.sprite = uiSprite;
        image.type = Image.Type.Sliced;
        image.color = Color.white;

        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.14f);
        colors.pressedColor = new Color(1f, 1f, 1f, 0.9f);
        colors.selectedColor = new Color(1f, 1f, 1f, 0.9f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;
        button.colors = colors;

        Place(RectOf(go), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, boxSize);
        MakeText(go.transform, "Text", label, size, Vector2.zero);
        return button;
    }

    private static InputField MakeInputField(Transform parent, string name, string placeholder, Vector2 position, bool password)
    {
        var resources = new DefaultControls.Resources();
        resources.inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd");
        GameObject go = DefaultControls.CreateInputField(resources);
        go.name = name;
        go.layer = UILayer;
        go.transform.SetParent(parent, false);
        Place(RectOf(go), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, new Vector2(340f, 59f));

        var field = go.GetComponent<InputField>();
        field.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
        field.lineType = InputField.LineType.SingleLine;

        foreach (Text text in go.GetComponentsInChildren<Text>(true))
        {
            text.font = inputFont;
            text.fontSize = 24;
            text.gameObject.layer = UILayer;
        }

        var placeholderText = field.placeholder as Text;
        if (placeholderText != null)
        {
            placeholderText.text = placeholder;
        }

        return field;
    }

    private static Camera CreateCamera(float orthographicSize)
    {
        var go = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        go.tag = "MainCamera";
        go.transform.position = new Vector3(0f, 0f, -10f);
        var camera = go.GetComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = orthographicSize;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        return camera;
    }

    private static Transform CreateCanvas()
    {
        var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.layer = UILayer;
        go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        return go.transform;
    }

    // Objects every scene needs: camera, canvas, the ScenesManager and the persistent Main object.
    private static Transform CreateSceneBasics(float orthographicSize)
    {
        CreateCamera(orthographicSize);
        Transform canvas = CreateCanvas();
        new GameObject("ScenesManager", typeof(ScenesManager));
        PrefabUtility.InstantiatePrefab(mainPrefab);
        return canvas;
    }

    private static Transform CreateMenuScene(string title, int titleSize = 162, float titleY = 420f)
    {
        Transform canvas = CreateSceneBasics(5f);
        if (!string.IsNullOrEmpty(title))
        {
            MakeText(canvas, "Title", title, titleSize, new Vector2(0f, titleY));
        }

        return canvas;
    }

    // ------------------------------------------------------------------------------------
    // Prefabs
    // ------------------------------------------------------------------------------------

    private class GamePrefabs
    {
        public Invader invader01;
        public Invader invader02;
        public Invader invader03;
        public Projectile laser;
        public Projectile missile;
        public MazeNode mazeNode;
        public PowerPellet powerPellet;
        public MazeProjectileU laserUp;
        public MazeProjectileD laserDown;
        public MazeProjectileL laserLeft;
        public MazeProjectileR laserRight;
        public Text storeTitle;
        public Text storePrice;
        public Button storeBuyButton;
    }

    // The Main object holds Main, Web and SceneLoader and survives scene changes.
    // Its child canvas is the black fade used by SceneLoader when it changes scene.
    private static GameObject BuildMainPrefab()
    {
        AnimatorController controller = BuildCrossfadeAnimator();

        var root = new GameObject("Main");
        root.AddComponent<PersistentObject>();
        root.AddComponent<Web>();
        var loader = root.AddComponent<SceneLoader>();
        root.AddComponent<Main>();

        var fade = new GameObject("Crossfade", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(Animator));
        fade.layer = UILayer;
        fade.transform.SetParent(root.transform, false);
        var canvas = fade.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var group = fade.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        var animator = fade.GetComponent<Animator>();
        animator.runtimeAnimatorController = controller;

        GameObject imageObject = UIObject("Image", fade.transform);
        var image = imageObject.AddComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;
        Stretch(RectOf(imageObject));

        loader.transition = animator;
        return SavePrefab(root, "Main");
    }

    private static AnimatorController BuildCrossfadeAnimator()
    {
        AnimationClip idle = FadeClip("Crossfade_Idle", new Keyframe(0f, 0f), new Keyframe(0.1f, 0f));
        // Fade to black over one second (SceneLoader.transitionTime), then hold while the next scene loads.
        AnimationClip fadeOut = FadeClip("Crossfade_Start", new Keyframe(0f, 0f), new Keyframe(1f, 1f), new Keyframe(1.2f, 1f));
        AnimationClip fadeIn = FadeClip("Crossfade_End", new Keyframe(0f, 1f), new Keyframe(0.6f, 0f));

        string path = AnimationsDir + "/Crossfade.controller";
        AssetDatabase.DeleteAsset(path);
        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        controller.AddParameter("Start", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState idleState = machine.AddState("Idle");
        idleState.motion = idle;
        AnimatorState outState = machine.AddState("Crossfade_Start");
        outState.motion = fadeOut;
        AnimatorState inState = machine.AddState("Crossfade_End");
        inState.motion = fadeIn;
        machine.defaultState = idleState;

        AnimatorStateTransition toOut = idleState.AddTransition(outState);
        toOut.hasExitTime = false;
        toOut.duration = 0f;
        toOut.AddCondition(AnimatorConditionMode.If, 0f, "Start");

        AnimatorStateTransition toIn = outState.AddTransition(inState);
        toIn.hasExitTime = true;
        toIn.exitTime = 1f;
        toIn.duration = 0f;

        AnimatorStateTransition toIdle = inState.AddTransition(idleState);
        toIdle.hasExitTime = true;
        toIdle.exitTime = 1f;
        toIdle.duration = 0f;

        EditorUtility.SetDirty(controller);
        return controller;
    }

    private static AnimationClip FadeClip(string name, params Keyframe[] keys)
    {
        var clip = new AnimationClip();
        clip.name = name;
        clip.SetCurve("", typeof(CanvasGroup), "m_Alpha", new AnimationCurve(keys));
        string path = AnimationsDir + "/" + name + ".anim";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(clip, path);
        return clip;
    }

    private static GamePrefabs BuildGamePrefabs()
    {
        var prefabs = new GamePrefabs();

        // Invader mode. Scores follow the write-up: 30, 20 and 10 points from the top row down.
        prefabs.invader01 = BuildInvaderPrefab("Invader_01", "Invader_01-1", "Invader_01-2", 30, new Vector2(1f, 1f));
        prefabs.invader02 = BuildInvaderPrefab("Invader_02", "Invader_02-1", "Invader_02-2", 20, new Vector2(1.375f, 1f));
        prefabs.invader03 = BuildInvaderPrefab("Invader_03", "Invader_03-1", "Invader_03-2", 10, new Vector2(1.5f, 1f));
        prefabs.laser = BuildProjectilePrefab("Laser", "Laser", Green, LaserLayer, Vector3.up, 40f, new Vector2(0.125f, 0.375f));
        prefabs.missile = BuildProjectilePrefab("Missile", "Missile", Color.white, MissileLayer, Vector3.down, 20f, new Vector2(0.375f, 0.75f));

        // Maze mode.
        prefabs.mazeNode = BuildMazeNodePrefab();
        prefabs.powerPellet = BuildPowerPelletPrefab();
        prefabs.laserUp = BuildMazeProjectilePrefab<MazeProjectileU>("MazeLaserUp");
        prefabs.laserDown = BuildMazeProjectilePrefab<MazeProjectileD>("MazeLaserDown");
        prefabs.laserLeft = BuildMazeProjectilePrefab<MazeProjectileL>("MazeLaserLeft");
        prefabs.laserRight = BuildMazeProjectilePrefab<MazeProjectileR>("MazeLaserRight");

        // Store rows. StoreManager positions each row from the size of these prefabs: because
        // they stretch to fill their parent, their sizeDelta values are negative, which is what
        // lays the rows out downwards with the price on the left, as in the original screen.
        Transform holder = CreateCanvasForPrefabs();

        Text title = MakeText(holder, "StoreTitle", "Title:", 59, Vector2.zero);
        RectTransform titleRect = RectOf(title.gameObject);
        Stretch(titleRect);
        titleRect.sizeDelta = new Vector2(-398f, -483f);
        prefabs.storeTitle = SavePrefab(title.gameObject, "StoreTitle").GetComponent<Text>();

        Text price = MakeText(holder, "StorePrice", "Price:", 59, Vector2.zero, TextAnchor.MiddleLeft);
        RectTransform priceRect = RectOf(price.gameObject);
        Stretch(priceRect);
        priceRect.sizeDelta = new Vector2(-988f, -483f);
        prefabs.storePrice = SavePrefab(price.gameObject, "StorePrice").GetComponent<Text>();

        Button buy = MakeButton(holder, "StoreBuyButton", "Buy", 59, Vector2.zero, new Vector2(294f, 118f));
        prefabs.storeBuyButton = SavePrefab(buy.gameObject, "StoreBuyButton").GetComponent<Button>();

        UnityEngine.Object.DestroyImmediate(holder.gameObject);
        return prefabs;
    }

    private static Transform CreateCanvasForPrefabs()
    {
        var go = new GameObject("PrefabCanvas", typeof(RectTransform), typeof(Canvas));
        go.layer = UILayer;
        return go.transform;
    }

    private static Invader BuildInvaderPrefab(string name, string frame1, string frame2, int score, Vector2 colliderSize)
    {
        GameObject go = SpriteObject(name, null, frame1, Color.white, 0);
        go.layer = InvaderLayer;

        var body = go.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        var collider = go.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = colliderSize;

        var invader = go.AddComponent<Invader>();
        invader.animationSprites = new[] { GetSprite(frame1), GetSprite(frame2) };
        invader.animationTime = 1f;
        invader.score = score;

        return SavePrefab(go, name).GetComponent<Invader>();
    }

    private static Projectile BuildProjectilePrefab(string name, string spriteName, Color color, int layer, Vector3 direction, float speed, Vector2 colliderSize)
    {
        GameObject go = SpriteObject(name, null, spriteName, color, 1);
        go.layer = layer;

        var body = go.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        var collider = go.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = colliderSize;

        var projectile = go.AddComponent<Projectile>();
        projectile.direction = direction;
        projectile.speed = speed;

        return SavePrefab(go, name).GetComponent<Projectile>();
    }

    // One maze cell: a black floor, four walls and the red square that marks the invader's route.
    // MazeGenerator removes walls by index: 0 = +X, 1 = -X, 2 = +Y ("PosZ"), 3 = -Y ("NegZ").
    private static MazeNode BuildMazeNodePrefab()
    {
        const float thickness = 0.12f;
        const float length = 1f + thickness;

        var root = new GameObject("MazeNode");
        var node = root.AddComponent<MazeNode>();

        GameObject floor = SpriteObject("Floor", root.transform, "Square", Color.black, 0);

        GameObject indicator = SpriteObject("Indicator", root.transform, "Square", Color.red, 2);
        indicator.transform.localScale = new Vector3(0.45f, 0.45f, 1f);
        indicator.SetActive(false);

        GameObject posX = BuildWall("PosXWall", root.transform, new Vector2(0.5f, 0f), new Vector2(thickness, length));
        GameObject negX = BuildWall("NegXWall", root.transform, new Vector2(-0.5f, 0f), new Vector2(thickness, length));
        GameObject posZ = BuildWall("PosZWall", root.transform, new Vector2(0f, 0.5f), new Vector2(length, thickness));
        GameObject negZ = BuildWall("NegZWall", root.transform, new Vector2(0f, -0.5f), new Vector2(length, thickness));

        node.PosXWall = posX;
        node.NegXWall = negX;
        node.PosZWall = posZ;
        node.NegZWall = negZ;
        node.indicator = indicator;
        SetRefArray(node, "walls", new UnityEngine.Object[] { posX, negX, posZ, negZ });
        SetRef(node, "floor", floor.GetComponent<SpriteRenderer>());

        return SavePrefab(root, "MazeNode").GetComponent<MazeNode>();
    }

    private static GameObject BuildWall(string name, Transform parent, Vector2 position, Vector2 scale)
    {
        GameObject wall = SpriteObject(name, parent, "Square", Color.white, 3);
        wall.tag = "Wall";
        wall.transform.localPosition = position;
        wall.transform.localScale = new Vector3(scale.x, scale.y, 1f);
        var collider = wall.AddComponent<BoxCollider2D>();
        collider.size = Vector2.one;
        return wall;
    }

    private static PowerPellet BuildPowerPelletPrefab()
    {
        GameObject go = SpriteObject("PowerPellet", null, "PowerPellet", Green, 1);
        go.tag = "Collectable";
        var collider = go.AddComponent<CircleCollider2D>();
        collider.isTrigger = true;
        collider.radius = 0.12f;

        var pellet = go.AddComponent<PowerPellet>();
        pellet.score = 10;
        SetRef(pellet, "Powerpellets", go.GetComponent<SpriteRenderer>());

        return SavePrefab(go, "PowerPellet").GetComponent<PowerPellet>();
    }

    // Maze lasers are launched by MazeProjectile.Shoot, which points the object's local X axis
    // along the direction of travel, so the sprite is drawn lying along X.
    private static T BuildMazeProjectilePrefab<T>(string name) where T : MazeProjectile
    {
        GameObject go = SpriteObject(name, null, "Square", Green, 6);
        go.layer = LaserLayer;
        go.transform.localScale = new Vector3(0.3f, 0.08f, 1f);

        var body = go.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.freezeRotation = true;
        var collider = go.AddComponent<BoxCollider2D>();
        collider.isTrigger = true;
        collider.size = Vector2.one;

        T projectile = go.AddComponent<T>();
        projectile.speed = 20f;

        return SavePrefab(go, name).GetComponent<T>();
    }

    // ------------------------------------------------------------------------------------
    // Menu scenes
    // ------------------------------------------------------------------------------------

    private static readonly Vector2 MenuButton = new Vector2(640f, 130f);
    private static readonly Vector2 SmallButton = new Vector2(294f, 130f);

    private static void BuildStartScreen()
    {
        Transform canvas = CreateMenuScene("SPACE INVADERS", 195, 404f);
        Button register = MakeButton(canvas, "RegisterButton", "REGISTER", 80, new Vector2(0f, 153f), MenuButton);
        Button login = MakeButton(canvas, "LoginButton", "LOGIN", 80, new Vector2(0f, -88f), MenuButton);
        Button instructions = MakeButton(canvas, "InstructionsButton", "INSTRUCTIONS", 80, new Vector2(0f, -336f), MenuButton);

        var menu = canvas.gameObject.AddComponent<UIStartMenu>();
        SetRef(menu, "_startLogin", login);
        SetRef(menu, "_startRegister", register);
        SetRef(menu, "_startInstructions", instructions);
    }

    private static void BuildRegisterScreen()
    {
        Transform canvas = CreateMenuScene("REGISTER");
        InputField name = MakeInputField(canvas, "NameInput", "Enter name...", new Vector2(0f, 252f), false);
        InputField surname = MakeInputField(canvas, "SurnameInput", "Enter surname...", new Vector2(0f, 104f), false);
        InputField username = MakeInputField(canvas, "UsernameInput", "Enter username...", new Vector2(0f, -45f), false);
        InputField password = MakeInputField(canvas, "PasswordInput", "Enter password...", new Vector2(0f, -193f), false);
        Text status = MakeText(canvas, "RegistrationStatus", "", 45, new Vector2(0f, -308f));
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(-492f, -440f), SmallButton);
        Button submit = MakeButton(canvas, "RegisterButton", "REGISTER", 59, new Vector2(492f, -440f), SmallButton);

        var register = canvas.gameObject.AddComponent<Register>();
        register.NameInput = name;
        register.SurnameInput = surname;
        register.UsernameInput = username;
        register.PasswordInput = password;
        register.RegisterButton = submit;
        register.RegistrationStatus = status;

        var menu = canvas.gameObject.AddComponent<UIRegisterMenu>();
        SetRef(menu, "_startMenu", back);
    }

    private static void BuildLoginScreen()
    {
        Transform canvas = CreateMenuScene("LOGIN", 162, 364f);
        InputField username = MakeInputField(canvas, "UsernameInput", "Enter username...", new Vector2(0f, 122f), false);
        InputField password = MakeInputField(canvas, "PasswordInput", "Enter password...", new Vector2(0f, -26f), true);
        Text feedback = MakeText(canvas, "FeedbackText", "", 45, new Vector2(0f, -169f));
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(-465f, -410f), SmallButton);
        Button submit = MakeButton(canvas, "LoginButton", "LOGIN", 59, new Vector2(465f, -410f), SmallButton);

        var login = canvas.gameObject.AddComponent<Login>();
        SetRef(login, "usernameInput", username);
        SetRef(login, "passwordInput", password);
        SetRef(login, "loginButton", submit);
        SetRef(login, "feedbackText", feedback);

        var menu = canvas.gameObject.AddComponent<UILoginMenu>();
        SetRef(menu, "backButton", back);
    }

    private static void BuildWelcomeScreen()
    {
        Transform canvas = CreateMenuScene(null);
        Text welcome = MakeText(canvas, "WelcomeText", "", 59, new Vector2(0f, 172f));
        var screen = canvas.gameObject.AddComponent<WelcomeScreen>();
        screen.welcomeText = welcome;
    }

    private static void BuildOptionsScreen()
    {
        Transform canvas = CreateMenuScene("OPTIONS");
        Vector2 box = new Vector2(480f, 130f);
        Button store = MakeButton(canvas, "StoreButton", "STORE", 80, new Vector2(-520f, 144f), box);
        Button games = MakeButton(canvas, "GamesButton", "GAMES", 80, new Vector2(440f, 140f), box);
        Button stats = MakeButton(canvas, "StatsAndScoresButton", "STATS AND\nSCORES", 80, new Vector2(-520f, -170f), new Vector2(480f, 230f));
        Button settings = MakeButton(canvas, "SettingsButton", "SETTINGS", 80, new Vector2(440f, -184f), box);

        // The original options screen has no back button, so _backButton is left unassigned
        // (UIOptionsMenu only logs a warning for it).
        var menu = canvas.gameObject.AddComponent<UIOptionsMenu>();
        SetRef(menu, "_startStatsandScores", stats);
        SetRef(menu, "_startSettings", settings);
        SetRef(menu, "_startGames", games);
        SetRef(menu, "_startStore", store);
    }

    private static void BuildSettingsScreen()
    {
        Transform canvas = CreateMenuScene("SETTINGS");
        Button logout = MakeButton(canvas, "LogoutButton", "LOG OUT", 80, new Vector2(0f, 5f), MenuButton);
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -404f), SmallButton);

        var manager = canvas.gameObject.AddComponent<LogoutManager>();
        SetRef(manager, "logoutButton", logout);
        var menu = canvas.gameObject.AddComponent<UISettingsMenu>();
        SetRef(menu, "backButton", back);
    }

    private static void BuildStoreScreen(GamePrefabs prefabs)
    {
        Transform canvas = CreateMenuScene("STORE", 162, 440f);

        GameObject content = UIObject("Content", canvas);
        Place(RectOf(content), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(186f, 237f), new Vector2(1920f, 1080f));

        Text response = MakeText(canvas, "PurchaseResponse", "", 36, new Vector2(514f, -444f));
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -450f), SmallButton);

        var store = canvas.gameObject.AddComponent<StoreManager>();
        store.titlePrefab = prefabs.storeTitle;
        store.pricePrefab = prefabs.storePrice;
        store.buyButtonPrefab = prefabs.storeBuyButton;
        store.contentPanel = content.transform;
        store.purchaseResponse = response;

        var menu = canvas.gameObject.AddComponent<UIStoreMenu>();
        SetRef(menu, "_backButton", back);
    }

    private static void BuildGameModeScreen()
    {
        Transform canvas = CreateMenuScene("SELECT GAME MODE");
        Vector2 box = new Vector2(585f, 190f);
        Button invaders = MakeButton(canvas, "InvadersButton", "INVADERS", 80, new Vector2(0f, 104f), box);
        Button maze = MakeButton(canvas, "MazeButton", "MAZE", 80, new Vector2(0f, -122f), box);
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -400f), SmallButton);

        var menu = canvas.gameObject.AddComponent<UIModeMenu>();
        SetRef(menu, "_startNormal", invaders);
        SetRef(menu, "_startMaze", maze);
        SetRef(menu, "_backButton", back);
    }

    private static void BuildStatsAndScoresScreen()
    {
        Transform canvas = CreateMenuScene("STATS AND SCORES");
        Vector2 box = new Vector2(420f, 150f);
        Button stats = MakeButton(canvas, "StatsButton", "STATS", 93, new Vector2(-330f, 5f), box);
        Button scores = MakeButton(canvas, "ScoresButton", "SCORES", 93, new Vector2(295f, 5f), box);
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -407f), SmallButton);

        var menu = canvas.gameObject.AddComponent<UIStatsandScoresMenu>();
        SetRef(menu, "StatsButton", stats);
        SetRef(menu, "ScoresButton", scores);
        SetRef(menu, "BackButton", back);
    }

    private static void BuildStatsScreen()
    {
        Transform canvas = CreateMenuScene("STATS");
        Vector2 box = new Vector2(760f, 150f);
        Button player = MakeButton(canvas, "PlayerStatsButton", "PLAYER STATS", 93, new Vector2(0f, 150f), box);
        Button global = MakeButton(canvas, "GlobalStatsButton", "GLOBAL STATS", 93, new Vector2(0f, -101f), box);
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -400f), SmallButton);

        var menu = canvas.gameObject.AddComponent<UIStatsMenu>();
        SetRef(menu, "GlobalStatsButton", global);
        SetRef(menu, "PlayerStatsButton", player);
        SetRef(menu, "BackButton", back);
    }

    private static void BuildGlobalStatsScreen()
    {
        Transform canvas = CreateMenuScene("GLOBAL STATS");
        Text count = MakeText(canvas, "PlayerCountText", "", 59, new Vector2(-860f, 172f), TextAnchor.MiddleLeft);
        Text highest = MakeText(canvas, "HighestScoreText", "", 59, new Vector2(-860f, 32f), TextAnchor.MiddleLeft);
        Text lowest = MakeText(canvas, "LowestScoreText", "", 59, new Vector2(-860f, -122f), TextAnchor.MiddleLeft);
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -425f), SmallButton);

        canvas.gameObject.AddComponent<PlayerCountDisplay>().playerCountText = count;
        canvas.gameObject.AddComponent<HighestScoreManager>().HighestScoreText = highest;
        canvas.gameObject.AddComponent<LowestScoreManager>().lowestScoreText = lowest;
        var menu = canvas.gameObject.AddComponent<UIGlobalStatsMenu>();
        SetRef(menu, "backButton", back);
    }

    private static void BuildPlayerStatsScreen()
    {
        Transform canvas = CreateMenuScene("PLAYER STATS");
        Text titles = MakeText(canvas, "TitlesText", "", 59, new Vector2(0f, 205f), TextAnchor.UpperCenter);
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -425f), SmallButton);

        canvas.gameObject.AddComponent<PlayerStatsScreen>().titlesText = titles;
        var menu = canvas.gameObject.AddComponent<UIPlayerStatsMenu>();
        SetRef(menu, "backButton", back);
    }

    private static void BuildHighscoresScreen()
    {
        Transform canvas = CreateMenuScene("HIGHSCORES");
        Text leaderboard = MakeText(canvas, "LeaderboardText", "", 59, new Vector2(-427f, 137f), TextAnchor.UpperLeft);
        leaderboard.lineSpacing = 1.25f;
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -425f), SmallButton);

        canvas.gameObject.AddComponent<LeaderboardManager>().leaderboardText = leaderboard;
        var menu = canvas.gameObject.AddComponent<UIHighscoresMenu>();
        SetRef(menu, "backButton", back);
    }

    private static void BuildCongratsScreen()
    {
        Transform canvas = CreateMenuScene("CONGRATULATIONS", 162, 425f);
        Text message = MakeText(canvas, "CongratsText", "", 59, new Vector2(0f, 172f));
        Button home = MakeButton(canvas, "HomeButton", "RETURN TO HOME", 59, new Vector2(0f, -400f), new Vector2(620f, 130f));

        var screen = canvas.gameObject.AddComponent<CongratsScreen>();
        SetRef(screen, "congratsText", message);
        var menu = canvas.gameObject.AddComponent<UICongratsMenu>();
        SetRef(menu, "HomeButton", home);
    }

    private static void BuildInstructionsScreen()
    {
        Transform canvas = CreateMenuScene("INSTRUCTIONS", 162, 425f);
        Button view = MakeButton(canvas, "ViewInstructionsButton", "VIEW INSTRUCTIONS", 59, new Vector2(0f, 234f), new Vector2(760f, 110f));
        Button back = MakeButton(canvas, "BackButton", "BACK", 59, new Vector2(0f, -410f), SmallButton);

        // Scroll view: a masked viewport on the left and a vertical scrollbar on the right.
        GameObject scrollObject = UIObject("InstructionsScrollView", canvas);
        Place(RectOf(scrollObject), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(175f, -105f), new Vector2(1470f, 380f));
        var scroll = scrollObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        GameObject viewport = UIObject("Viewport", scrollObject.transform);
        RectTransform viewportRect = RectOf(viewport);
        Stretch(viewportRect);
        viewportRect.offsetMax = new Vector2(-60f, 0f);
        viewport.AddComponent<RectMask2D>();

        const string instructions =
            "INVADER MODE\n\n" +
            "CONTROLS:\n" +
            "LEFT ARROW - MOVE LEFT\n" +
            "RIGHT ARROW - MOVE RIGHT\n" +
            "SPACE BAR - SHOOT\n\n" +
            "KILL INVADERS TO OBTAIN POINTS!\n\n" +
            "MAZE MODE\n\n" +
            "CONTROLS:\n" +
            "PRESS ARROW KEYS TO MOVE\n" +
            "HOLD AN ARROW KEY AND PRESS SPACE BAR TO SHOOT\n\n" +
            "COLLECT PELLETS TO OBTAIN POINTS!\n" +
            "AVOID THE INVADER!\n\n" +
            "PRESS P TO PAUSE THE GAME";

        GameObject contentObject = UIObject("InstructionsView", viewport.transform);
        RectTransform contentRect = RectOf(contentObject);
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 1300f);
        var contentText = contentObject.AddComponent<Text>();
        contentText.font = uiFont;
        contentText.fontSize = 50;
        contentText.lineSpacing = 1.1f;
        contentText.text = instructions;
        contentText.alignment = TextAnchor.UpperLeft;
        contentText.color = Color.white;
        contentText.horizontalOverflow = HorizontalWrapMode.Overflow;
        contentText.verticalOverflow = VerticalWrapMode.Overflow;
        contentText.supportRichText = false;

        GameObject scrollbarObject = UIObject("Scrollbar", scrollObject.transform);
        RectTransform scrollbarRect = RectOf(scrollbarObject);
        scrollbarRect.anchorMin = new Vector2(1f, 0f);
        scrollbarRect.anchorMax = new Vector2(1f, 1f);
        scrollbarRect.pivot = new Vector2(1f, 0.5f);
        scrollbarRect.anchoredPosition = Vector2.zero;
        scrollbarRect.sizeDelta = new Vector2(26f, 0f);
        var scrollbarImage = scrollbarObject.AddComponent<Image>();
        scrollbarImage.color = new Color(1f, 1f, 1f, 0f);

        GameObject slidingArea = UIObject("Sliding Area", scrollbarObject.transform);
        Stretch(RectOf(slidingArea));
        GameObject handle = UIObject("Handle", slidingArea.transform);
        Stretch(RectOf(handle));
        var handleImage = handle.AddComponent<Image>();
        handleImage.sprite = uiSprite;
        handleImage.type = Image.Type.Sliced;
        handleImage.color = Color.white;

        var scrollbar = scrollbarObject.AddComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.targetGraphic = handleImage;
        scrollbar.handleRect = RectOf(handle);

        scroll.viewport = viewportRect;
        scroll.content = contentRect;
        scroll.verticalScrollbar = scrollbar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        // "View instructions" shows and hides the text; it starts hidden (InstructionsMenu.Start).
        var instructionsMenu = canvas.gameObject.AddComponent<InstructionsMenu>();
        SetRef(instructionsMenu, "instructionsView", contentObject);
        SetRef(instructionsMenu, "instructionsButton", view);

        var clamp = canvas.gameObject.AddComponent<ScrollRectClamp>();
        SetRef(clamp, "scrollRect", scroll);
        SetFloat(clamp, "minY", 0f);
        SetFloat(clamp, "maxY", 920f);

        var menu = canvas.gameObject.AddComponent<UIInstructionsMenu>();
        SetRef(menu, "backButton", back);
    }

    // ------------------------------------------------------------------------------------
    // Game scenes
    // ------------------------------------------------------------------------------------

    private static int HudSize(int size)
    {
        return Mathf.RoundToInt(size * hudFontScale);
    }

    private static Text MakeHudText(Transform canvas, string name, string content, int size, Vector2 anchor, Vector2 position, TextAnchor alignment)
    {
        Text text = MakeText(canvas, name, content, HudSize(size), Vector2.zero, alignment, hudFont);
        Place(RectOf(text.gameObject), anchor, anchor, position, Vector2.zero);
        return text;
    }

    private static void MakeLivesIcon(Transform canvas)
    {
        GameObject icon = UIObject("LivesIndicator", canvas);
        var image = icon.AddComponent<Image>();
        image.sprite = GetSprite("Player");
        image.color = Color.white;
        image.raycastTarget = false;
        image.preserveAspect = true;
        Place(RectOf(icon), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-82f, -40f), new Vector2(54f, 34f));
    }

    private static GameObject MakeGameOverPanel(Transform canvas)
    {
        GameObject panel = UIObject("GameOver", canvas);
        Place(RectOf(panel), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        MakeText(panel.transform, "GameOverText", "GAME OVER", 190, new Vector2(0f, 94f));
        MakeText(panel.transform, "PromptText", "PRESS ENTER FOR HOME SCREEN...", 63, new Vector2(0f, -66f));
        return panel;
    }

    // Press P in either game mode to show this menu (PauseMenu.cs).
    private static void MakePauseMenu(Transform canvas)
    {
        GameObject panel = UIObject("PauseMenu", canvas);
        Stretch(RectOf(panel));
        var dim = panel.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.5f);

        Vector2 box = new Vector2(712f, 186f);
        Button resume = MakeButton(panel.transform, "ResumeButton", "RESUME", 80, new Vector2(0f, 153f), box);
        Button options = MakeButton(panel.transform, "OptionsButton", "OPTIONS", 80, new Vector2(0f, -66f), box);
        Button quit = MakeButton(panel.transform, "QuitButton", "QUIT", 80, new Vector2(0f, -286f), box);

        var pauseMenu = canvas.gameObject.AddComponent<PauseMenu>();
        SetRef(pauseMenu, "pauseMenuUI", panel);

        // Resume is a private method of PauseMenu, so its delegate is created by name.
        var resumeAction = Delegate.CreateDelegate(typeof(UnityAction), pauseMenu, "Resume", false, false) as UnityAction;
        if (resumeAction != null)
        {
            UnityEventTools.AddPersistentListener(resume.onClick, resumeAction);
        }
        else
        {
            Debug.LogWarning("Space Invaders: PauseMenu.Resume was not found, so the Resume button is not wired up.");
        }

        UnityEventTools.AddPersistentListener(options.onClick, pauseMenu.LoadOptionsScreen);
        UnityEventTools.AddPersistentListener(quit.onClick, pauseMenu.QuitGame);
    }

    // Invader mode. Positions follow the gameplay footage: a 30-unit-tall view with the
    // invader grid at the top, four bunkers and the player's ship along the bottom.
    private static void BuildSpaceInvadersScene(GamePrefabs prefabs)
    {
        Transform canvas = CreateSceneBasics(15f);

        // GameManager calls DontDestroyOnLoad on itself, but its references belong to this scene.
        // Keeping it under a parent object means it is rebuilt with the scene each time the
        // mode is started, so a second game works like the first.
        var managers = new GameObject("Managers");
        var managerObject = new GameObject("GameManager");
        managerObject.transform.SetParent(managers.transform, false);
        var gameManager = managerObject.AddComponent<GameManager>();

        GameObject playerObject = SpriteObject("Player", null, "Player", Green, 1);
        playerObject.tag = "Player";
        playerObject.layer = PlayerLayer;
        playerObject.transform.position = new Vector3(0f, -13f, 0f);
        playerObject.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        var playerCollider = playerObject.AddComponent<BoxCollider2D>();
        playerCollider.isTrigger = true;
        playerCollider.size = new Vector2(1.625f, 1f);
        var player = playerObject.AddComponent<Player>();
        player.speed = 5f;
        player.laserPrefab = prefabs.laser;

        var invadersObject = new GameObject("Invaders");
        invadersObject.layer = InvaderLayer;
        invadersObject.transform.position = new Vector3(0f, 7f, 0f);
        var invaders = invadersObject.AddComponent<Invaders>();
        invaders.prefabs = new[] { prefabs.invader03, prefabs.invader03, prefabs.invader02, prefabs.invader02, prefabs.invader01 };
        invaders.speed = new AnimationCurve(new Keyframe(0f, 0.25f, 0f, 0f), new Keyframe(1f, 8f, 21.7f, 21.7f));
        invaders.missilePrefab = prefabs.missile;

        GameObject mysteryShip = SpriteObject("MysteryShip", null, "MysteryShip", Color.red, 1);
        mysteryShip.layer = InvaderLayer;
        mysteryShip.transform.position = new Vector3(0f, 13f, 0f);
        var mysteryCollider = mysteryShip.AddComponent<BoxCollider2D>();
        mysteryCollider.isTrigger = true;
        mysteryCollider.size = new Vector2(2f, 1f);
        mysteryShip.AddComponent<MysteryShip>();

        Texture2D splat = AssetDatabase.LoadAssetAtPath<Texture2D>(SpritesDir + "/Splat.png");
        foreach (float x in new[] { -9f, -3f, 3f, 9f })
        {
            GameObject bunkerObject = SpriteObject("Bunker", null, "Bunker", Green, 0);
            bunkerObject.layer = BunkerLayer;
            bunkerObject.transform.position = new Vector3(x, -10f, 0f);
            var bunkerCollider = bunkerObject.AddComponent<BoxCollider2D>();
            bunkerCollider.isTrigger = true;
            bunkerCollider.size = new Vector2(2.625f, 2f);
            bunkerObject.AddComponent<Bunker>().splat = splat;
        }

        foreach (float y in new[] { 15.5f, -15.5f })
        {
            var boundary = new GameObject("Boundary");
            boundary.layer = BoundaryLayer;
            boundary.transform.position = new Vector3(0f, y, 0f);
            boundary.transform.localScale = new Vector3(60f, 1f, 1f);
            boundary.AddComponent<BoxCollider2D>().isTrigger = true;
        }

        // HUD. GameManager finds these through the Score, Lives and GameOver marker components.
        Text score = MakeHudText(canvas, "Score", "0000", 64, new Vector2(0f, 1f), new Vector2(22f, -16f), TextAnchor.UpperLeft);
        score.gameObject.AddComponent<Score>();
        Text lives = MakeHudText(canvas, "Lives", "3", 54, new Vector2(1f, 1f), new Vector2(-18f, -18f), TextAnchor.UpperRight);
        lives.gameObject.AddComponent<Lives>();
        MakeLivesIcon(canvas);
        GameObject gameOver = MakeGameOverPanel(canvas);
        gameOver.AddComponent<GameOver>();

        SetRef(gameManager, "gameOverUI", gameOver);
        gameManager.scoreText = score;
        SetRef(gameManager, "livesText", lives);

        MakePauseMenu(canvas);
    }

    // Maze mode. The default 10-unit-tall view fits the 9 x 9 maze, whose cells are one unit
    // wide and are created by MazeGenerator between (-5, -5) and (4, 4).
    private static void BuildMazeScene(GamePrefabs prefabs)
    {
        Transform canvas = CreateSceneBasics(5f);
        Vector2Int mazeSize = new Vector2Int(9, 9);

        var mazeObject = new GameObject("Maze");
        var generator = mazeObject.AddComponent<MazeGenerator>();
        SetRef(generator, "nodePrefab", prefabs.mazeNode);
        SetRef(generator, "pelletPrefab", prefabs.powerPellet);
        generator.mazeSize = mazeSize;
        generator.numToRemove = 5;

        // The ship. It waits to the right of the maze until MazeGenerator places it on its cell.
        GameObject ship = SpriteObject("MazeShip", null, "MazeShip", Green, 5);
        ship.tag = "Player";
        ship.layer = PlayerLayer;
        ship.transform.position = new Vector3(6.5f, 0f, 0f);
        var shipBody = ship.AddComponent<Rigidbody2D>();
        shipBody.gravityScale = 0f;
        shipBody.freezeRotation = true;
        shipBody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        shipBody.interpolation = RigidbodyInterpolation2D.Interpolate;
        ship.AddComponent<CircleCollider2D>().radius = 0.17f;
        var mazePlayer = ship.AddComponent<MazePlayer>();
        mazePlayer.rb = shipBody;
        mazePlayer.moveSpeed = 4f;
        mazePlayer.laserUPrefab = prefabs.laserUp;
        mazePlayer.laserDPrefab = prefabs.laserDown;
        mazePlayer.laserLPrefab = prefabs.laserLeft;
        mazePlayer.laserRPrefab = prefabs.laserRight;
        mazePlayer.laserCooldown = 0.5f;

        // Each MazeProjectile moves itself to the matching one of these when it is fired.
        AddLaserPosition(ship.transform, "UpLaserPos", new Vector2(0f, 0.25f));
        AddLaserPosition(ship.transform, "DownLaserPos", new Vector2(0f, -0.25f));
        AddLaserPosition(ship.transform, "LeftLaserPos", new Vector2(-0.25f, 0f));
        AddLaserPosition(ship.transform, "RightLaserPos", new Vector2(0.25f, 0f));

        // The invader. It waits to the left of the maze until it is placed on its cell.
        GameObject invaderObject = SpriteObject("MazeInvader", null, "Invader_01-1", Color.white, 4);
        invaderObject.tag = "Invader";
        invaderObject.layer = InvaderLayer;
        invaderObject.transform.position = new Vector3(-6.5f, 0f, 0f);
        invaderObject.transform.localScale = new Vector3(0.4f, 0.4f, 1f);
        invaderObject.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
        var invaderCollider = invaderObject.AddComponent<BoxCollider2D>();
        invaderCollider.isTrigger = true;
        invaderCollider.size = new Vector2(0.8f, 0.8f);
        var pathfinding = invaderObject.AddComponent<Pathfinding>();
        var mazeInvader = invaderObject.AddComponent<MazeInvader>();
        mazeInvader.pathfinding = pathfinding;
        mazeInvader.m_generator = generator;

        generator.MazeShip = ship;
        generator.MazeInvader = invaderObject;

        // HUD.
        Text score = MakeHudText(canvas, "Score", "0000", 64, new Vector2(0f, 1f), new Vector2(22f, -16f), TextAnchor.UpperLeft);
        Text time = MakeHudText(canvas, "Timer", "00 : 00", 64, new Vector2(0f, 1f), new Vector2(26f, -128f), TextAnchor.UpperLeft);
        Text lives = MakeHudText(canvas, "Lives", "1", 54, new Vector2(1f, 1f), new Vector2(-18f, -18f), TextAnchor.UpperRight);
        MakeLivesIcon(canvas);
        GameObject gameOver = MakeGameOverPanel(canvas);

        var managerObject = new GameObject("MazeManager");
        var manager = managerObject.AddComponent<MazeManager>();
        SetRef(manager, "gameOverUI", gameOver);
        SetRef(manager, "scoreText", score);
        SetRef(manager, "livesText", lives);
        SetRef(manager, "maze", generator);
        SetRef(manager, "nodePrefab", prefabs.mazeNode);
        SetRef(manager, "pelletPrefab", prefabs.powerPellet);
        SetVector2Int(manager, "mazeSize", mazeSize);
        manager.timeText = time;

        MakePauseMenu(canvas);
    }

    private static void AddLaserPosition(Transform ship, string name, Vector2 localPosition)
    {
        var go = new GameObject(name);
        go.transform.SetParent(ship, false);
        go.transform.localPosition = localPosition;
    }
}
