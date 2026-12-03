using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ShiftPreset))]
public sealed class ShiftPresetEditor : Editor
{
    public override void OnInspectorGUI()
    {
        if (DrawDefaultInspector()) AssetDatabase.SaveAssetIfDirty(target);
        string error = ((ShiftPreset)target).GetConfigurationError();
        if (error != null) EditorGUILayout.HelpBox(error, MessageType.Warning);
    }
}

[CustomPropertyDrawer(typeof(ShiftSeconds))]
public sealed class ShiftSecondsDrawer : PropertyDrawer
{
    private static readonly System.Random Random = new System.Random();

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
        2f * EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing + 6f;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        var row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        DrawValue(row, new GUIContent(label.text + ", с", label.tooltip),
            property.FindPropertyRelative(nameof(ShiftSeconds.value)), property);

        row.y += row.height + EditorGUIUtility.standardVerticalSpacing;
        Rect range = EditorGUI.PrefixLabel(row, new GUIContent("Генерация от / до, с"));
        const float gap = 4f;
        float width = (range.width - gap) * 0.5f;
        var minRect = new Rect(range.x, range.y, width, range.height);
        var maxRect = new Rect(minRect.xMax + gap, range.y, width, range.height);
        SerializedProperty min = property.FindPropertyRelative(nameof(ShiftSeconds.randomMin));
        SerializedProperty max = property.FindPropertyRelative(nameof(ShiftSeconds.randomMax));
        min.intValue = Mathf.Max(0, EditorGUI.DelayedIntField(minRect, min.intValue));
        max.intValue = Mathf.Max(min.intValue, EditorGUI.DelayedIntField(maxRect, max.intValue));
        EditorGUI.EndProperty();
    }

    internal static void DrawValue(Rect row, GUIContent label, SerializedProperty value, SerializedProperty range)
    {
        Rect input = EditorGUI.PrefixLabel(row, label);
        float buttonWidth = Mathf.Min(128f, input.width * 0.7f);
        var button = new Rect(input.xMax - buttonWidth, input.y, buttonWidth, input.height);
        input.width -= buttonWidth + 4f;
        value.intValue = Mathf.Max(0, EditorGUI.DelayedIntField(input, value.intValue));

        int min = range.FindPropertyRelative(nameof(ShiftSeconds.randomMin)).intValue;
        int max = range.FindPropertyRelative(nameof(ShiftSeconds.randomMax)).intValue;
        using (new EditorGUI.DisabledScope(min < 0 || max < min))
        {
            if (GUI.Button(button, new GUIContent("Перегенерировать", $"Записать число от {min} до {max} с")))
            {
                value.intValue = min + (int)(Random.NextDouble() * ((long)max - min + 1));
                GUI.changed = true;
            }
        }
    }
}

[CustomPropertyDrawer(typeof(ShiftVisit))]
public sealed class ShiftVisitDrawer : PropertyDrawer
{
    private static Customer[] _guestPrefabs;

