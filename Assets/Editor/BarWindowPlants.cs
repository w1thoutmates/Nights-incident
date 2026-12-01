using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class BarWindowPlants
{
    private const string Menu = "Tools/Bar/Place Window Plants";
    private const string ScenePath = "Assets/Scenes/BarScene.unity";
    private const string Sources = "Assets/Импортированные ассеты/plants/";
    private const string Visuals = "Assets/Visuals/NightBar/Plants/";
    private const string GroupName = "East lounge plants";
    private const string UndoName = "Recompose east lounge plants";

    [MenuItem(Menu, true)]
    private static bool CanPlace()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode &&
            PrefabStageUtility.GetCurrentPrefabStage() == null &&
            SceneManager.GetActiveScene().path == ScenePath;
    }

    [MenuItem(Menu)]
    public static void Place()
    {
        if (!CanPlace())
            return;

        Scene scene = SceneManager.GetActiveScene();
        Transform bar = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Map Buildings")?
            .transform.Find("Main Built/Bar decor");
        Transform windows = bar?.Find("Walls_And_Ceiling/East wall awning windows");
        if (windows == null)
            return;

        Transform previous = bar.Find(GroupName);
        if (previous != null && (previous.Find("Ceiling planter") == null ||
            previous.Find("Wall shelf planter") == null || previous.Find("Floor planter") == null))
            return;

        Transform[] pair = windows.Cast<Transform>().Where(item => item.name == "Recessed service window")
            .OrderBy(item => item.position.z).ToArray();
        if (pair.Length != 2)
            throw new InvalidOperationException("Expected two east windows.");

        GameObject roundPot = Load<GameObject>(Sources + "Pots/pot.fbx");
        GameObject ribbedPot = Load<GameObject>(Sources + "Pots/pot2.fbx");
        GameObject smallPot = Load<GameObject>(Sources + "Pots/pot4.fbx");
        GameObject calathea = Load<GameObject>(Sources + "Plants/calathea.fbx");
        GameObject snakePlant = Load<GameObject>(Sources + "Plants/sanseveria.fbx");
        GameObject tallLeaves = Load<GameObject>(Sources + "Plants/Bird_of_paradise_cluster_1.fbx");
        GameObject lowLeaves = Load<GameObject>(Sources + "Plants/Bird_of_paradise_cluster_2.fbx");
        GameObject vine = Load<GameObject>(Visuals + "Short Hanging Vine.obj");
        Material wood = Load<Material>("Assets/Visuals/NightBar/Smoked walnut.mat");
        Material metal = Load<Material>("Assets/Visuals/NightBar/Blackened steel.mat");
        Material potMaterial = PlantMaterial("Pots", new Color(.76f, .70f, .61f), 0f);
        Material calatheaMaterial = PlantMaterial("Calathea", new Color(.74f, .72f, .56f), .70f);
        Material snakeMaterial = PlantMaterial("Snake Plant", new Color(.83f, .79f, .66f), .50f);
        Material broadLeafMaterial = PlantMaterial("Bird of Paradise", new Color(.78f, .73f, .57f), .50f);
        Material vineMaterial = PlantMaterial("Trailing Vine", new Color(.72f, .69f, .51f), .50f);

        Vector3 wall = (pair[0].position + pair[1].position) * .5f;
        Vector3 lowerRack = new(wall.x - .31f, wall.y - .40f, wall.z - .82f);
        Vector3 upperRack = new(wall.x - .28f, wall.y + .04f, wall.z + 1.73f);

        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        Transform group = Group(GroupName, bar, wall);
        try
        {
            Transform lower = WallRack("Long walnut rack", group, lowerRack, .62f, 2.82f, wood, metal);
            Transform upper = WallRack("Short walnut rack", group, upperRack, .56f, 1.24f, wood, metal);

            Bounds first = PlaceModel(roundPot, "Wide clay pot", lower, lowerRack + new Vector3(-.035f, 0f, -.83f),
                .32f, potMaterial, -12f);
            Foliage(tallLeaves, "Broad leaves", lower, first, 1.08f, .12f, broadLeafMaterial, 19f);
            Foliage(calathea, "Leaves at the rim", lower, first, .44f, .12f, calatheaMaterial, -49f);
            AddTrail(vine, lower, first, -.10f, 1.25f, 36f, vineMaterial);
            AddTrail(vine, lower, first, .085f, .86f, 143f, vineMaterial);

            Bounds second = PlaceModel(smallPot, "Small patinated pot", lower, lowerRack + new Vector3(.09f, 0f, -.28f),
                .23f, potMaterial, 8f);
            Foliage(calathea, "Calathea", lower, second, .65f, .11f, calatheaMaterial, -38f);

            Bounds third = PlaceModel(ribbedPot, "Ribbed clay pot", lower, lowerRack + new Vector3(.078f, 0f, .49f),
                .27f, potMaterial, 37f);
            Foliage(snakePlant, "Withered snake plant", lower, third, .64f, .11f, snakeMaterial, 23f);

            Bounds fourth = PlaceModel(roundPot, "Worn clay pot", lower, lowerRack + new Vector3(-.05f, 0f, .96f),
                .27f, potMaterial, 75f);
            Foliage(lowLeaves, "Low broad leaves", lower, fourth, .74f, .095f, broadLeafMaterial, -21f);
            AddTrail(vine, lower, fourth, -.075f, 1.05f, 220f, vineMaterial);
            AddTrail(vine, lower, fourth, .085f, .66f, 306f, vineMaterial);

            Bounds fifth = PlaceModel(ribbedPot, "Deep ribbed pot", upper, upperRack + new Vector3(-.026f, 0f, -.27f),
                .30f, potMaterial, 75f);
            Foliage(calathea, "Tall calathea", upper, fifth, .78f, .13f, calatheaMaterial, 30f);
            AddTrail(vine, upper, fifth, -.085f, 1.47f, 88f, vineMaterial);
            AddTrail(vine, upper, fifth, .105f, .99f, 191f, vineMaterial);

            Bounds sixth = PlaceModel(smallPot, "Shallow clay pot", upper, upperRack + new Vector3(.05f, 0f, .24f),
                .24f, potMaterial, 28f);
            Foliage(lowLeaves, "Small broad leaves", upper, sixth, .62f, .095f, broadLeafMaterial, 17f);
            AddTrail(vine, upper, sixth, .018f, .81f, 254f, vineMaterial);

            AddShadowLight(group, wall);

            Undo.RegisterCreatedObjectUndo(group.gameObject, UndoName);
            if (previous != null)
                Undo.DestroyObjectImmediate(previous.gameObject);
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(undo);
            AssetDatabase.SaveAssets();
            Debug.Log("[BarWindowPlants] Placed six pots on two wall racks.");
        }
        catch
        {
            if (group != null)
                UnityEngine.Object.DestroyImmediate(group.gameObject);
            Undo.RevertAllDownToGroup(undo);
            throw;
        }
    }

    private static Transform WallRack(string name, Transform parent, Vector3 surface, float depth, float width,
        Material wood, Material metal)
    {
        Transform rack = Group(name, parent, surface);
        Box("Walnut deck", rack, surface - new Vector3(0f, .041f, 0f), new Vector3(depth, .082f, width), wood);
        Box("Walnut front rail", rack, surface - new Vector3(depth * .5f, .036f, 0f),
            new Vector3(.056f, .135f, width + .025f), wood);
        Box("Wall ledger", rack, surface + new Vector3(depth * .44f, -.105f, 0f),
            new Vector3(.073f, .17f, width - .075f), wood);
        foreach (float side in new[] { -.36f, .36f })
        {
            Vector3 bracket = surface + new Vector3(depth * .43f, -.169f, width * side);
            Box("Steel wall plate", rack, bracket, new Vector3(.039f, .272f, .081f), metal);
            Rod("Steel shelf brace", rack, bracket - Vector3.up * .098f,
                bracket + new Vector3(-depth * .73f, .094f, 0f), .037f, metal);
        }

        return rack;
    }

    private static void Foliage(GameObject model, string name, Transform parent, Bounds pot, float height,
        float inset, Material material, float yaw)
    {
        Vector3 basePosition = new(pot.center.x, pot.max.y - inset, pot.center.z);
        PlaceModel(model, name, parent, basePosition, height, material, yaw);
    }

    private static void AddTrail(GameObject vine, Transform parent, Bounds pot, float alongRack,
        float length, float yaw, Material material)
    {
        // The imported vine pivot is at the stem tip. Lean the stem away from the wall as it drops.
        Vector3 stem = new(pot.min.x + .025f, pot.max.y - .025f, pot.center.z + alongRack);
        Transform trail = PlaceModel(vine, "Trailing foliage", parent, stem - Vector3.up * length,
            length, material, yaw, out _);
        trail.SetPositionAndRotation(stem, Quaternion.AngleAxis(-17f, Vector3.forward) * trail.rotation);
        trail.localScale = Vector3.Scale(trail.localScale, new Vector3(1.33f, 1f, 1.33f));
    }

    private static void AddShadowLight(Transform parent, Vector3 wall)
    {
        Vector3 target = wall + new Vector3(-.18f, -.04f, .08f);
        Transform mount = Group("Window plants shadow light", parent, target + new Vector3(-3.16f, 1.73f, -.64f));
        mount.LookAt(target);
        Light light = mount.gameObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.lightmapBakeType = LightmapBakeType.Realtime;
        light.color = new Color(.78f, .81f, .95f);
        light.intensity = 4.4f;
        light.range = 6f;
        light.spotAngle = 66f;
        light.innerSpotAngle = 34f;
        light.shadows = LightShadows.Soft;
    }

    private static Material PlantMaterial(string name, Color tint, float cutoff)
    {
        string path = Visuals + name + ".mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
            return existing;

        Texture2D texture = Load<Texture2D>(Visuals + name + ".png");
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetTexture("_BaseMap", texture);
        material.SetColor("_BaseColor", tint);
        material.SetFloat("_Smoothness", .08f);
        material.SetFloat("_Cull", (float)(cutoff > 0f ? CullMode.Off : CullMode.Back));
        if (cutoff > 0f)
        {
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", cutoff);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)RenderQueue.AlphaTest;
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Bounds PlaceModel(GameObject asset, string name, Transform parent, Vector3 bottom,
        float height, Material material, float yaw = 0f)
    {
        PlaceModel(asset, name, parent, bottom, height, material, yaw, out Bounds bounds);
        return bounds;
    }

    private static Transform PlaceModel(GameObject asset, string name, Transform parent, Vector3 bottom,
        float height, Material material, float yaw, out Bounds bounds)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        instance.name = name;
        Transform transform = instance.transform;
        transform.SetPositionAndRotation(bottom, Quaternion.Euler(0f, yaw, 0f) * asset.transform.localRotation);
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
        foreach (Renderer renderer in renderers)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = material.IsKeywordEnabled("_ALPHATEST_ON")
                ? ShadowCastingMode.TwoSided : ShadowCastingMode.On;
        }

        bounds = CombineBounds(renderers);
        transform.localScale *= height / bounds.size.y;
        bounds = CombineBounds(renderers);
        transform.position += bottom - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        bounds = CombineBounds(renderers);
        return transform;
    }

    private static Bounds CombineBounds(Renderer[] renderers)
    {
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers.Skip(1))
            bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static void Rod(string name, Transform parent, Vector3 start, Vector3 end, float thickness, Material material)
    {
        Vector3 direction = end - start;
        Box(name, parent, (start + end) * .5f, new Vector3(thickness, direction.magnitude, thickness), material)
            .rotation = Quaternion.FromToRotation(Vector3.up, direction);
    }

    private static Transform Box(string name, Transform parent, Vector3 position, Vector3 size, Material material)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, true);
        box.transform.position = position;
        box.transform.localScale = size;
        box.GetComponent<MeshRenderer>().sharedMaterial = material;
        UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
        return box.transform;
    }

    private static Transform Group(string name, Transform parent, Vector3 position)
    {
        Transform group = new GameObject(name).transform;
        group.SetParent(parent, true);
        group.position = position;
        return group;
    }

    private static T Load<T>(string path) where T : UnityEngine.Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        return asset != null ? asset : throw new InvalidOperationException("Missing Unity asset: " + path);
    }
}
