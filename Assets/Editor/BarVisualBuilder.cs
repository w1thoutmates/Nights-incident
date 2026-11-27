using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Строитель визуалов стакана и шейкера.
/// Генерирует процедурные lathe-меши и URP-материалы, затем заменяет ими
/// содержимое объектов Glass/Shaker в сцене (ProBuilder-визуал удаляется).
/// Меню: Bar → Visuals → Rebuild Glass &amp; Shaker
/// </summary>
public static class BarVisualBuilder
{
    private const string VisualsFolder = "Assets/Visuals/BarVisuals";
    private const string MaterialsFolder = VisualsFolder + "/Materials";

    private const string GlassMeshPath = VisualsFolder + "/GlassTumbler.asset";
    private const string ShakerMeshPath = VisualsFolder + "/Shaker.asset";
    private const string LiquidMeshPath = VisualsFolder + "/LiquidCylinder.asset";

    private const string GlassMaterialPath = MaterialsFolder + "/GlassMaterial.mat";
    private const string LiquidMaterialPath = MaterialsFolder + "/LiquidMaterial.mat";
    private const string ShakerMaterialPath = MaterialsFolder + "/ShakerMetalMaterial.mat";

    private const int GlassSegments = 32;
    private const int ShakerSegments = 32;
    private const int LiquidSegments = 24;

    private const string UndoName = "Rebuild Bar Visuals";

