using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static partial class HorrorBarDecorator
{
    private static bool IsOriginalPanel(MeshRenderer renderer)
    {
        string[] pieces = { " - panel backing", " - base trim", " - top rail", " - brass inlay", " - panel stile " };
        return pieces.Any(piece => renderer.name.Contains(piece));
    }

    private sealed partial class Builder
    {
        private readonly List<MeshRenderer> coveredRenderers = new List<MeshRenderer>();
        private readonly Dictionary<MeshRenderer, Material[]> guestMaterials = new Dictionary<MeshRenderer, Material[]>();
        private readonly List<Rect> sideWindows = new List<Rect>();
        private Material guestBrass;
        private Material leather;
        private Material iron;

        public void ApplyInteriorChanges()
        {
            foreach (var pair in guestMaterials)
            {
                Undo.RecordObject(pair.Key, UndoName);
                pair.Key.sharedMaterials = pair.Value;
            }
            foreach (MeshRenderer renderer in coveredRenderers)
            {
                Undo.RecordObject(renderer, UndoName);
                renderer.enabled = false;
            }
        }

        private void PrepareGuestDecor()
        {
            guestBrass = Finish("Rubbed brass inlay", new Color(0.43f, 0.287f, 0.145f), 0.69f, 0.37f, plaster.mainTexture);
            leather = Finish("Worn oxblood upholstery", new Color(0.34f, 0.105f, 0.097f), 0f, 0.34f, plaster.mainTexture);
            iron = Finish("Blackened cast iron", new Color(0.095f, 0.084f, 0.077f), 0.63f, 0.29f, plaster.mainTexture);
            coveredRenderers.AddRange(room.OriginalPanels);

            Transform nightShiftBar = room.Interior.Find("Night Shift Bar");
            Transform guestFurniture = Group("Visitor furniture", details);
            MeshRenderer[] original = GetActiveMeshes(room.Interior, includeDisabled: true)
                .Where(renderer => nightShiftBar == null || !renderer.transform.IsChildOf(nightShiftBar)).ToArray();
            var tables = new Dictionary<Transform, List<MeshRenderer>>();
            foreach (MeshRenderer renderer in original)
            {
                for (Transform item = renderer.transform; item != room.Interior; item = item.parent)
                {
                    if (!IsGuestTable(item.name))
                        continue;
                    if (!tables.TryGetValue(item, out List<MeshRenderer> pieces))
                        tables[item] = pieces = new List<MeshRenderer>();
                    pieces.Add(renderer);
                    break;
                }
            }

            Bounds[] tableBounds = new Bounds[tables.Count];
            int tableIndex = 0;
            foreach (var table in tables.OrderBy(item => item.Key.GetSiblingIndex()).ThenBy(item => item.Key.position.z))
            {
                Bounds bounds = table.Value[0].bounds;
                foreach (MeshRenderer renderer in table.Value)
                    bounds.Encapsulate(renderer.bounds);
                if (!room.Bounds.Contains(bounds.center) || bounds.size.y < 0.5f)
                    continue;
                tableBounds[tableIndex++] = bounds;
                BuildGuestTable(guestFurniture, bounds, table.Key.name.StartsWith("side_table", StringComparison.OrdinalIgnoreCase));
                coveredRenderers.AddRange(table.Value);
            }

            foreach (MeshRenderer renderer in original)
            {
                if (renderer.name.StartsWith("Chair.011", StringComparison.OrdinalIgnoreCase) && tableIndex > 0)
                {
                    Bounds bounds = renderer.bounds;
                    Bounds table = tableBounds.Take(tableIndex).OrderBy(candidate =>
                        (candidate.center - bounds.center).sqrMagnitude).First();
                    BuildGuestChair(guestFurniture, bounds, table.center);
                    coveredRenderers.Add(renderer);
                }
                else if (renderer.name.StartsWith("sofa chair", StringComparison.OrdinalIgnoreCase))
                {
                    Material[] finishes = renderer.sharedMaterials.Select((_, index) => index == 0 ? iron : leather).ToArray();
                    guestMaterials.Add(renderer, finishes);
                }
                else if (IsUnderBooth(renderer.transform) && renderer.sharedMaterials.Any(IsBoothFabric))
                {
                    guestMaterials.Add(renderer, renderer.sharedMaterials.Select(material =>
                        IsBoothFabric(material) ? leather : material).ToArray());
                }
            }
        }

        private static bool IsGuestTable(string name) =>
            name.StartsWith("Table.", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("side_table", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Cafe table", StringComparison.OrdinalIgnoreCase);

        private static bool IsBoothFabric(Material material) => material != null &&
            (material.name.StartsWith("Fabric_16", StringComparison.Ordinal) || material.name == "Worn oxblood upholstery");

        private bool IsUnderBooth(Transform item)
        {
            for (; item != room.Interior; item = item.parent)
            {
                if (item.name.StartsWith("Cafe sofa", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void BuildGuestTable(Transform parent, Bounds bounds, bool round)
        {
            Transform table = Group(round ? "Walnut pedestal table" : "Walnut booth table", parent);
            table.localPosition = new Vector3(bounds.center.x, room.Bounds.min.y, bounds.center.z) - root.position;
            float top = bounds.max.y - room.Bounds.min.y;
            float x = bounds.size.x;
            float z = bounds.size.z;

            if (round)
            {
                TableCylinder("Walnut top", table, top - 0.039f, x, 0.078f, z, wood);
                TableCylinder("Brass edge band", table, top - 0.079f, x * 0.993f, 0.023f, z * 0.993f, guestBrass);
                TableCylinder("Recessed top apron", table, top - 0.114f, x * 0.88f, 0.069f, z * 0.88f, trim);
                TableCylinder("Cast iron foot", table, 0.055f, x * 0.51f, 0.11f, z * 0.51f, iron);
                TableCylinder("Pedestal", table, (top - 0.16f) / 2f, x * 0.19f, top - 0.16f, z * 0.19f, iron);
                TableCylinder("Pedestal brass ferrule", table, 0.17f, x * 0.22f, 0.033f, z * 0.22f, guestBrass);
                return;
            }

            Box("Walnut slab", table, new Vector3(0f, top - 0.035f, 0f), new Vector3(x, 0.07f, z), wood);
            Box("Brass edge band", table, new Vector3(0f, top - 0.079f, 0f), new Vector3(x * 0.997f, 0.019f, z * 0.997f), guestBrass);
            Box("Recessed apron", table, new Vector3(0f, top - 0.128f, 0f), new Vector3(x * 0.9f, 0.08f, z * 0.9f), trim);
            for (int side = -1; side <= 1; side += 2)
            {
                float end = side * z * 0.29f;
                Box("Trestle support", table, new Vector3(0f, (top - 0.15f) / 2f, end),
                    new Vector3(0.17f, top - 0.15f, 0.19f), iron);
                Box("Trestle shoe", table, new Vector3(0f, 0.058f, end), new Vector3(x * 0.66f, 0.116f, 0.12f), iron);
            }
            Box("Trestle stretcher", table, new Vector3(0f, 0.39f, 0f), new Vector3(0.11f, 0.09f, z * 0.64f), trim);
        }

        private static Transform TableCylinder(string name, Transform parent, float y, float width, float height, float depth, Material material) =>
            Primitive(PrimitiveType.Cylinder, name, parent, new Vector3(0f, y, 0f), new Vector3(width, height / 2f, depth), material);

        private void BuildGuestChair(Transform parent, Bounds bounds, Vector3 tableCenter)
        {
            Vector3 position = new Vector3(bounds.center.x, room.Bounds.min.y, bounds.center.z);
            Vector3 forward = tableCenter - position;
            forward.y = 0f;
            Transform chair = At("Oxblood dining chair", parent, position - root.position, forward);
            float width = Mathf.Min(bounds.size.x, bounds.size.z) * 0.88f;
            float depth = Mathf.Max(bounds.size.x, bounds.size.z) * 0.80f;
            float height = bounds.max.y - room.Bounds.min.y;
            float seat = height * 0.49f;
            Box("Walnut seat frame", chair, new Vector3(0f, seat - 0.081f, 0f), new Vector3(width, 0.086f, depth), trim);
            Box("Leather seat", chair, new Vector3(0f, seat, 0.006f), new Vector3(width * 0.94f, 0.12f, depth * 0.94f), leather);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = -1; end <= 1; end += 2)
                {
                    Vector3 foot = new Vector3(side * width * 0.39f, 0.035f, end * depth * 0.37f);
                    Pipe("Splayed hardwood leg", chair, foot, new Vector3(foot.x * 0.81f, seat - 0.09f, foot.z * 0.87f), 0.087f, wood);
                    Box("Brass shoe", chair, foot, new Vector3(0.085f, 0.073f, 0.085f), guestBrass);
                }
            }
            Transform back = Group("Reclined framed back", chair);
            back.localPosition = new Vector3(0f, seat - 0.051f, -depth * 0.43f);
            back.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            float backHeight = height - seat + 0.035f;
            Box("Backrest oak frame", back, new Vector3(0f, backHeight / 2f, 0f),
                new Vector3(width, backHeight, 0.094f), wood);
            Box("Padded backrest", back, new Vector3(0f, backHeight * 0.59f, 0.056f),
                new Vector3(width * 0.82f, backHeight * 0.67f, 0.062f), leather);
            for (int i = -2; i <= 2; i++)
                Ball("Brass upholstery tack", back, new Vector3(i * width * 0.17f, backHeight * 0.92f, 0.055f),
                    Vector3.one * 0.020f, guestBrass);
        }
        private void BuildEastWallWindows()
        {
            MeshRenderer source = room.EastWall;
            Mesh mesh = source != null ? source.GetComponent<MeshFilter>().sharedMesh : null;
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1 || mesh.vertexCount != 24)
                throw new InvalidOperationException("Не удалось подготовить малые окна в правой стене бара.");

            Bounds wall = source.bounds;
            const float windowWidth = 1.30f;
            const float windowHeight = 1.06f;
            float bottom = room.Bounds.min.y + 2.04f;
            foreach (float ratio in new[] { 0.28f, 0.76f })
            {
                float center = Mathf.Lerp(room.Bounds.min.z, room.Bounds.max.z, ratio);
                sideWindows.Add(new Rect(center - windowWidth / 2f, bottom, windowWidth, windowHeight));
            }

            var boundaries = new List<Rect>();
            float cursor = wall.min.z;
            foreach (Rect opening in sideWindows)
            {
                boundaries.Add(Rect.MinMaxRect(cursor, wall.min.y, opening.xMin, wall.max.y));
                boundaries.Add(Rect.MinMaxRect(opening.xMin, wall.min.y, opening.xMax, opening.yMin));
                boundaries.Add(Rect.MinMaxRect(opening.xMin, opening.yMax, opening.xMax, wall.max.y));
                cursor = opening.xMax;
            }
            boundaries.Add(Rect.MinMaxRect(cursor, wall.min.y, wall.max.z, wall.max.y));
            CreateWallMesh(source, mesh, boundaries);
            coveredRenderers.Add(source);

            Transform windows = Group("East wall awning windows", architecture);
            Material glazing = AssetDatabase.LoadAssetAtPath<Material>("Assets/Материалы/glass.mat");
            foreach (Rect opening in sideWindows)
            {
                Vector3 world = new Vector3(wall.min.x, opening.center.y, opening.center.x);
                Transform window = At("Recessed service window", windows, world - root.position, Vector3.left);
                float tunnel = wall.size.x;
                float width = opening.width;
                float height = opening.height;
                Frame(window, width + 0.20f, height + 0.20f, 0.115f, 0.03f, 0.10f);
                Frame(window, width + 0.11f, height + 0.11f, 0.084f, -tunnel, 0.085f);
                Frame(window, width + 0.04f, height + 0.04f, 0.067f, -tunnel / 2f, tunnel + 0.012f);
                Box("Stone window sill", window, new Vector3(0f, -height / 2f - 0.023f, 0.020f),
                    new Vector3(width + 0.28f, 0.085f, 0.24f), plaster);
                Box("Iron central mullion", window, new Vector3(0f, 0f, -tunnel / 2f),
                    new Vector3(0.045f, height, 0.068f), iron);
                Box("Iron crosspiece", window, new Vector3(0f, 0.10f, -tunnel / 2f),
                    new Vector3(width, 0.035f, 0.067f), iron);
                Box("Brass awning latch", window, new Vector3(0f, 0.070f, -tunnel / 2f + 0.055f),
                    new Vector3(0.075f, 0.065f, 0.052f), guestBrass);
                if (glazing != null)
                {
                    Transform pane = Box("Smoked glazing", window, new Vector3(0f, 0f, -tunnel / 2f - 0.024f),
                        new Vector3(width - 0.08f, height - 0.08f, 0.012f), glazing);
                    pane.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                // Исходная коллизия стены остаётся сплошной и удерживает игрока у стекла.
                Vector3 light = window.TransformPoint(new Vector3(-0.16f, 0.32f, -1.48f));
                Vector3 target = window.TransformPoint(new Vector3(0.37f, -opening.center.y + room.Bounds.min.y, 3.5f));
                Spot("Blue spill from side window", light, target - light, new Color(0.47f, 0.64f, 1f), 3.0f, 7.5f, 39f);
            }
        }

        private void CreateWallMesh(MeshRenderer source, Mesh mesh, List<Rect> strips)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uv = mesh.uv;
            Vector2[] lightmap = mesh.uv2;
            var wallPoints = new WallVertex[vertices.Length];
            Matrix4x4 normalMatrix = source.transform.worldToLocalMatrix.transpose;
            for (int i = 0; i < vertices.Length; i++)
            {
                wallPoints[i] = new WallVertex(source.transform.TransformPoint(vertices[i]),
                    normalMatrix.MultiplyVector(normals[i]).normalized,
                    uv[i], lightmap.Length == vertices.Length ? lightmap[i] : Vector2.zero);
            }

            int[] faces = mesh.GetTriangles(0);
            var result = new List<WallVertex>();
            for (int i = 0; i < faces.Length; i += 3)
            {
                foreach (Rect strip in strips)
                {
                    var polygon = new List<WallVertex> { wallPoints[faces[i]], wallPoints[faces[i + 1]], wallPoints[faces[i + 2]] };
                    polygon = ClipWallFace(polygon, 2, strip.xMin, true);
                    polygon = ClipWallFace(polygon, 2, strip.xMax, false);
                    polygon = ClipWallFace(polygon, 1, strip.yMin, true);
                    polygon = ClipWallFace(polygon, 1, strip.yMax, false);
                    for (int v = 1; v + 1 < polygon.Count; v++)
                    {
                        if (Vector3.Cross(polygon[v].Position - polygon[0].Position,
                                polygon[v + 1].Position - polygon[0].Position).sqrMagnitude < 0.00000001f)
                            continue;
                        result.Add(polygon[0]);
                        result.Add(polygon[v]);
                        result.Add(polygon[v + 1]);
                    }
                }
            }
            if (result.Count == 0)
                throw new InvalidOperationException("Не удалось вырезать оконные проёмы.");

            var cutWall = new Mesh
            {
                name = "East plaster wall with two apertures",
                vertices = result.Select(item => item.Position - root.position).ToArray(),
                normals = result.Select(item => item.Normal).ToArray(),
                uv = result.Select(item => item.UV).ToArray(),
                uv2 = result.Select(item => item.Lightmap).ToArray(),
                triangles = Enumerable.Range(0, result.Count).ToArray()
            };
            resources.Add(cutWall);
            cutWall.RecalculateBounds();
            cutWall.RecalculateTangents();

            Transform itemRoot = Group("East plaster wall with apertures", architecture);
            itemRoot.gameObject.layer = source.gameObject.layer;
            itemRoot.gameObject.AddComponent<MeshFilter>().sharedMesh = cutWall;
            var renderer = itemRoot.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.sharedMaterials;
            renderer.shadowCastingMode = source.shadowCastingMode;
            renderer.receiveShadows = source.receiveShadows;
            renderer.renderingLayerMask = source.renderingLayerMask;
            renderer.lightmapIndex = source.lightmapIndex;
            renderer.lightmapScaleOffset = source.lightmapScaleOffset;
        }

        private static List<WallVertex> ClipWallFace(List<WallVertex> polygon, int axis, float limit, bool fromMin)
        {
            var result = new List<WallVertex>();
            if (polygon.Count == 0)
                return result;
            WallVertex previous = polygon[polygon.Count - 1];
            bool wasInside = fromMin ? previous.Position[axis] >= limit : previous.Position[axis] <= limit;
            foreach (WallVertex vertex in polygon)
            {
                bool inside = fromMin ? vertex.Position[axis] >= limit : vertex.Position[axis] <= limit;
                if (inside != wasInside)
                {
                    float t = (limit - previous.Position[axis]) / (vertex.Position[axis] - previous.Position[axis]);
                    result.Add(new WallVertex(Vector3.Lerp(previous.Position, vertex.Position, t),
                        Vector3.Lerp(previous.Normal, vertex.Normal, t).normalized,
                        Vector2.Lerp(previous.UV, vertex.UV, t), Vector2.Lerp(previous.Lightmap, vertex.Lightmap, t)));
                }
                if (inside)
                    result.Add(vertex);
                previous = vertex;
                wasInside = inside;
            }
            return result;
        }

        private readonly struct WallVertex
        {
            public readonly Vector3 Position;
            public readonly Vector3 Normal;
            public readonly Vector2 UV;
            public readonly Vector2 Lightmap;

            public WallVertex(Vector3 position, Vector3 normal, Vector2 uv, Vector2 lightmap)
            {
                Position = position;
                Normal = normal;
                UV = uv;
                Lightmap = lightmap;
            }
        }
    }
}
