using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BarGuestLayout
{
    private const string LayoutName = "Guest seating layout";
    private const string UndoName = "Arrange bar guest seating";
    private const float CushionHeight = 0.51f;
    private const float TableHeight = 0.84f;
    private const float SeatOffset = 0.88f;

    // Координаты относительно середины существующего зала. Между рядами остаётся сквозной проход.
    private static readonly Vector2[] Tables =
    {
        new Vector2(0.52f, -6.74f),
        new Vector2(0.52f, -2.88f),
        new Vector2(7.62f, -6.93f),
        new Vector2(7.62f, -3.17f),
        new Vector2(7.62f, 5.05f)
    };

    [MenuItem("Tools/Bar/Arrange Guest Seating")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene scene = SceneManager.GetActiveScene();
        Transform building = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Map Buildings")?
            .transform.Find("Main Built");
        Transform interior = building?.Find("Interior (main built)");
        Transform shell = scene.GetRootGameObjects().FirstOrDefault(root => root.name == "Bar_Environment_Shell")?.transform;
        Transform oldVisuals = shell?.Find("Wall_Details/Visitor furniture");
        CustomerSpawner spawner = interior?.Find("Night Shift Bar/Cocktail station")?.GetComponent<CustomerSpawner>();
        if (interior == null || oldVisuals == null || spawner == null)
        {
            Debug.LogWarning("Не удалось найти текущую мебель или маршруты посетителей в BarScene.");
            return;
        }
        if (interior.Find(LayoutName) != null)
        {
            Debug.Log("Расстановка для посетителей уже применена.");
            return;
        }

        Material[] palette = shell.GetComponentsInChildren<MeshRenderer>(true)
            .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct().ToArray();
        Material walnut = FindMaterial(palette, "Worn dark oak");
        Material trim = FindMaterial(palette, "Darkened oak trim");
        Material brass = FindMaterial(palette, "Rubbed brass inlay");
        Material leather = FindMaterial(palette, "Worn oxblood upholstery");
        if (walnut == null || trim == null || brass == null || leather == null)
        {
            Debug.LogWarning("Для мебели не найдена палитра текущего интерьера.");
            return;
        }

        var chairMaterials = new[] { trim, walnut, leather, brass };
        var tableMaterials = new[] { trim, walnut, brass };
        var models = new List<Mesh>();
        Transform layout = NewGroup(LayoutName, interior);
        layout.SetPositionAndRotation(shell.position, Quaternion.identity);
        layout.localScale = new Vector3(1f / interior.lossyScale.x, 1f / interior.lossyScale.y, 1f / interior.lossyScale.z);
        Undo.IncrementCurrentGroup();
        int operation = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        bool registered = false;
        try
        {
            Mesh box = PrimitiveMesh(PrimitiveType.Cube);
            Mesh drum = PrimitiveMesh(PrimitiveType.Cylinder);
            Mesh tack = PrimitiveMesh(PrimitiveType.Sphere);
            Mesh tableModel = MakeTable(box, drum);
            models.Add(tableModel);
            Mesh chairModel = MakeChair(box, drum, tack);
            models.Add(chairModel);
            var seats = new List<CustomerSpawner.LoungeSeat>(Tables.Length * 2);
            var destinations = new List<Transform>();
            for (int index = 0; index < Tables.Length; index++)
            {
                Vector2 center = Tables[index];
                Transform group = NewGroup($"Table {index + 1:00} · two seats", layout);
                group.localPosition = new Vector3(center.x, 0f, center.y);

                Transform table = NewGroup("Walnut cocktail table", group);
                AddLitModel(table, tableModel, tableMaterials);
                BoxCollider glassSurface = AddBoxCollider(table,
                    new Vector3(0f, TableHeight - .035f, 0f), new Vector3(1.08f, .07f, .92f));
                AddBoxCollider(table, new Vector3(0f, .36f, 0f), new Vector3(.37f, .72f, .37f));
                destinations.Add(table);

                for (int side = -1; side <= 1; side += 2)
                {
                    Transform chair = NewGroup(side < 0 ? "South chair" : "North chair", group);
                    chair.localPosition = new Vector3(0f, 0f, side * SeatOffset);
                    chair.localRotation = side > 0 ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
                    MeshRenderer renderer = AddLitModel(chair, chairModel, chairMaterials);
                    AddBoxCollider(chair, new Vector3(0f, .26f, .01f), new Vector3(.61f, .52f, .55f));
                    AddBoxCollider(chair, new Vector3(0f, .75f, -.285f), new Vector3(.60f, .50f, .13f));

                    Transform anchor = NewGroup("Seated pose", chair);
                    anchor.localPosition = new Vector3(0f, .025f, -.075f);
                    Transform approach = NewGroup(side < 0 ? "South approach" : "North approach", group);
                    float aisleSide = center.x < 4f ? 1f : -1f;
                    approach.localPosition = new Vector3(aisleSide * 1.28f, .025f, side * SeatOffset);
                    seats.Add(new CustomerSpawner.LoungeSeat
                    {
                        anchor = anchor, chair = renderer, seatHeight = CushionHeight - .025f,
                        approach = approach, conversationTable = group, glassSurface = glassSurface
                    });
                }
            }

            Undo.RegisterCreatedObjectUndo(layout.gameObject, UndoName);
            registered = true;
            Undo.RecordObject(spawner, UndoName);
            spawner.loungeSpots = seats.ToArray();
            PrefabUtility.RecordPrefabInstancePropertyModifications(spawner);

            Deactivate(oldVisuals.gameObject);
            foreach (Transform child in interior)
            {
                if (IsFormerSeating(child.name))
                    Deactivate(child.gameObject);
            }
            PlaceExistingFrames(interior, destinations);
            Undo.CollapseUndoOperations(operation);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = layout.gameObject;
        }
        catch (Exception exception)
        {
            if (registered)
                Undo.RevertAllDownToGroup(operation);
            else
                Object.DestroyImmediate(layout.gameObject);
            foreach (Mesh mesh in models)
                Object.DestroyImmediate(mesh);
            Debug.LogException(exception);
        }
    }

    private static bool IsFormerSeating(string name) =>
        name.StartsWith("fourh people's place", StringComparison.Ordinal) ||
        name.StartsWith("Table.005", StringComparison.Ordinal) ||
        name.StartsWith("Chair.011", StringComparison.Ordinal) ||
        name == "Cafe sofa (3)";

    private static Material FindMaterial(IEnumerable<Material> palette, string name) =>
        palette.FirstOrDefault(material => material.name == name);

    private static void Deactivate(GameObject item)
    {
        Undo.RecordObject(item, UndoName);
        item.SetActive(false);
        PrefabUtility.RecordPrefabInstancePropertyModifications(item);
    }

    private static void PlaceExistingFrames(Transform interior, List<Transform> tables)
    {
        // Два существующих портрета стояли на прежних столах. Переносим их вместе с мебелью.
        var used = new HashSet<Transform>();
        foreach (Transform item in interior)
        {
            if (!item.name.StartsWith("SM_LPI_Decor_PhotoFrame_01", StringComparison.Ordinal) ||
                !item.gameObject.activeInHierarchy)
                continue;
            Renderer[] renderers = item.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                continue;
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
                bounds.Encapsulate(renderer.bounds);
            Transform destination = tables.Where(table => !used.Contains(table))
                .OrderBy(table => (table.position - bounds.center).sqrMagnitude).FirstOrDefault();
            if (destination == null)
                break;

            Vector3 place = destination.position + new Vector3(.21f, TableHeight + .002f, 0f);
            Undo.RecordObject(item, UndoName);
            item.position += new Vector3(place.x - bounds.center.x, place.y - bounds.min.y, place.z - bounds.center.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            used.Add(destination);
        }
    }

    private static Mesh MakeTable(Mesh box, Mesh drum)
    {
        var model = new FurnitureModel(3);
        // Низкая ореховая столешница, тонкий кант и чугунное основание.
        model.Add(1, drum, new Vector3(0f, TableHeight - .028f, 0f), new Vector3(1.10f, .028f, .94f));
        model.Add(2, drum, new Vector3(0f, TableHeight - .060f, 0f), new Vector3(1.087f, .009f, .927f));
        model.Add(0, drum, new Vector3(0f, TableHeight - .092f, 0f), new Vector3(.99f, .025f, .83f));
        model.Add(0, drum, new Vector3(0f, .042f, 0f), new Vector3(.57f, .042f, .57f));
        model.Add(0, drum, new Vector3(0f, .39f, 0f), new Vector3(.22f, .35f, .22f));
        model.Add(2, drum, new Vector3(0f, .127f, 0f), new Vector3(.253f, .015f, .253f));
        for (int side = -1; side <= 1; side += 2)
        {
            model.Add(0, box, new Vector3(side * .198f, .065f, 0f), new Vector3(.092f, .115f, .57f));
            model.Add(0, box, new Vector3(0f, .065f, side * .198f), new Vector3(.57f, .115f, .092f));
        }
        return model.Finish("Oval cocktail table");
    }

    private static Mesh MakeChair(Mesh box, Mesh drum, Mesh tack)
    {
        var model = new FurnitureModel(4);
        model.Add(0, box, new Vector3(0f, .425f, .017f), new Vector3(.63f, .092f, .56f));
        model.Add(2, box, new Vector3(0f, .474f, .018f), new Vector3(.58f, .072f, .51f));
        model.Add(1, box, new Vector3(0f, .765f, -.273f), new Vector3(.62f, .48f, .088f), Quaternion.Euler(-8f, 0f, 0f));
        model.Add(2, box, new Vector3(0f, .782f, -.214f), new Vector3(.515f, .331f, .073f), Quaternion.Euler(-8f, 0f, 0f));
        for (int side = -1; side <= 1; side += 2)
        {
            for (int end = -1; end <= 1; end += 2)
            {
                Vector3 foot = new Vector3(side * .252f, .035f, end * .228f);
                Vector3 joint = new Vector3(side * .214f, .443f, end * .187f);
                Vector3 axis = joint - foot;
                model.Add(1, drum, (foot + joint) / 2f, new Vector3(.075f, axis.magnitude / 2f, .075f),
                    Quaternion.FromToRotation(Vector3.up, axis));
                model.Add(3, drum, foot, new Vector3(.079f, .025f, .079f), Quaternion.FromToRotation(Vector3.up, axis));
            }
            model.Add(1, box, new Vector3(side * .295f, .588f, -.045f), new Vector3(.070f, .055f, .43f));
            model.Add(1, box, new Vector3(side * .295f, .510f, .129f), new Vector3(.055f, .171f, .054f));
            for (int stud = 0; stud < 4; stud++)
                model.Add(3, tack, new Vector3(side * .275f, .662f + stud * .068f, -.203f - stud * .009f), Vector3.one * .020f);
        }
        return model.Finish("Upholstered social chair");
    }

    private static Transform NewGroup(string name, Transform parent)
    {
        Transform result = new GameObject(name).transform;
        result.SetParent(parent, false);
        return result;
    }

    private static Mesh PrimitiveMesh(PrimitiveType kind)
    {
        GameObject primitive = GameObject.CreatePrimitive(kind);
        Mesh mesh = primitive.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(primitive);
        return mesh;
    }

    private static MeshRenderer AddLitModel(Transform item, Mesh model, Material[] materials)
    {
        item.gameObject.AddComponent<MeshFilter>().sharedMesh = model;
        var renderer = item.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        GameObjectUtility.SetStaticEditorFlags(item.gameObject,
            StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccludeeStatic);
        renderer.receiveGI = ReceiveGI.Lightmaps;
        return renderer;
    }

    private static BoxCollider AddBoxCollider(Transform item, Vector3 center, Vector3 size)
    {
        var collider = item.gameObject.AddComponent<BoxCollider>();
        collider.center = center;
        collider.size = size;
        return collider;
    }

    private sealed class FurnitureModel
    {
        private readonly List<CombineInstance>[] finishes;

        public FurnitureModel(int materialCount)
        {
            finishes = Enumerable.Range(0, materialCount).Select(_ => new List<CombineInstance>()).ToArray();
        }

        public void Add(int material, Mesh mesh, Vector3 position, Vector3 scale, Quaternion? rotation = null)
        {
            finishes[material].Add(new CombineInstance
            {
                mesh = mesh,
                transform = Matrix4x4.TRS(position, rotation ?? Quaternion.identity, scale)
            });
        }

        public Mesh Finish(string name)
        {
            var result = new Mesh { name = name };
            var submeshes = new CombineInstance[finishes.Length];
            try
            {
                for (int i = 0; i < finishes.Length; i++)
                {
                    var batch = new Mesh();
                    submeshes[i] = new CombineInstance { mesh = batch };
                    batch.CombineMeshes(finishes[i].ToArray(), mergeSubMeshes: true);
                }
                result.CombineMeshes(submeshes, mergeSubMeshes: false, useMatrices: false);
                result.RecalculateBounds();
                Unwrapping.GenerateSecondaryUVSet(result);
                return result;
            }
            catch
            {
                Object.DestroyImmediate(result);
                throw;
            }
            finally
            {
                foreach (CombineInstance submesh in submeshes)
                    if (submesh.mesh != null)
                        Object.DestroyImmediate(submesh.mesh);
            }
        }
    }
}