    [MenuItem("Bar/Visuals/Rebuild Glass & Shaker")]
    public static void RebuildVisuals()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("BarVisualBuilder: пересборка визуалов недоступна в Play Mode.");
            return;
        }

        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null)
        {
            Debug.LogError("BarVisualBuilder: не найден шейдер Universal Render Pipeline/Lit.");
            return;
        }

        EnsureFolder(VisualsFolder);
        EnsureFolder(MaterialsFolder);

        // Меши обновляются на месте, чтобы не рвать ссылки.
        Mesh glassMesh = CreateOrUpdateMeshAsset(GlassMeshPath, BuildGlassMesh());
        Mesh shakerMesh = CreateOrUpdateMeshAsset(ShakerMeshPath, BuildShakerMesh());
        Mesh liquidMesh = CreateOrUpdateMeshAsset(LiquidMeshPath, BuildLiquidMesh());

        Material glassMat = CreateOrUpdateMaterial(
            GlassMaterialPath, lit,
            new Color(0.72f, 0.86f, 0.92f, 0.30f),
            0.05f, 0.95f, transparent: true, doubleSided: true);

        Material liquidMat = CreateOrUpdateMaterial(
            LiquidMaterialPath, lit,
            new Color(0.86f, 0.45f, 0.16f, 0.85f),
            0f, 0.70f, transparent: true, doubleSided: false);

        // Стекло рисуем поверх жидкости.
        glassMat.renderQueue = 3100;

        Material shakerMat = CreateOrUpdateMaterial(
            ShakerMaterialPath, lit,
            new Color(0.78f, 0.79f, 0.81f, 1f),
            0.90f, 0.65f, transparent: false, doubleSided: false);

        Container glass = FindContainer(false);
        Container shaker = FindContainer(true);

        if (glass == null) Debug.LogWarning("BarVisualBuilder: объект Glass с компонентом Container не найден.");
        if (shaker == null) Debug.LogWarning("BarVisualBuilder: объект Shaker с компонентом Container не найден.");

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);

        if (glass != null)
            RebuildOne(glass, false, glassMesh, glassMat, liquidMesh, liquidMat);

        if (shaker != null)
            RebuildOne(shaker, true, shakerMesh, shakerMat, null, null);

        Undo.CollapseUndoOperations(group);

        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();
    }

    // ------------------------------------------------------------------
    // Поиск объектов сцены
    // ------------------------------------------------------------------

    private static Container FindContainer(bool shaker)
    {
        Container[] all = Object.FindObjectsByType<Container>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].isShaker == shaker)
                return all[i];
        }

        // Резервный поиск по имени.
        string goName = shaker ? "Shaker" : "Glass";
        GameObject go = GameObject.Find(goName);
        if (go != null)
        {
            Container c = go.GetComponent<Container>();
            if (c != null) return c;
        }

        return null;
    }

    // ------------------------------------------------------------------
    // Изменение сцены
    // ------------------------------------------------------------------

    private static void RebuildOne(
        Container container, bool shaker,
        Mesh mesh, Material material,
        Mesh liquidMesh, Material liquidMaterial)
    {
        GameObject go = container.gameObject;

        Undo.RegisterFullObjectHierarchyUndo(go, UndoName);

        // Удаляем старые дочерние визуалы (Cylinder, Liquid и т.п.).
        Transform tr = go.transform;
        for (int i = tr.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(tr.GetChild(i).gameObject);

        // Удаляем ProBuilder-компоненты с корня.
        MonoBehaviour[] behaviours = go.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null) continue;
            System.Type type = mb.GetType();
            if (type.Namespace != null && type.Namespace.StartsWith("UnityEngine.ProBuilder"))
                Undo.DestroyObjectImmediate(mb);
        }

        // Новые меш и материал.
        MeshFilter filter = GetOrAdd<MeshFilter>(go);
        Undo.RecordObject(filter, UndoName);
        filter.sharedMesh = mesh;

        MeshRenderer renderer = GetOrAdd<MeshRenderer>(go);
        Undo.RecordObject(renderer, UndoName);
        renderer.sharedMaterials = new Material[] { material };
        renderer.shadowCastingMode = shaker
            ? UnityEngine.Rendering.ShadowCastingMode.On
            : UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = true;

        // Коллайдер под новую геометрию (размер в локальных координатах).
        BoxCollider box = GetOrAdd<BoxCollider>(go);
        Undo.RecordObject(box, UndoName);
        box.center = Vector3.zero;
        box.size = shaker
            ? new Vector3(0.10f, 0.21f, 0.10f)
            : new Vector3(0.09f, 0.13f, 0.09f);

        if (!shaker)
        {
            // Дочерний стакан жидкости с pivot на дне.
            GameObject liquid = new GameObject("Liquid");
            Undo.RegisterCreatedObjectUndo(liquid, "Create Liquid");
            liquid.layer = go.layer;
            liquid.transform.SetParent(go.transform, false);
            // Чуть меньше внутреннего радиуса стакана и на пару миллиметров выше дна,
            // чтобы жидкость не протыкала стенки и не мерцала с дном.
            liquid.transform.localPosition = new Vector3(0f, -0.049f, 0f);
            liquid.transform.localScale = new Vector3(0.030f, 0.085f, 0.030f);

            MeshFilter liquidFilter = liquid.AddComponent<MeshFilter>();
            liquidFilter.sharedMesh = liquidMesh;

            MeshRenderer liquidRenderer = liquid.AddComponent<MeshRenderer>();
            liquidRenderer.sharedMaterials = new Material[] { liquidMaterial };
            liquidRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            liquidRenderer.receiveShadows = false;

            Undo.RecordObject(container, UndoName);
            container.liquidTransform = liquid.transform;
            container.liquidRenderer = liquidRenderer;
        }
        else
        {
            // У шейкера жидкость не отображается.
            Undo.RecordObject(container, UndoName);
            container.liquidTransform = null;
            container.liquidRenderer = null;
        }

        EditorUtility.SetDirty(go);
        EditorUtility.SetDirty(container);
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        if (component == null) component = Undo.AddComponent<T>(go);
        return component;
    }

    // ------------------------------------------------------------------
    // Ассеты
    // ------------------------------------------------------------------

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        int slash = folder.LastIndexOf('/');
        if (slash <= 0) return;
        string parent = folder.Substring(0, slash);
        string leaf = folder.Substring(slash + 1);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static Mesh CreateOrUpdateMeshAsset(string path, Mesh generated)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(generated, path);
            return generated;
        }

        // Обновляем существующий ассет, сохраняя его GUID и ссылки.
        existing.Clear();
        existing.name = generated.name;
        existing.subMeshCount = 1;
        existing.vertices = generated.vertices;
        existing.uv = generated.uv;
        existing.normals = generated.normals;
        existing.SetTriangles(generated.triangles, 0);
        existing.RecalculateBounds();
        EditorUtility.SetDirty(existing);

        Object.DestroyImmediate(generated);
        return existing;
    }

    private static Material CreateOrUpdateMaterial(
        string path, Shader shader, Color color,
        float metallic, float smoothness,
        bool transparent, bool doubleSided)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool created = mat == null;

        if (created)
            mat = new Material(shader);
        else if (mat.shader != shader)
            mat.shader = shader;

        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);

        if (transparent)
        {
            mat.SetFloat("_Surface", 1f);   // Transparent
            mat.SetFloat("_Blend", 0f);     // Alpha
            mat.SetFloat("_SrcBlend", 5f);  // SrcAlpha
            mat.SetFloat("_DstBlend", 10f); // OneMinusSrcAlpha
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", 1f);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", 10f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = 3000;
        }
        else
        {
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", 1f);
            mat.SetFloat("_DstBlend", 0f);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", 1f);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", 0f);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = 2000;
        }

        mat.doubleSidedGI = doubleSided;
        EditorUtility.SetDirty(mat);
        if (created) AssetDatabase.CreateAsset(mat, path);

        return mat;
    }

    // ------------------------------------------------------------------
    // Процедурные меши
    // ------------------------------------------------------------------

    private static Mesh BuildGlassMesh()
    {
        // Профиль (x = радиус, y = высота), обход по внешней стороне и обратно внутри.
        Vector2[] profile =
        {
            new Vector2(0.000f, -0.065f), // центр дна
            new Vector2(0.036f, -0.065f), // внешняя кромка дна
            new Vector2(0.038f, -0.058f), // скругление
            new Vector2(0.043f,  0.050f), // внешняя стенка
            new Vector2(0.045f,  0.065f), // внешняя кромка
            new Vector2(0.040f,  0.065f), // внутренняя кромка
            new Vector2(0.038f,  0.050f), // внутренняя стенка
            new Vector2(0.034f, -0.050f),
            new Vector2(0.032f, -0.053f), // внутреннее дно
            new Vector2(0.000f, -0.053f)  // центр внутреннего дна
        };

        return BuildLatheMesh("GlassTumbler", profile, GlassSegments);
    }

    private static Mesh BuildShakerMesh()
    {
        // Цельный профиль: корпус, крышка и небольшой носик.
        Vector2[] profile =
        {
            new Vector2(0.000f, -0.105f), // центр дна
            new Vector2(0.040f, -0.105f),
            new Vector2(0.042f, -0.098f),
            new Vector2(0.048f,  0.020f), // корпус
            new Vector2(0.048f,  0.045f),
            new Vector2(0.044f,  0.050f), // стык крышки
            new Vector2(0.044f,  0.085f),
            new Vector2(0.038f,  0.098f),
            new Vector2(0.012f,  0.105f), // носик
            new Vector2(0.010f,  0.108f),
            new Vector2(0.000f,  0.108f)  // центр верха
        };

        return BuildLatheMesh("Shaker", profile, ShakerSegments);
    }

    /// <summary>
    /// Поверхность вращения профиля вокруг Y. Точки профиля с радиусом 0
    /// трактуются как полюса (закрывают верх/низ).
    /// </summary>
    private static Mesh BuildLatheMesh(string meshName, Vector2[] profile, int segments)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        int rings = profile.Length;
        int[] ringStart = new int[rings];
        int[] ringCount = new int[rings];

        // V-координата по длине профиля.
        float[] arc = new float[rings];
        for (int i = 1; i < rings; i++)
            arc[i] = arc[i - 1] + Vector2.Distance(profile[i - 1], profile[i]);
        float totalArc = Mathf.Max(arc[rings - 1], 1e-5f);

        const float PoleEps = 1e-4f;

        for (int i = 0; i < rings; i++)
        {
            float r = profile[i].x;
            float y = profile[i].y;
            float v = arc[i] / totalArc;

            ringStart[i] = verts.Count;

            if (r <= PoleEps)
            {
                ringCount[i] = 1;
                verts.Add(new Vector3(0f, y, 0f));
                uvs.Add(new Vector2(0.5f, v));
            }
            else
            {
                ringCount[i] = segments + 1; // +1 для UV-шва
                for (int s = 0; s <= segments; s++)
                {
                    float t = (float)s / segments;
                    float ang = t * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r));
                    uvs.Add(new Vector2(t, v));
                }
            }
        }

        for (int i = 0; i < rings - 1; i++)
        {
            bool aPole = ringCount[i] == 1;
            bool bPole = ringCount[i + 1] == 1;
            int a0 = ringStart[i];
            int b0 = ringStart[i + 1];

            if (aPole && bPole) continue;

            if (aPole)
            {
                // Веер от нижнего полюса.
                for (int s = 0; s < segments; s++)
                {
                    tris.Add(a0);
                    tris.Add(b0 + s);
                    tris.Add(b0 + s + 1);
                }
            }
            else if (bPole)
            {
                // Веер к верхнему полюсу.
                for (int s = 0; s < segments; s++)
                {
                    tris.Add(a0 + s);
                    tris.Add(b0);
                    tris.Add(a0 + s + 1);
                }
            }
            else
            {
                // Квады; обход как в ProBuilder — нормали снаружи.
                for (int s = 0; s < segments; s++)
                {
                    tris.Add(a0 + s);
                    tris.Add(b0 + s);
                    tris.Add(a0 + s + 1);

                    tris.Add(b0 + s);
                    tris.Add(b0 + s + 1);
                    tris.Add(a0 + s + 1);
                }
            }
        }

        Mesh mesh = new Mesh();
        mesh.name = meshName;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        FixSeamNormals(mesh, ringStart, ringCount, segments);
        mesh.RecalculateBounds();

        return mesh;
    }

    /// <summary>
    /// Цилиндр радиуса 1 и высоты 1 с pivot на нижнем торце (y от 0 до 1).
    /// </summary>
    private static Mesh BuildLiquidMesh()
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        // Боковая стенка: нижнее и верхнее кольца.
        int sideBottom = verts.Count;
        for (int s = 0; s <= LiquidSegments; s++)
        {
            float t = (float)s / LiquidSegments;
            float ang = t * Mathf.PI * 2f;
            verts.Add(new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)));
            uvs.Add(new Vector2(t, 0f));
        }

        int sideTop = verts.Count;
        for (int s = 0; s <= LiquidSegments; s++)
        {
            float t = (float)s / LiquidSegments;
            float ang = t * Mathf.PI * 2f;
            verts.Add(new Vector3(Mathf.Cos(ang), 1f, Mathf.Sin(ang)));
            uvs.Add(new Vector2(t, 1f));
        }

        for (int s = 0; s < LiquidSegments; s++)
        {
            tris.Add(sideBottom + s);
            tris.Add(sideTop + s);
            tris.Add(sideBottom + s + 1);

            tris.Add(sideTop + s);
            tris.Add(sideTop + s + 1);
            tris.Add(sideBottom + s + 1);
        }

        // Нижняя крышка (нормаль -Y).
        int bottomCenter = verts.Count;
        verts.Add(Vector3.zero);
        uvs.Add(new Vector2(0.5f, 0.5f));

        int bottomRing = verts.Count;
        for (int s = 0; s < LiquidSegments; s++)
        {
            float ang = (float)s / LiquidSegments * Mathf.PI * 2f;
            float cos = Mathf.Cos(ang);
            float sin = Mathf.Sin(ang);
            verts.Add(new Vector3(cos, 0f, sin));
            uvs.Add(new Vector2((cos + 1f) * 0.5f, (sin + 1f) * 0.5f));
        }

        for (int s = 0; s < LiquidSegments; s++)
        {
            int i0 = bottomRing + s;
            int i1 = bottomRing + (s + 1) % LiquidSegments;
            tris.Add(bottomCenter);
            tris.Add(i0);
            tris.Add(i1);
        }

        // Верхняя крышка (нормаль +Y).
        int topCenter = verts.Count;
        verts.Add(new Vector3(0f, 1f, 0f));
        uvs.Add(new Vector2(0.5f, 0.5f));

        int topRing = verts.Count;
        for (int s = 0; s < LiquidSegments; s++)
        {
            float ang = (float)s / LiquidSegments * Mathf.PI * 2f;
            float cos = Mathf.Cos(ang);
            float sin = Mathf.Sin(ang);
            verts.Add(new Vector3(cos, 1f, sin));
            uvs.Add(new Vector2((cos + 1f) * 0.5f, (sin + 1f) * 0.5f));
        }

        for (int s = 0; s < LiquidSegments; s++)
        {
            int i0 = topRing + s;
            int i1 = topRing + (s + 1) % LiquidSegments;
            tris.Add(topCenter);
            tris.Add(i1);
            tris.Add(i0);
        }

        Mesh mesh = new Mesh();
        mesh.name = "LiquidCylinder";
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();

        // Сшиваем нормали на UV-шве боковой стенки.
        Vector3[] normals = mesh.normals;
        if (normals != null && normals.Length > 0)
        {
            int b0 = sideBottom;
            int b1 = sideBottom + LiquidSegments;
            Vector3 avgBottom = (normals[b0] + normals[b1]).normalized;
            normals[b0] = normals[b1] = avgBottom;

            int t0 = sideTop;
            int t1 = sideTop + LiquidSegments;
            Vector3 avgTop = (normals[t0] + normals[t1]).normalized;
            normals[t0] = normals[t1] = avgTop;

            mesh.normals = normals;
        }

        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// Убирает шов освещения: нормали дубликата UV-шва копируются с первой вершины кольца.
    /// </summary>
    private static void FixSeamNormals(Mesh mesh, int[] ringStart, int[] ringCount, int segments)
    {
        Vector3[] normals = mesh.normals;
        if (normals == null || normals.Length == 0) return;

        for (int i = 0; i < ringStart.Length; i++)
        {
            if (ringCount[i] != segments + 1) continue;
            int first = ringStart[i];
            int last = first + segments;
            if (last >= normals.Length) continue;

            Vector3 avg = (normals[first] + normals[last]).normalized;
            normals[first] = avg;
            normals[last] = avg;
        }

        mesh.normals = normals;
    }
}
