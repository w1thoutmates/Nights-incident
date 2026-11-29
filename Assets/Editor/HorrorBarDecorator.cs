using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class HorrorBarDecorator
{
    public const float PendantHeight = 3.12f;
    public const float PilasterSpacing = 2.75f;
    public const int BeamCount = 5;
    public const int FramesPerWall = 4;
    public const int SconcesPerWall = 2;
    public const int MaxPendantCount = 8;
    public const int TiltedPendantCount = 2;

    private const string ShellName = "Bar_Environment_Shell";
    private const string SceneMenu = "Tools/Decorate Existing Horror Bar";
    private const string UndoName = "Decorate Horror Bar";
    private const float WainscotHeight = 1.10f;
    private static readonly string[] ShellGroups =
    {
        "Walls_And_Ceiling", "Wall_Details", "Hanging_Props", "Atmosphere_Lighting"
    };

    [MenuItem(SceneMenu)]
    public static void DecorateScene()
    {
        if (!CanDecorateScene())
            return;

        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.GetRootGameObjects();
        GameObject[] previous = roots.Where(item => item.name == ShellName).ToArray();
        if (previous.Any(item => !IsGeneratedShell(item)))
        {
            Debug.LogWarning("Horror Bar: имя Bar_Environment_Shell занято объектом с другой иерархией.");
            return;
        }

        if (!TryFindBarRoom(roots, out Room room))
        {
            Debug.LogWarning("Horror Bar: не удалось определить внутренние грани существующего бара. Сцена не изменена.");
            return;
        }

        RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline ?? GraphicsSettings.defaultRenderPipeline;
        if (pipeline != null && !(pipeline is UniversalRenderPipelineAsset))
        {
            Debug.LogError("Horror Bar: генератор поддерживает Built-in Render Pipeline и URP.");
            return;
        }

        Shader shader = Shader.Find(pipeline == null ? "Standard" : "Universal Render Pipeline/Lit");
        if (shader == null)
        {
            Debug.LogError("Horror Bar: не найден Lit-шейдер текущего Render Pipeline.");
            return;
        }

        var rootObject = new GameObject(ShellName);
        SceneManager.MoveGameObjectToScene(rootObject, scene);
        rootObject.transform.position = new Vector3(room.Bounds.center.x, room.Bounds.min.y, room.Bounds.center.z);
        var resources = new List<Object>();
        try
        {
            var builder = new Builder(rootObject.transform, shader, room, resources);
            builder.Build();
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            Undo.RegisterCreatedObjectUndo(rootObject, UndoName);
            try
            {
                builder.ApplyInteriorChanges();
                foreach (GameObject oldShell in previous)
                    Undo.DestroyObjectImmediate(oldShell);
                Undo.CollapseUndoOperations(undoGroup);
            }
            catch
            {
                Undo.RevertAllDownToGroup(undoGroup);
                throw;
            }
        }
        catch (Exception exception)
        {
            if (rootObject != null)
                Object.DestroyImmediate(rootObject);
            for (int i = resources.Count - 1; i >= 0; i--)
                Object.DestroyImmediate(resources[i]);
            Debug.LogException(exception);
            return;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = rootObject;
    }

    [MenuItem(SceneMenu, true)]
    private static bool CanDecorateScene() =>
        !EditorApplication.isPlayingOrWillChangePlaymode && PrefabStageUtility.GetCurrentPrefabStage() == null;

    private static bool IsGeneratedShell(GameObject item) =>
        item.transform.childCount == ShellGroups.Length &&
        ShellGroups.All(group => item.transform.Find(group) != null);

    private static MeshRenderer[] GetActiveMeshes(Transform root, bool includeDisabled = false) =>
        root.GetComponentsInChildren<MeshRenderer>()
            .Where(renderer => (includeDisabled || renderer.enabled) && renderer.gameObject.activeInHierarchy &&
                renderer.GetComponent<MeshFilter>()?.sharedMesh != null).ToArray();

    private static bool HasMaterial(MeshRenderer renderer, string name) =>
        renderer.sharedMaterials.Any(material => material != null &&
            string.Equals(material.name, name, StringComparison.OrdinalIgnoreCase));

    private sealed class Room
    {
        public Bounds Bounds;
        public Bounds[] Windows;
        public Bounds? Doorway;
        public MeshRenderer[] FurnitureAndFixtures;
        public MeshRenderer[] OriginalPanels;
        public MeshRenderer EastWall;
        public Transform Interior;
    }

    private static bool TryFindBarRoom(GameObject[] roots, out Room room)
    {
        room = null;
        Transform building = roots.FirstOrDefault(item => item.name == "Map Buildings")?.transform.Find("Main Built");
        Transform structure = building?.Find("Built");
        Transform interior = building?.Find("Interior (main built)");
        if (structure == null || interior == null)
            return false;

        // Материалы размечают конструкцию BarScene. Сканировать всю карту здесь нельзя.
        MeshRenderer[] surfaces = GetActiveMeshes(structure, includeDisabled: true);
        MeshRenderer[] floors = surfaces.Where(renderer => HasMaterial(renderer, "Bar Floor - Slate")).ToArray();
        MeshRenderer[] ceilings = surfaces.Where(renderer => HasMaterial(renderer, "Bar Ceiling - Warm Concrete")).ToArray();
        if (floors.Length != 1 || ceilings.Length != 1)
            return false;

        Bounds footprint = floors[0].bounds;
        float floorY = footprint.max.y;
        float ceilingY = ceilings[0].bounds.min.y;
        if (ceilingY - floorY < 2.2f)
            return false;

        Bounds[] wallMeshes = surfaces.Where(renderer => HasMaterial(renderer, "Bar Wall - Olive Plaster"))
            .Select(renderer => renderer.bounds).ToArray();

        // Со стороны меньшей координаты внутренняя грань — max, со стороны большей — min.
        if (!TryGetInnerFace(wallMeshes, footprint, 0, false, out float west) ||
            !TryGetInnerFace(wallMeshes, footprint, 0, true, out float east) ||
            !TryGetInnerFace(wallMeshes, footprint, 2, false, out float front) ||
            !TryGetInnerFace(wallMeshes, footprint, 2, true, out float back) ||
            east - west < 2f || back - front < 2f)
            return false;

        var bounds = new Bounds();
        bounds.SetMinMax(new Vector3(west, floorY, front), new Vector3(east, ceilingY, back));
        MeshRenderer[] fixtures = GetActiveMeshes(interior, includeDisabled: true);
        Transform panelling = interior.Find("Lounge wall panelling");
        MeshRenderer[] originalPanels = panelling == null ? Array.Empty<MeshRenderer>() :
            GetActiveMeshes(panelling, includeDisabled: true).Where(IsOriginalPanel).ToArray();
        MeshRenderer eastWall = surfaces.FirstOrDefault(renderer => HasMaterial(renderer, "Bar Wall - Olive Plaster") &&
            Mathf.Abs(renderer.bounds.min.x - east) < 0.015f && renderer.bounds.size.z > bounds.size.z * 0.9f);
        Transform door = building.Find("Door");
        Bounds? doorOpening = door == null ? null : GetActiveMeshes(door)
            .FirstOrDefault(renderer => renderer.bounds.size.x > 0.9f && renderer.bounds.size.y > 2f)?.bounds;
        room = new Room
        {
            Bounds = bounds,
            Windows = surfaces.Where(renderer => HasMaterial(renderer, "glass"))
                .Select(renderer => renderer.bounds)
                .Where(window => window.size.x > 1f && window.size.y > 1f && window.size.z < 0.3f &&
                    Mathf.Abs(window.center.z - front) < 0.65f)
                .OrderBy(window => window.center.x).ToArray(),
            Doorway = doorOpening ?? surfaces.FirstOrDefault(renderer => renderer.name == "Door" &&
                HasMaterial(renderer, "Bar Wall - Olive Plaster"))?.bounds,
            FurnitureAndFixtures = fixtures.Where(renderer => !originalPanels.Contains(renderer)).ToArray(),
            OriginalPanels = originalPanels,
            EastWall = eastWall,
            Interior = interior
        };
        return true;
    }

    private static bool TryGetInnerFace(Bounds[] walls, Bounds floor, int axis, bool high, out float plane)
    {
        float floorEdge = high ? floor.max[axis] : floor.min[axis];
        int along = axis == 0 ? 2 : 0;
        plane = floorEdge;
        bool found = false;
        float longest = 0f;
        foreach (Bounds wall in walls)
        {
            float innerFace = high ? wall.min[axis] : wall.max[axis];
            // Тонкие вертикальные секции у кромки пола, включая длинные простенки фасада.
            if (wall.size[axis] > 0.65f || wall.size.y < 2f || wall.size[along] < 2f ||
                (wall.center[axis] > floor.center[axis]) != high ||
                Mathf.Abs(innerFace - floorEdge) > 0.8f || wall.size[along] <= longest)
                continue;
            plane = innerFace;
            longest = wall.size[along];
            found = true;
        }
        return found;
    }

    private sealed partial class Builder
    {
        private readonly Transform root;
        private readonly Transform architecture;
        private readonly Transform details;
        private readonly Transform hanging;
        private readonly Transform lighting;
        private readonly Shader shader;
        private readonly MeshRenderer[] sources;
        private readonly Bounds[] sourceBounds;
        private readonly float width;
        private readonly float depth;
        private readonly float ceilingHeight;
        private readonly Room room;
        private readonly List<Object> resources;
        private readonly Material wood;
        private readonly Material trim;
        private readonly Material plaster;
        private readonly Material rust;
        private readonly Material glass;
        private readonly Material enamel;
        private readonly Material bulb;
        private readonly Mesh shade;
        private bool hasFallenPicture;

        public Builder(Transform root, Shader shader, Room room, List<Object> resources)
        {
            this.root = root;
            this.shader = shader;
            this.room = room;
            this.resources = resources;
            width = room.Bounds.size.x;
            depth = room.Bounds.size.z;
            ceilingHeight = room.Bounds.size.y;
            sources = room.FurnitureAndFixtures;
            sourceBounds = sources.Select(renderer => renderer.bounds).ToArray();
            architecture = Group(ShellGroups[0], root);
            details = Group(ShellGroups[1], root);
            hanging = Group(ShellGroups[2], root);
            lighting = Group(ShellGroups[3], root);
            wood = Finish("Worn dark oak", new Color(0.25f, 0.145f, 0.096f), 0.04f, 0.30f, MakePatina("Oak grain", true));
            trim = Finish("Darkened oak trim", new Color(0.14f, 0.079f, 0.052f), 0.02f, 0.23f, wood.mainTexture);
            plaster = Finish("Smoke-stained plaster", new Color(0.53f, 0.49f, 0.40f), 0f, 0.12f, MakePatina("Plaster stains", false));
            rust = Finish("Oxidized iron", new Color(0.41f, 0.24f, 0.155f), 0.36f, 0.29f, plaster.mainTexture);
            glass = Finish("Smoked glass", new Color(0.08f, 0.12f, 0.14f), 0.15f, 0.90f);
            enamel = Finish("Stained sign enamel", new Color(0.25f, 0.29f, 0.23f), 0.22f, 0.37f, plaster.mainTexture);
            bulb = Finish("Dim amber bulb", new Color(0.91f, 0.54f, 0.22f), 0f, 0.67f);
            bulb.EnableKeyword("_EMISSION");
            bulb.SetColor("_EmissionColor", new Color(0.66f, 0.28f, 0.075f));
            shade = MakeShade();
        }

        public void Build()
        {
            PrepareGuestDecor();
            BuildEastWallWindows();
            BuildWall(0, width, Vector3.back * (depth / 2f), Vector3.forward);
            BuildWall(1, width, Vector3.forward * (depth / 2f), Vector3.back);
            BuildWall(2, depth, Vector3.left * (width / 2f), Vector3.right);
            BuildWall(3, depth, Vector3.right * (width / 2f), Vector3.left);
            BuildOverhead(width >= depth);
        }

        private void BuildWall(int index, float length, Vector3 position, Vector3 inward)
        {
            Transform wall = At($"Wall {index + 1} trim", architecture, position, inward);
            Transform decor = At($"Wall {index + 1}", details, position, inward);
            float min = -length / 2f;
            float max = length / 2f;
            var openings = new List<Vector2>();
            if (index == 0)
            {
                foreach (Bounds window in room.Windows)
                {
                    Vector3 center = wall.InverseTransformPoint(window.center);
                    openings.Add(new Vector2(center.x - window.extents.x, center.x + window.extents.x));
                    Window(wall, center.x, window.size.x, center.y, window.size.y);
                }

                if (room.Doorway is Bounds door)
                {
                    float x = wall.InverseTransformPoint(door.center).x;
                    openings.Add(new Vector2(x - door.extents.x, x + door.extents.x));
                    Panelling(wall, min + 0.14f, x - door.extents.x - 0.06f);
                    Panelling(wall, x + door.extents.x + 0.06f, max - 0.14f);
                }
                else
                    Panelling(wall, min + 0.10f, max - 0.10f);
            }
            else
                Panelling(wall, min + 0.10f, max - 0.10f);

            if (index == 3)
            {
                foreach (Rect aperture in sideWindows)
                {
                    float a = wall.InverseTransformPoint(new Vector3(room.Bounds.max.x, 0f, aperture.xMin)).x;
                    float b = wall.InverseTransformPoint(new Vector3(room.Bounds.max.x, 0f, aperture.xMax)).x;
                    openings.Add(new Vector2(Mathf.Min(a, b), Mathf.Max(a, b)));
                }
            }

            const float baseY = 1.17f;

            int bays = Mathf.Max(1, Mathf.RoundToInt(length / PilasterSpacing));
            for (int bay = 1; bay < bays; bay++)
            {
                float x = Mathf.Lerp(min, max, (float)bay / bays);
                if (NearOpening(openings, x, 0.22f) ||
                    WallDecorationClips(wall, x, (baseY + ceilingHeight) / 2f, 0.10f,
                        new Vector3(0.27f, ceilingHeight - baseY, 0.23f)))
                    continue;
                Box("Oak pilaster", wall, new Vector3(x, (baseY + ceilingHeight) / 2f, 0.060f),
                    new Vector3(0.18f, ceilingHeight - baseY, 0.18f), trim);
                Box("Pilaster foot", wall, new Vector3(x, baseY + 0.09f, 0.087f),
                    new Vector3(0.25f, 0.18f, 0.20f), wood);
                Box("Pilaster capital", wall, new Vector3(x, ceilingHeight - 0.13f, 0.084f),
                    new Vector3(0.27f, 0.24f, 0.20f), wood);
            }

            var slots = new List<float>();
            for (int bay = 0; bay < bays; bay++)
            {
                float x = Mathf.Lerp(min, max, (bay + 0.5f) / bays);
                if (!NearOpening(openings, x, 0.55f))
                    slots.Add(x);
            }

            int frames = 0;
            int sconces = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                float x = slots[i];
                int style = index + i;
                if (frames < FramesPerWall &&
                    !WallDecorationClips(decor, x, PictureHeight(style), 0.09f, new Vector3(0.68f, 0.82f, 0.18f)))
                {
                    Picture(decor, x, style, false);
                    frames++;
                }
                if (sconces < SconcesPerWall && (i + index) % 2 == 0 &&
                    !WallDecorationClips(decor, x, 2.48f, 0.15f, new Vector3(0.22f, 0.38f, 0.31f)))
                {
                    Sconce(decor, x);
                    sconces++;
                }
            }

            if (!hasFallenPicture)
            {
                foreach (float x in slots)
                {
                    if (WallDecorationClips(decor, x, 0.37f, 0.30f, new Vector3(0.68f, 0.73f, 0.34f)))
                        continue;
                    Picture(decor, x, 3, true);
                    hasFallenPicture = true;
                    break;
                }
            }
            if (index == 3)
            {
                foreach (float x in slots.AsEnumerable().Reverse())
                {
                    if (WallDecorationClips(decor, x + 0.20f, 2.1f, 0.13f, new Vector3(0.90f, 1.22f, 0.28f)))
                        continue;
                    ElectricalBox(decor, x);
                    break;
                }
            }
        }

        private static bool NearOpening(List<Vector2> openings, float x, float clearance) =>
            openings.Any(opening => x + clearance > opening.x && x - clearance < opening.y);

        private bool WallDecorationClips(Transform wall, float x, float y, float z, Vector3 size) =>
            ClipsSource(wall.TransformPoint(new Vector3(x, y, z)) - root.position,
                SwapFootprint(size, Mathf.Abs(wall.forward.x) > 0.5f));

        private void Panelling(Transform wall, float left, float right)
        {
            float span = right - left;
            if (span <= 0.02f)
                return;
            float center = (left + right) / 2f;
            Box("Wainscot backing", wall, new Vector3(center, WainscotHeight / 2f, 0.022f),
                new Vector3(span, WainscotHeight, 0.044f), trim);
            Box("Skirting board", wall, new Vector3(center, 0.075f, 0.046f), new Vector3(span, 0.15f, 0.084f), wood);
            Box("Projecting chair rail", wall, new Vector3(center, WainscotHeight, 0.066f),
                new Vector3(span, 0.078f, 0.122f), trim);
            Box("Tarnished brass inlay", wall, new Vector3(center, WainscotHeight - 0.057f, 0.075f),
                new Vector3(span, 0.014f, 0.015f), guestBrass);
            int panels = Mathf.Max(1, Mathf.RoundToInt(span / 0.57f));
            float step = span / panels;
            for (int i = 0; i < panels; i++)
            {
                float x = left + (i + 0.5f) * step;
                Box("Recessed oak panel", wall, new Vector3(x, 0.61f, 0.046f),
                    new Vector3(step * 0.85f, 0.77f, 0.017f), wood);
                Box("Raised panel stile", wall, new Vector3(x - step * 0.48f, 0.61f, 0.049f),
                    new Vector3(step * 0.079f, 0.90f, 0.034f), trim);
            }
        }

        private void Window(Transform wall, float x, float span, float centerY, float height)
        {
            Transform window = Group("Boards over existing window", wall);
            window.localPosition = new Vector3(x, centerY, 0f);
            int sections = Mathf.Max(1, Mathf.CeilToInt(span / 2.3f));
            float sectionWidth = span / sections;
            int rows = Mathf.Max(1, Mathf.CeilToInt(height / 0.25f));
            float step = height / rows;
            for (int i = 0; i < sections; i++)
            {
                float left = -span / 2f + i * sectionWidth;
                float right = left + sectionWidth;
                Box("Boarding support", window, new Vector3(left, 0f, 0.036f),
                    new Vector3(0.13f, height + 0.17f, 0.10f), trim);
                for (int row = 0; row < rows; row++)
                {
                    float y = -height / 2f + (row + 0.5f) * step;
                    float skew = ((row + i) % 3 - 1) * 0.042f;
                    Board(window, left - 0.016f, y, right + 0.016f, y + skew, step * (0.74f + row % 2 * 0.08f), 0.11f);
                }
                Board(window, left, -height * 0.45f, right, height * 0.42f, 0.18f, 0.18f);
                Board(window, left, height * 0.44f, right, -height * 0.43f, 0.21f, 0.22f);
            }
            Box("Boarding support", window, new Vector3(span / 2f, 0f, 0.036f),
                new Vector3(0.13f, height + 0.17f, 0.10f), trim);

            Vector3 source = window.TransformPoint(new Vector3(0.6f, 0.61f, -3.1f));
            Vector3 target = window.TransformPoint(new Vector3(-0.45f, -centerY, 5.4f));
            Spot("Cold light through existing window", source, target - source, new Color(0.41f, 0.62f, 1f), 4.4f, 13f, 47f);
        }

        private void Board(Transform parent, float left, float leftY, float right, float rightY, float width, float z)
        {
            Vector3 a = new Vector3(left, leftY, z);
            Vector3 b = new Vector3(right, rightY, z);
            Transform board = Group("Crooked boarding", parent);
            board.localPosition = (a + b) / 2f;
            board.localRotation = Quaternion.FromToRotation(Vector3.right, b - a);
            float length = Vector3.Distance(a, b);
            Box("Rough oak plank", board, Vector3.zero, new Vector3(length, width, 0.06f), wood);
            for (int i = -1; i <= 1; i += 2)
            {
                Box("Iron nail head", board, new Vector3(i * length * 0.42f, 0.023f * i, 0.033f),
                    new Vector3(0.017f, 0.017f, 0.010f), rust);
            }
        }

        private void Frame(Transform parent, float width, float height, float rail, float z, float depth)
        {
            foreach (float sign in new[] { -1f, 1f })
            {
                Box("Horizontal frame rail", parent, new Vector3(0f, sign * (height - rail) / 2f, z),
                    new Vector3(width, rail, depth), trim);
                Box("Vertical frame rail", parent, new Vector3(sign * (width - rail) / 2f, 0f, z),
                    new Vector3(rail, height - rail * 2f, depth), trim);
            }
        }

        private static float PictureHeight(int style) => 1.70f + (style % 2) * 0.14f;

        private void Picture(Transform wall, float x, int style, bool fallen)
        {
            Transform picture = Group(fallen ? "Fallen picture" : "Hung frame", wall);
            picture.localPosition = new Vector3(x, fallen ? 0.35f : PictureHeight(style), fallen ? 0.28f : 0.055f);
            picture.localRotation = Quaternion.Euler(fallen ? -21f : 0f, 0f, fallen ? -4f : (style % 3 - 1) * 8f);
            bool mirror = style % 3 == 0 && !fallen;
            Box(mirror ? "Tarnished mirror" : "Faded print", picture, new Vector3(0f, 0f, 0.012f),
                new Vector3(0.50f, 0.64f, 0.035f), mirror ? glass : enamel);
            if (!mirror)
            {
                Ball("Faded moon", picture, new Vector3(0.11f, 0.14f, 0.028f),
                    new Vector3(0.092f, 0.092f, 0.007f), plaster);
                Transform ridge = Box("Hills in faded print", picture, new Vector3(-0.10f, -0.07f, 0.033f),
                    new Vector3(0.26f, 0.18f, 0.006f), wood);
                ridge.localRotation = Quaternion.Euler(0f, 0f, 19f);
                Box("Dark foreground", picture, new Vector3(0f, -0.205f, 0.034f),
                    new Vector3(0.45f, 0.12f, 0.006f), trim);
            }
            Frame(picture, 0.57f, 0.70f, 0.055f, 0.031f, 0.055f);
        }

        private void Sconce(Transform wall, float x)
        {
            const float y = 2.48f;
            Box("Sconce wall plate", wall, new Vector3(x, y, 0.05f), new Vector3(0.15f, 0.32f, 0.095f), rust);
            Pipe("Sconce arm", wall, new Vector3(x, y, 0.06f), new Vector3(x, y - 0.09f, 0.22f), 0.032f, rust);
            Ball("Sconce amber glass", wall, new Vector3(x, y - 0.025f, 0.23f), new Vector3(0.12f, 0.19f, 0.12f), bulb);
            Box("Sconce visor", wall, new Vector3(x, y + 0.07f, 0.23f), new Vector3(0.17f, 0.05f, 0.17f), rust);
        }

        private void ElectricalBox(Transform wall, float x)
        {
            Box("Fuse box rear case", wall, new Vector3(x, 1.71f, 0.078f), new Vector3(0.35f, 0.49f, 0.16f), rust);
            Transform lid = Box("Buckled fuse box cover", wall, new Vector3(x, 1.73f, 0.168f),
                new Vector3(0.33f, 0.46f, 0.037f), enamel);
            lid.localRotation = Quaternion.Euler(0f, -10f, 3f);
            Box("Fuse box identification plate", wall, new Vector3(x, 1.80f, 0.196f),
                new Vector3(0.17f, 0.074f, 0.016f), plaster);
            for (int i = -1; i <= 1; i++)
            {
                Vector3 start = new Vector3(x + 0.092f * i, 1.94f, 0.065f);
                Vector3 elbow = start + new Vector3(0f, 0.30f + i * 0.13f, 0f);
                Pipe("Vertical conduit", wall, start, elbow, 0.035f, rust);
                Pipe("Bent conduit", wall, elbow, elbow + new Vector3(0.45f + i * 0.07f, 0.11f, 0f), 0.035f, rust);
            }
        }

        private void BuildOverhead(bool longAlongX)
        {
            bool rotated = !longAlongX;
            Transform beams = Group("Cross beams", architecture);
            Transform services = Group("Duct and rusty pipes", hanging);
            if (rotated)
            {
                beams.localRotation = Quaternion.Euler(0f, 90f, 0f);
                services.localRotation = beams.localRotation;
            }

            float length = longAlongX ? width : depth;
            float span = longAlongX ? depth : width;
            for (int i = 0; i < BeamCount; i++)
            {
                float x = Mathf.Lerp(-length / 2f, length / 2f, (i + 0.5f) / BeamCount);
                CeilingBox("Cross beam", beams, rotated, new Vector3(x, ceilingHeight - 0.18f, 0f),
                    new Vector3(0.25f, 0.36f, span), trim);
            }

            float ductZ = -span / 2f + 0.47f;
            int sections = Mathf.Max(1, Mathf.CeilToInt((length - 0.5f) / 2.25f));
            float step = (length - 0.5f) / sections;
            for (int i = 0; i < sections; i++)
            {
                float x = -length / 2f + 0.25f + (i + 0.5f) * step;
                Vector3 position = new Vector3(x, ceilingHeight - 0.54f, ductZ);
                CeilingBox("Galvanized duct section", services, rotated, position, new Vector3(step, 0.32f, 0.41f), rust);
                CeilingBox("Duct flange", services, rotated, position + Vector3.right * (step / 2f - 0.03f),
                    new Vector3(0.06f, 0.38f, 0.48f), enamel);
                if (i % 2 == 0)
                    CeilingBox("Duct hanger strap", services, rotated, new Vector3(x, ceilingHeight - 0.23f, ductZ),
                        new Vector3(0.035f, 0.46f, 0.048f), trim);
            }

            for (int i = 0; i < 2; i++)
            {
                float y = ceilingHeight - 0.91f - i * 0.20f;
                float z = -span / 2f + 0.17f + i * 0.09f;
                Vector3 start = new Vector3(-length / 2f + 0.27f, y, z);
                Vector3 end = new Vector3(length / 2f - 0.27f, y, z);
                Vector3 clearance = new Vector3(length - 0.50f, 0.19f, 0.19f);
                if (ClipsSource(services.localRotation * ((start + end) / 2f), SwapFootprint(clearance, rotated)))
                    continue;
                Pipe("Rusty water pipe", services, start, end, 0.088f, rust);
                Pipe("Pipe wall return", services, start, new Vector3(start.x, y, -span / 2f), 0.088f, rust);
                for (int joint = 1; joint <= sections; joint++)
                {
                    Vector3 center = Vector3.Lerp(start, end, joint / (sections + 1f));
                    Pipe("Pipe coupling", services, center - Vector3.right * 0.048f, center + Vector3.right * 0.048f, 0.125f, trim);
                }
            }
            Vector3 outlet = new Vector3(length / 2f - 0.40f, ceilingHeight - 0.54f, ductZ);
            if (!ClipsSource(services.localRotation * (outlet + Vector3.forward * 0.18f), new Vector3(0.48f, 0.35f, 0.48f)))
                Pipe("Round duct outlet", services, outlet, outlet + Vector3.forward * 0.36f, 0.27f, rust);

            var placed = new List<Vector2>();
            foreach (var target in FindFurniture())
            {
                if (target.isCounter)
                    CounterSign(target.bounds);
                if (placed.Count >= MaxPendantCount)
                    break;

                Vector3 position = target.bounds.center - root.position;
                position.y = Mathf.Max(Mathf.Min(PendantHeight, ceilingHeight - 0.67f), target.bounds.max.y - root.position.y + 0.65f);
                var footprint = new Vector2(position.x, position.z);
                if (position.y > ceilingHeight - 0.53f || placed.Any(other => Vector2.Distance(other, footprint) < 1.2f))
                    continue;

                var clearanceCenter = new Vector3(position.x, (position.y + ceilingHeight) / 2f, position.z);
                var clearanceSize = new Vector3(0.47f, ceilingHeight - position.y + 0.19f, 0.47f);
                if (ClipsSource(clearanceCenter, clearanceSize))
                    continue;
                Pendant(position, placed.Count);
                placed.Add(footprint);
            }
        }

        private static bool IsCounter(string name) =>
            name.Contains("counter") || name.Contains("барная стойка") ||
            name.StartsWith("barstand") || name.StartsWith("bar stand");

        private IEnumerable<(Bounds bounds, bool isCounter)> FindFurniture()
        {
            var furniture = new Dictionary<Transform, Bounds>();
            foreach (MeshRenderer renderer in sources)
            {
                Transform target = null;
                for (Transform parent = renderer.transform; parent != null; parent = parent.parent)
                {
                    string name = parent.name.ToLowerInvariant();
                    if (IsCounter(name) || (target == null && (name.Contains("table") || name.Contains("стол"))))
                        target = parent;
                }

                if (target == null)
                    continue;
                Bounds bounds = renderer.bounds;
                if (furniture.TryGetValue(target, out Bounds combined))
                {
                    combined.Encapsulate(bounds);
                    bounds = combined;
                }
                furniture[target] = bounds;
            }

            foreach (var item in furniture.OrderByDescending(item => IsCounter(item.Key.name.ToLowerInvariant()))
                         .ThenByDescending(item => item.Value.size.x * item.Value.size.z)
                         .ThenBy(item => item.Value.center.x).ThenBy(item => item.Value.center.z))
                yield return (item.Value, IsCounter(item.Key.name.ToLowerInvariant()));
        }

        private void CounterSign(Bounds counter)
        {
            Vector3 center = counter.center - root.position;
            float y = Mathf.Max(3.12f, counter.max.y - root.position.y + 0.43f);
            if (y >= ceilingHeight - 0.34f)
                return;

            // На ближайшей стене вывеска остаётся над уровнем проёмов.
            bool wallAlongZ = width / 2f - Mathf.Abs(center.x) < depth / 2f - Mathf.Abs(center.z);
            float sign = (wallAlongZ ? center.x : center.z) >= 0f ? 1f : -1f;
            Vector3 inward = wallAlongZ ? -Vector3.right * sign : -Vector3.forward * sign;
            float half = (wallAlongZ ? width : depth) / 2f;
            float along = (wallAlongZ ? depth : width) / 2f;
            Vector3 position = -inward * (half - 0.175f) + Vector3.up * y;
            if (wallAlongZ)
                position.z = Mathf.Clamp(center.z, -along + 0.70f, along - 0.70f);
            else
                position.x = Mathf.Clamp(center.x, -along + 0.70f, along - 0.70f);
            if (ClipsSource(position, SwapFootprint(new Vector3(1.29f, 0.44f, 0.12f), wallAlongZ)))
                return;
            Transform plaque = At("Bar enamel sign", details, position, inward);
            Box("Enamel backing", plaque, Vector3.zero, new Vector3(1.24f, 0.39f, 0.053f), enamel);
            Frame(plaque, 1.27f, 0.42f, 0.035f, 0.027f, 0.033f);
            Transform inscription = Group("Sign lettering", plaque);
            inscription.localPosition = new Vector3(0f, 0f, 0.048f);
            inscription.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var label = inscription.gameObject.AddComponent<TextMesh>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            inscription.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.text = "LAST CALL";
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontStyle = FontStyle.Bold;
            label.fontSize = 80;
            label.characterSize = 0.025f;
            label.color = new Color(0.68f, 0.59f, 0.43f);
        }

        private void Pendant(Vector3 position, int index)
        {
            Transform fixture = Group($"Pendant {index + 1}", hanging);
            fixture.localPosition = position;
            if (index < TiltedPendantCount)
                fixture.localRotation = Quaternion.Euler(index % 2 == 0 ? 7f : -8f, 0f, -5f);

            Transform cone = Group("Open conical shade", fixture);
            cone.gameObject.AddComponent<MeshFilter>().sharedMesh = shade;
            cone.gameObject.AddComponent<MeshRenderer>().sharedMaterial = rust;
            Ball("Pendant bulb", fixture, new Vector3(0f, 0.038f, 0f), Vector3.one * 0.092f, bulb);
            var socket = new Vector3(position.x, ceilingHeight - 0.027f, position.z);
            Pipe("Pendant cable", hanging, socket, position + fixture.localRotation * new Vector3(0f, 0.255f, 0f), 0.019f, trim);
            Box("Ceiling cable socket", hanging, socket, new Vector3(0.135f, 0.059f, 0.135f), rust);
            Spot($"Warm pendant light {index + 1}", fixture.TransformPoint(new Vector3(0f, 0.012f, 0f)),
                -fixture.up, new Color(1f, 0.62f, 0.33f), 1.75f, 4.25f, 67f);
        }

        private void Spot(string name, Vector3 position, Vector3 direction, Color color, float intensity, float range, float angle)
        {
            Transform lamp = Group(name, lighting);
            lamp.SetPositionAndRotation(position, Quaternion.FromToRotation(Vector3.forward, direction));
            var light = lamp.gameObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.lightmapBakeType = LightmapBakeType.Realtime;
            light.renderMode = LightRenderMode.ForcePixel;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = angle;
            light.innerSpotAngle = angle * 0.68f;
            light.shadows = LightShadows.Soft;
            light.shadowBias = 0.025f;
            light.shadowNormalBias = 0.12f;
            light.shadowNearPlane = 0.045f;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset)
            {
                var settings = new SerializedObject(light.GetUniversalAdditionalLightData());
                SerializedProperty tier = settings.FindProperty("m_AdditionalLightsShadowResolutionTier");
                if (tier != null)
                {
                    tier.intValue = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private bool ClipsSource(Vector3 center, Vector3 size)
        {
            var bounds = new Bounds(center + root.position, size);
            return sourceBounds.Any(source => source.Intersects(bounds));
        }

        private void CeilingBox(string name, Transform parent, bool rotated, Vector3 position, Vector3 size, Material material)
        {
            if (!ClipsSource(parent.localRotation * position, SwapFootprint(size, rotated)))
                Box(name, parent, position, size, material);
        }

        private static Vector3 SwapFootprint(Vector3 size, bool rotated) =>
            rotated ? new Vector3(size.z, size.y, size.x) : size;

        private Material Finish(string name, Color color, float metallic, float smoothness, Texture texture = null)
        {
            var material = new Material(shader) { name = name, color = color, mainTexture = texture };
            resources.Add(material);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat(material.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", smoothness);
            return material;
        }

        private Texture2D MakePatina(string name, bool grain)
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float v = (float)y / size;
                    float broad = Mathf.PerlinNoise(14f + u * 3.3f, 27f + v * 4.2f);
                    float fine = grain
                        ? Mathf.PerlinNoise(5f + u * 3.9f + broad * 0.28f, 13f + v * 77f)
                        : Mathf.PerlinNoise(11f + u * 51f, 17f + v * 49f);
                    float wear = Mathf.Clamp01((broad * 0.69f + fine * 0.31f - 0.23f) * 1.65f);
                    pixels[y * size + x] = (Color32)Color.Lerp(new Color(0.44f, 0.42f, 0.39f), Color.white, wear);
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Mirror,
                anisoLevel = 4
            };
            resources.Add(texture);
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private Mesh MakeShade()
        {
            const int segments = 24;
            var vertices = new Vector3[(segments + 1) * 4];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 24];
            float[] radius = { 0.212f, 0.065f, 0.054f, 0.200f };
            float[] height = { 0f, 0.26f, 0.26f, 0f };
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * 2f * Mathf.PI / segments;
                for (int ring = 0; ring < 4; ring++)
                {
                    int a = i * 4 + ring;
                    vertices[a] = new Vector3(Mathf.Cos(angle) * radius[ring], height[ring], Mathf.Sin(angle) * radius[ring]);
                    uv[a] = new Vector2((float)i / segments, ring / 3f);
                    if (i == segments)
                        continue;

                    int b = i * 4 + (ring + 1) % 4;
                    int triangle = a * 6;
                    triangles[triangle] = a;
                    triangles[triangle + 1] = b;
                    triangles[triangle + 2] = a + 4;
                    triangles[triangle + 3] = b;
                    triangles[triangle + 4] = b + 4;
                    triangles[triangle + 5] = a + 4;
                }
            }

            var mesh = new Mesh { name = "Spun steel pendant shade", vertices = vertices, uv = uv, triangles = triangles };
            resources.Add(mesh);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Transform At(string name, Transform parent, Vector3 localPosition, Vector3 inward)
        {
            Transform item = Group(name, parent);
            item.localPosition = localPosition;
            item.localRotation = Quaternion.LookRotation(inward);
            return item;
        }

        private static Transform Group(string name, Transform parent)
        {
            Transform item = new GameObject(name).transform;
            item.SetParent(parent, false);
            return item;
        }

        private static Transform Box(string name, Transform parent, Vector3 position, Vector3 size, Material material) =>
            Primitive(PrimitiveType.Cube, name, parent, position, size, material);

        private static Transform Ball(string name, Transform parent, Vector3 position, Vector3 size, Material material) =>
            Primitive(PrimitiveType.Sphere, name, parent, position, size, material);

        private static void Pipe(string name, Transform parent, Vector3 start, Vector3 end, float diameter, Material material)
        {
            Vector3 direction = end - start;
            if (direction.sqrMagnitude < 0.000001f)
                return;
            Transform pipe = Primitive(PrimitiveType.Cylinder, name, parent, (start + end) / 2f,
                new Vector3(diameter, direction.magnitude / 2f, diameter), material);
            pipe.localRotation = Quaternion.FromToRotation(Vector3.up, direction);
        }

        private static Transform Primitive(PrimitiveType shape, string name, Transform parent, Vector3 position,
            Vector3 size, Material material)
        {
            GameObject item = GameObject.CreatePrimitive(shape);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = size;
            item.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.DestroyImmediate(item.GetComponent<Collider>());
            return item.transform;
        }
    }
}
