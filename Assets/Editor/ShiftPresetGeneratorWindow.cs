using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed class ShiftPresetGeneratorWindow : EditorWindow
{
    [SerializeField] private int minVisitors = 1;
    [SerializeField] private int maxVisitors = 3;
    [SerializeField] private Customer[] guestPool = Array.Empty<Customer>();
    [SerializeField] private RecipeData[] menu = Array.Empty<RecipeData>();

    private SerializedObject _settings;
    private Vector2 _scroll;

    [MenuItem("Tools/Bar/Generate Shift Preset")]
    private static void Open()
    {
        var window = GetWindow<ShiftPresetGeneratorWindow>("Генератор смен");
        if (window.guestPool.Length == 0 && window.menu.Length == 0) window.UseScenePool();
    }

    private void OnEnable() => _settings = new SerializedObject(this);

    private void OnGUI()
    {
        _settings.Update();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        EditorGUILayout.PropertyField(_settings.FindProperty(nameof(minVisitors)), new GUIContent("Визитов от"));
        EditorGUILayout.PropertyField(_settings.FindProperty(nameof(maxVisitors)), new GUIContent("Визитов до"));
        EditorGUILayout.PropertyField(_settings.FindProperty(nameof(guestPool)), new GUIContent("Пул префабов гостей"), true);
        EditorGUILayout.PropertyField(_settings.FindProperty(nameof(menu)), new GUIContent("Меню смены"), true);
        EditorGUILayout.EndScrollView();
        _settings.ApplyModifiedProperties();

        if (GUILayout.Button("Взять пул и меню из CustomerSpawner")) UseScenePool();

        string error = GetInputError();
        if (error != null) EditorGUILayout.HelpBox(error, MessageType.Warning);
        using (new EditorGUI.DisabledScope(error != null))
            if (GUILayout.Button("Создать пресет")) Generate();
    }

    private void UseScenePool()
    {
        CustomerSpawner spawner = FindFirstObjectByType<CustomerSpawner>();
        if (!spawner) return;
        guestPool = spawner.customerPrefabs?.ToArray() ?? Array.Empty<Customer>();
        menu = spawner.availableRecipes?.ToArray() ?? Array.Empty<RecipeData>();
    }

    private string GetInputError()
    {
        if (minVisitors < 0 || maxVisitors < minVisitors) return "Задай диапазон числа визитов от нуля.";
        if (maxVisitors > 0 && (!guestPool.Any(guest => guest) || !menu.Any(recipe => recipe)))
            return "Для визитов нужны префабы гостей и рецепты.";
        if (guestPool.Any(guest => guest && !PrefabUtility.IsPartOfPrefabAsset(guest)))
            return "Добавляй префабы гостей из Project.";
        return null;
    }

    private void Generate()
    {
        var preset = CreateInstance<ShiftPreset>();
        preset.menu = menu.Where(recipe => recipe).Distinct().ToList();
        Customer[] guests = guestPool.Where(guest => guest).Distinct().ToArray();
        var random = new System.Random();
        int count = minVisitors + (int)(random.NextDouble() * ((long)maxVisitors - minVisitors + 1));
        for (int i = 0; i < count; i++)
        {
            int index = i % guests.Length;
            int pick = random.Next(index, guests.Length);
            (guests[index], guests[pick]) = (guests[pick], guests[index]);
            preset.visits.Add(new ShiftVisit { guest = guests[index], orderMode = ShiftOrderMode.Random });
        }

        string error = preset.GetConfigurationError();
        if (error != null)
        {
            EditorUtility.DisplayDialog("Генератор смен", error, "OK");
            DestroyImmediate(preset);
            return;
        }

        string path = EditorUtility.SaveFilePanelInProject("Сохранить пресет смены", "Shift Preset", "asset", "");
        if (string.IsNullOrEmpty(path))
        {
            DestroyImmediate(preset);
            return;
        }

        AssetDatabase.CreateAsset(preset, AssetDatabase.GenerateUniqueAssetPath(path));
        AssetDatabase.SaveAssets();
        Selection.activeObject = preset;
        EditorGUIUtility.PingObject(preset);
    }
}
