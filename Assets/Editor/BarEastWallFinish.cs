using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BarEastWallFinish
{
    private const string GroupName = "East lounge timber bays";
    private const string UndoName = "Recompose east lounge wall";

    [MenuItem("Tools/Bar/Recompose East Lounge Wall")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            return;

        Scene scene = SceneManager.GetActiveScene();
        GameObject[] roots = scene.GetRootGameObjects();
        Transform shell = roots.FirstOrDefault(item => item.name == "Bar_Environment_Shell")?.transform;
        Transform wall = shell?.Find("Walls_And_Ceiling/Wall 4 trim");
        Transform decor = shell?.Find("Wall_Details/Wall 4");
        Transform windowParent = shell?.Find("Walls_And_Ceiling/East wall awning windows");
        Transform poster = roots.FirstOrDefault(item => item.name == "Map Buildings")?
            .transform.Find("Main Built/Interior (main built)/After Midnight - Live Jazz");
        Transform rail = wall?.Find("Projecting chair rail");
        Material wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Visuals/NightBar/Smoked walnut.mat");
        if (wall == null || decor == null || rail == null || windowParent == null || wood == null || wall.Find(GroupName) != null)
            return;

        Transform[] windows = windowParent.Cast<Transform>().Where(item => item.name == "Recessed service window")
            .OrderBy(item => wall.InverseTransformPoint(item.position).x).ToArray();
        if (windows.Length != 2)
            return;

        float first = wall.InverseTransformPoint(windows[0].position).x;
        float last = wall.InverseTransformPoint(windows[1].position).x;
        float halfSpan = rail.localScale.x / 2f;
        float bayHalf = Mathf.Min((last - first) * .235f, halfSpan - Mathf.Max(Mathf.Abs(first), Mathf.Abs(last)) - .62f);
        if (bayHalf < 1.35f)
            return;

        const float corniceY = 4.15f;
        const float baseY = 1.13f;
        var exposedWood = new Material(wood)
        {
            name = "Worn walnut moulding",
            color = wood.color * new Color(1.42f, 1.28f, 1.12f, 1f)
        };
        var positions = new[] { -halfSpan, first - bayHalf, first + bayHalf, last - bayHalf, last + bayHalf, halfSpan };
        Transform bays = new GameObject(GroupName).transform;
        bays.SetParent(wall, false);
        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);

        bool registered = false;
        try
        {
            for (int i = 0; i < positions.Length - 1; i++)
            {
                float length = positions[i + 1] - positions[i];
                float center = (positions[i] + positions[i + 1]) / 2f;
                TrimBox(bays, "Continuous walnut cornice", new Vector3(center, corniceY, .080f),
                    new Vector3(length, .166f, .177f), wood);
                TrimBox(bays, "Cornice lower bead", new Vector3(center, corniceY - .085f, .095f),
                    new Vector3(length, .033f, .183f), exposedWood);
            }

            for (int i = 1; i < positions.Length - 1; i++)
            {
                float x = positions[i];
                float h = corniceY - baseY;
                TrimBox(bays, "Bay stile", new Vector3(x, baseY + h * .5f, .042f),
                    new Vector3(.164f, h, .102f), wood);
                TrimBox(bays, "Raised stile bead", new Vector3(x - .053f, baseY + h * .5f, .089f),
                    new Vector3(.020f, h - .28f, .027f), exposedWood);
                TrimBox(bays, "Stile foot", new Vector3(x, baseY + .075f, .073f),
                    new Vector3(.217f, .15f, .147f), wood);
                TrimBox(bays, "Stile head", new Vector3(x, corniceY - .12f, .074f),
                    new Vector3(.219f, .14f, .152f), wood);
            }

            foreach (Transform window in windows)
            {
                MeshRenderer upperFrame = window.Cast<Transform>()
                    .Where(piece => piece.name == "Horizontal frame rail")
                    .OrderByDescending(piece => piece.position.y).Select(piece => piece.GetComponent<MeshRenderer>())
                    .FirstOrDefault(piece => piece && piece.transform.localPosition.z >= 0f);
                if (upperFrame == null)
                    continue;

                Vector3 center = wall.InverseTransformPoint(upperFrame.bounds.center);
                float top = wall.InverseTransformPoint(new Vector3(upperFrame.bounds.center.x,
                    upperFrame.bounds.max.y, upperFrame.bounds.center.z)).y;
                TrimBox(bays, "Window head moulding", new Vector3(center.x, top + .038f, .069f),
                    new Vector3(upperFrame.bounds.size.z + .20f, .075f, .172f), wood);
                TrimBox(bays, "Window head worn edge", new Vector3(center.x, top + .009f, .140f),
                    new Vector3(upperFrame.bounds.size.z + .22f, .028f, .050f), exposedWood);
            }

            Undo.RegisterCreatedObjectUndo(bays.gameObject, UndoName);
            registered = true;
            Hide(poster);

            foreach (Transform fixture in decor)
            {
                if (!fixture.name.StartsWith("Frosted bulkhead lamp", StringComparison.Ordinal) ||
                    !fixture.gameObject.activeSelf)
                    continue;
                Hide(FindLampPoint(shell, decor, fixture));
                Hide(fixture);
            }

            AlignSmallSconces(shell, decor, (first + last) / 2f);
            Undo.CollapseUndoOperations(undo);
            EditorSceneManager.MarkSceneDirty(scene);
        }
        catch (Exception exception)
        {
            if (registered)
                Undo.RevertAllDownToGroup(undo);
            else
                Object.DestroyImmediate(bays.gameObject);
            Object.DestroyImmediate(exposedWood);
            Debug.LogException(exception);
        }
    }

    private static Transform FindLampPoint(Transform shell, Transform wall, Transform fixture)
    {
        Vector3 center = fixture.localPosition;
        return shell.GetComponentsInChildren<Light>().Where(light => light.type == LightType.Point && light.enabled &&
                !light.transform.IsChildOf(fixture) &&
                !light.transform.parent.name.StartsWith("Sconce amber glass", StringComparison.Ordinal))
            .Where(light =>
            {
                Vector3 point = wall.InverseTransformPoint(light.transform.position) - center;
                return Mathf.Abs(point.x) < .21f && Mathf.Abs(point.y) < .25f && point.z >= 0f && point.z < .65f;
            })
            .OrderBy(light => (light.transform.position - fixture.position).sqrMagnitude)
            .Select(light => light.transform).FirstOrDefault();
    }

    private static void AlignSmallSconces(Transform shell, Transform wall, float midpoint)
    {
        string[] parts = { "Sconce wall plate", "Sconce arm", "Sconce visor" };
        Transform[] end = parts.Select(wall.Find).ToArray();
        Transform[] middle = parts.Select(name => wall.Find(name + " (1)")).ToArray();
        if (end.Any(item => item == null) || middle.Any(item => item == null))
            return;

        Transform[] globes = shell.GetComponentsInChildren<Transform>()
            .Where(item => item.name.StartsWith("Sconce amber glass", StringComparison.Ordinal) && item.GetComponentInChildren<Light>())
            .Where(item => Mathf.Abs(wall.InverseTransformPoint(item.position).z) < .75f).ToArray();
        Transform endGlobe = FindGlobeNear(wall, globes, end[0]);
        Transform middleGlobe = FindGlobeNear(wall, globes, middle[0]);
        if (endGlobe == null || middleGlobe == null || endGlobe == middleGlobe)
            return;

        float offset = 2f * (midpoint - end[0].localPosition.x);
        for (int i = 0; i < parts.Length; i++)
            Move(middle[i], wall.TransformPoint(end[i].localPosition + Vector3.right * offset));
        Vector3 globe = wall.InverseTransformPoint(endGlobe.position);
        Move(middleGlobe, wall.TransformPoint(globe + Vector3.right * offset));
    }

    private static Transform FindGlobeNear(Transform wall, Transform[] globes, Transform plate) =>
        globes.Where(globe => Mathf.Abs(wall.InverseTransformPoint(globe.position).x - plate.localPosition.x) < .35f)
            .OrderBy(globe => (globe.position - plate.position).sqrMagnitude).FirstOrDefault();

    private static void Move(Transform item, Vector3 position)
    {
        Undo.RecordObject(item, UndoName);
        item.position = position;
        PrefabUtility.RecordPrefabInstancePropertyModifications(item);
    }

    private static void Hide(Transform item)
    {
        if (item == null || !item.gameObject.activeSelf)
            return;
        Undo.RecordObject(item.gameObject, UndoName);
        item.gameObject.SetActive(false);
        PrefabUtility.RecordPrefabInstancePropertyModifications(item.gameObject);
    }

    private static void TrimBox(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cube);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.localPosition = position;
        item.transform.localScale = size;
        item.GetComponent<MeshRenderer>().sharedMaterial = material;
        Object.DestroyImmediate(item.GetComponent<Collider>());
        GameObjectUtility.SetStaticEditorFlags(item, StaticEditorFlags.ContributeGI);
    }
}
