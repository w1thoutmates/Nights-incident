using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class HorrorBarDecorator
{
    private const string WallLampName = "Frosted bulkhead lamp";
    private const string ReplaceFramesUndo = "Replace horror bar wall frames";
    private const float WallLampHeight = 2.02f;
    private static readonly float[][] WallLampTargets =
    {
        Array.Empty<float>(),
        new[] { -.428f, .143f },
        new[] { -.286f },
        new[] { -.428f }
    };

    [MenuItem("Tools/Bar/Replace Dark Wall Frames")]
    public static void ReplaceDarkWallFrames()
    {
        if (!CanDecorateScene())
            return;
        Scene scene = SceneManager.GetActiveScene();
        Transform walls = scene.GetRootGameObjects().FirstOrDefault(item => item.name == ShellName)?
            .transform.Find("Wall_Details");
        if (walls == null)
            return;

        var frames = new List<Transform>();
        var mounts = new List<(Transform wall, float x)>();
        for (int i = 0; i < WallLampTargets.Length; i++)
        {
            Transform wall = walls.Find($"Wall {i + 1}");
            if (wall == null)
                continue;
            Transform[] wallFrames = wall.Cast<Transform>().Where(item => item.name == "Hung frame").ToArray();
            if (wallFrames.Length == 0)
                continue;

            frames.AddRange(wallFrames);
            // Привязываемся к местам самих рамок и не перемещаем существующие объекты.
            float nominalSpan = Mathf.Abs(wall.forward.x) > .5f ? 19.30f : 19.39f;
            foreach (float x in PickWallLampSlots(i, nominalSpan, wallFrames.Select(frame => frame.localPosition.x)))
                mounts.Add((wall, x));
        }

        if (frames.Count == 0)
            return;

        Shader shader = frames.SelectMany(frame => frame.GetComponentsInChildren<MeshRenderer>(true))
            .SelectMany(renderer => renderer.sharedMaterials).FirstOrDefault(material => material != null)?.shader;
        if (shader == null || mounts.Count == 0)
        {
            Debug.LogWarning("Horror Bar: не найдены крепления или материалы для замены настенных рамок.");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(ReplaceFramesUndo);
        var resources = new List<Object>();
        try
        {
            var parts = new WallLampParts(shader, resources);
            foreach (var mount in mounts)
            {
                Transform lamp = parts.Place(mount.wall, mount.x);
                Undo.RegisterCreatedObjectUndo(lamp.gameObject, ReplaceFramesUndo);
            }

            foreach (Transform frame in frames)
                Undo.DestroyObjectImmediate(frame.gameObject);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
        }
        catch (Exception exception)
        {
            Undo.RevertAllDownToGroup(group);
            for (int i = resources.Count - 1; i >= 0; i--)
                Object.DestroyImmediate(resources[i]);
            Debug.LogException(exception);
        }
    }

    private static List<float> PickWallLampSlots(int wall, float span, IEnumerable<float> slots)
    {
        var candidates = slots.ToList();
        var chosen = new List<float>();
        foreach (float target in WallLampTargets[wall])
        {
            if (candidates.Count == 0)
                break;
            float slot = candidates.OrderBy(x => Mathf.Abs(x - target * span)).First();
            candidates.Remove(slot);
            chosen.Add(slot);
        }
        return chosen;
    }

    private sealed class WallLampParts
    {
        private readonly Mesh capsule;
        private readonly Material housing;
        private readonly Material lens;

        public WallLampParts(Shader shader, List<Object> resources)
        {
            capsule = CreateCapsule();
            resources.Add(capsule);
            housing = new Material(shader) { name = "Oxidized bulkhead housing", color = new Color(.27f, .205f, .153f) };
            resources.Add(housing);
            housing.SetFloat("_Metallic", .42f);
            housing.SetFloat(housing.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", .27f);
            lens = new Material(shader) { name = "Frosted amber bulkhead glass", color = new Color(.72f, .53f, .35f) };
            resources.Add(lens);
            // Светится само стекло. Световые карты и баланс света в зале сохраняются.
            lens.EnableKeyword("_EMISSION");
            lens.SetColor("_EmissionColor", new Color(1.02f, .63f, .34f));
            lens.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        public Transform Place(Transform wall, float x)
        {
            Transform lamp = NewPart(WallLampName, wall);
            try
            {
                lamp.localPosition = new Vector3(x, WallLampHeight, .024f);
                AddCapsule("Cast metal backplate", lamp, .040f, new Vector3(.39f, .35f, .13f), housing);
                AddCapsule("Frosted glass", lamp, .112f, new Vector3(.295f, .278f, .10f), lens);
                for (int i = -1; i <= 1; i++)
                {
                    float y = i * .112f;
                    Vector3 left = new Vector3(-.16f, y, .109f);
                    Vector3 middle = new Vector3(0f, y, .179f);
                    Vector3 right = new Vector3(.16f, y, .109f);
                    AddGuard(lamp, left, middle, housing);
                    AddGuard(lamp, middle, right, housing);
                }
                return lamp;
            }
            catch
            {
                Object.DestroyImmediate(lamp.gameObject);
                throw;
            }
        }

        private void AddCapsule(string name, Transform parent, float depth, Vector3 scale, Material material)
        {
            Transform item = NewPart(name, parent);
            item.localPosition = Vector3.forward * depth;
            item.localScale = scale;
            item.gameObject.AddComponent<MeshFilter>().sharedMesh = capsule;
            MeshRenderer renderer = item.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void AddGuard(Transform parent, Vector3 start, Vector3 end, Material material)
        {
            GameObject guard = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            guard.name = "Cast guard rib";
            guard.transform.SetParent(parent, false);
            guard.transform.localPosition = (start + end) * .5f;
            guard.transform.localRotation = Quaternion.FromToRotation(Vector3.up, end - start);
            guard.transform.localScale = new Vector3(.024f, Vector3.Distance(start, end) * .5f + .006f, .024f);
            Object.DestroyImmediate(guard.GetComponent<Collider>());
            MeshRenderer renderer = guard.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Transform NewPart(string name, Transform parent)
        {
            Transform part = new GameObject(name).transform;
            part.SetParent(parent, false);
            return part;
        }

        private static Mesh CreateCapsule()
        {
            const int arcSteps = 10;
            const int count = (arcSteps + 1) * 2;
            var outline = new Vector2[count];
            for (int half = 0; half < 2; half++)
            {
                for (int step = 0; step <= arcSteps; step++)
                {
                    float angle = Mathf.PI * (half + (float)step / arcSteps);
                    outline[half * (arcSteps + 1) + step] =
                        new Vector2(.5f * Mathf.Cos(angle), .5f * Mathf.Sin(angle) + (half == 0 ? .30f : -.30f));
                }
            }

            float[] ringSize = { .87f, 1f, 1f, .83f };
            float[] depth = { -.5f, -.28f, .24f, .5f };
            var vertices = new Vector3[ringSize.Length * count + 2];
            var triangles = new List<int>(24 * count);
            for (int ring = 0; ring < ringSize.Length; ring++)
            {
                for (int i = 0; i < count; i++)
                {
                    int a = ring * count + i;
                    int b = ring * count + (i + 1) % count;
                    Vector2 point = outline[i] * ringSize[ring];
                    vertices[a] = new Vector3(point.x, point.y, depth[ring]);
                    if (ring < ringSize.Length - 1)
                    {
                        triangles.Add(a);
                        triangles.Add(b);
                        triangles.Add(b + count);
                        triangles.Add(a);
                        triangles.Add(b + count);
                        triangles.Add(a + count);
                    }
                    if (ring == 0 || ring == ringSize.Length - 1)
                    {
                        int center = vertices.Length - (ring == 0 ? 2 : 1);
                        vertices[center] = new Vector3(0f, 0f, depth[ring]);
                        triangles.Add(center);
                        triangles.Add(ring == 0 ? b : a);
                        triangles.Add(ring == 0 ? a : b);
                    }
                }
            }

            var mesh = new Mesh { name = "Beveled oval bulkhead shell", vertices = vertices, triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