    static ShiftVisitDrawer()
    {
        EditorApplication.projectChanged += () => _guestPrefabs = null;
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        bool fixedOrder = property.FindPropertyRelative(nameof(ShiftVisit.orderMode)).enumValueIndex == (int)ShiftOrderMode.Fixed;
        bool individualTime = property.FindPropertyRelative(nameof(ShiftVisit.overrideDrinkTime)).boolValue;
        int rows = 3 + (fixedOrder ? 1 : 0) + (individualTime ? 1 : 0);
        SerializedProperty dialogue = property.FindPropertyRelative(nameof(ShiftVisit.afterPaymentDialogue));
        return rows * (EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing)
            + EditorGUI.GetPropertyHeight(dialogue, true);
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        var row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
        float spacing = row.height + EditorGUIUtility.standardVerticalSpacing;
        SerializedProperty guest = property.FindPropertyRelative(nameof(ShiftVisit.guest));
        SerializedProperty mode = property.FindPropertyRelative(nameof(ShiftVisit.orderMode));
        SerializedProperty recipe = property.FindPropertyRelative(nameof(ShiftVisit.recipe));
        SerializedProperty individualTime = property.FindPropertyRelative(nameof(ShiftVisit.overrideDrinkTime));
        bool showRecipe = mode.enumValueIndex == (int)ShiftOrderMode.Fixed;
        bool showTime = individualTime.boolValue;

        DrawGuest(row, guest, new GUIContent(label.text + " — гость"));
        row.y += spacing;
        EditorGUI.PropertyField(row, mode, new GUIContent("Заказ"));
        if (showRecipe)
        {
            row.y += spacing;
            DrawRecipe(row, recipe);
        }

        row.y += spacing;
        EditorGUI.PropertyField(row, individualTime, new GUIContent("Своё время за напитком"));
        if (showTime)
        {
            row.y += spacing;
            SerializedProperty seconds = property.FindPropertyRelative(nameof(ShiftVisit.drinkSeconds));
            SerializedProperty range = property.serializedObject.FindProperty(nameof(ShiftPreset.drinkTime));
            ShiftSecondsDrawer.DrawValue(row, new GUIContent("Время гостя, с"), seconds, range);
        }

        SerializedProperty dialogue = property.FindPropertyRelative(nameof(ShiftVisit.afterPaymentDialogue));
        row.y += spacing;
        row.height = EditorGUI.GetPropertyHeight(dialogue, true);
        EditorGUI.PropertyField(row, dialogue, new GUIContent("Разговор после расчёта", dialogue.tooltip), true);
        EditorGUI.EndProperty();
    }

    private static void DrawGuest(Rect position, SerializedProperty property, GUIContent label)
    {
        var current = property.objectReferenceValue as Customer;
        Rect dropdown = EditorGUI.PrefixLabel(position, label);
        string currentName = current ? current.name : "Выбери гостя";
        if (!EditorGUI.DropdownButton(dropdown, new GUIContent(currentName), FocusType.Keyboard)) return;

        _guestPrefabs ??= AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
            .Where(prefab => prefab)
            .Select(prefab => prefab.GetComponent<Customer>())
            .Where(guest => guest)
            .OrderBy(guest => guest.name)
            .ToArray();

        Object asset = property.serializedObject.targetObject;
        string path = property.propertyPath;
        var options = new GenericMenu();
        options.AddItem(new GUIContent("Без гостя"), !current, () => AssignGuest(asset, path, null));
        options.AddSeparator("");
        if (_guestPrefabs.Length == 0)
            options.AddDisabledItem(new GUIContent("Префабы с компонентом Customer не найдены"));

        var duplicateNames = _guestPrefabs.GroupBy(guest => guest.name)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        foreach (Customer guest in _guestPrefabs)
        {
            string item = duplicateNames.Contains(guest.name)
                ? $"{guest.name} ({AssetDatabase.GetAssetPath(guest).Replace("/", " › ")})"
                : guest.name;
            options.AddItem(new GUIContent(item), current == guest, () => AssignGuest(asset, path, guest));
        }
        options.DropDown(dropdown);
    }

    private static void AssignGuest(Object asset, string path, Customer guest)
    {
        if (!asset) return;
        using var serialized = new SerializedObject(asset);
        SerializedProperty property = serialized.FindProperty(path);
        if (property == null) return;
        property.objectReferenceValue = guest;
        serialized.ApplyModifiedProperties();
    }

    private static void DrawRecipe(Rect position, SerializedProperty property)
    {
        var recipes = new List<RecipeData> { null };
        var labels = new List<string> { "Выбери рецепт из меню" };
        int current = 0;
        SerializedProperty menu = property.serializedObject.FindProperty(nameof(ShiftPreset.menu));
        for (int i = 0; i < menu.arraySize; i++)
        {
            var recipe = menu.GetArrayElementAtIndex(i).objectReferenceValue as RecipeData;
            if (!recipe || recipes.Contains(recipe)) continue;
            if (recipe == property.objectReferenceValue) current = recipes.Count;
            recipes.Add(recipe);
            labels.Add(recipe.drinkName);
        }

        EditorGUI.BeginChangeCheck();
        int selected = EditorGUI.Popup(position, "Рецепт", current, labels.ToArray());
        if (EditorGUI.EndChangeCheck()) property.objectReferenceValue = recipes[selected];
    }
}
