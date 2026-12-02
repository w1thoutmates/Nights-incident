using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class SceneDialogueWindow : EditorWindow
{
    private static readonly string[] SpeakerRoles = { "Игрок", "Друг", "Гость / незнакомец" };
    private readonly HashSet<Object> _expanded = new HashSet<Object>();
    private Vector2 _scroll;
    private bool _showPresentation;

    [MenuItem("Tools/Bar/Диалоги сцены")]
    private static void Open()
    {
        var window = GetWindow<SceneDialogueWindow>("Диалоги сцены");
        window.minSize = new Vector2(460f, 280f);
    }

    private void OnHierarchyChange() => Repaint();

    private void OnGUI()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded) return;

        GameObject[] roots = scene.GetRootGameObjects();
        ShiftManager[] shifts = FindInScene<ShiftManager>(roots).ToArray();
        EditorGUILayout.LabelField(scene.name, EditorStyles.boldLabel);
        EditorGUILayout.Space();
        using var editScope = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode);
        using var scroll = new EditorGUILayout.ScrollViewScope(_scroll);
        _scroll = scroll.scrollPosition;

        DialogueManager manager = FindInScene<DialogueManager>(roots).FirstOrDefault();
        if (manager) DrawPresentation(manager);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Сюжетные реплики", EditorStyles.boldLabel);
        var storyTitles = GetStoryTitles(shifts);
        ShiftDialogueEvent[] story = FindInScene<ShiftDialogueEvent>(roots).ToArray();
        if (story.Length == 0) EditorGUILayout.LabelField("В сцене нет сюжетных диалогов.");
        for (int i = 0; i < story.Length; i++)
        {
            string title = storyTitles.TryGetValue(story[i], out string schedule)
                ? schedule : $"{story[i].gameObject.name} · без привязки к смене";
            if (!Foldout(story[i], title)) continue;
            using var data = new SerializedObject(story[i]);
            DrawProperty(data.FindProperty("letterDelay"), "Задержка между буквами");
            DrawDialogue(data.FindProperty("lines"), Speaker.Player);
            data.ApplyModifiedProperties();
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Посетители", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Реплики общие для всех гостей с одним рецептом.", EditorStyles.wordWrappedLabel);
        var recipes = new HashSet<RecipeData>();
        foreach (ShiftManager shift in shifts)
            DrawShiftRecipes(shift, recipes);
        foreach (CustomerSpawner spawner in FindInScene<CustomerSpawner>(roots))
            if (spawner.availableRecipes != null)
                foreach (RecipeData recipe in spawner.availableRecipes)
                    if (recipe) recipes.Add(recipe);
        foreach (RecipeData recipe in recipes.OrderBy(recipe => recipe.name))
        {
            if (!Foldout(recipe, $"{recipe.drinkName} ({recipe.name})")) continue;
            using var data = new SerializedObject(recipe);
            EditorGUILayout.LabelField("При заказе", EditorStyles.miniBoldLabel);
            DrawDialogue(data.FindProperty(nameof(RecipeData.orderDialogue)), Speaker.Unknown);
            EditorGUILayout.LabelField("После оплаты", EditorStyles.miniBoldLabel);
            DrawDialogue(data.FindProperty(nameof(RecipeData.paymentDialogue)), Speaker.Unknown);
            data.ApplyModifiedProperties();
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Телефонные звонки", EditorStyles.boldLabel);
        foreach (BarPhone phone in FindInScene<BarPhone>(roots))
            DrawPhone(phone);
    }

    private static IEnumerable<T> FindInScene<T>(GameObject[] roots) where T : Behaviour =>
        roots.SelectMany(root => root.GetComponentsInChildren<T>()).Where(component => component.isActiveAndEnabled);

    private static Dictionary<ShiftDialogueEvent, string> GetStoryTitles(ShiftManager[] shifts)
    {
        var titles = new Dictionary<ShiftDialogueEvent, string>();
        foreach (ShiftManager shift in shifts)
        {
            using var data = new SerializedObject(shift);
            SerializedProperty days = data.FindProperty("days");
            for (int day = 0; day < days.arraySize; day++)
            {
                SerializedProperty events = days.GetArrayElementAtIndex(day).FindPropertyRelative("events");
                for (int i = 0; i < events.arraySize; i++)
                {
                    SerializedProperty cue = events.GetArrayElementAtIndex(i);
                    if (!(cue.FindPropertyRelative("story").objectReferenceValue is ShiftDialogueEvent story)) continue;
                    string timing = cue.FindPropertyRelative("trigger").enumValueIndex switch
                    {
                        0 => "перед открытием",
                        1 => $"после обслуживания гостей ({cue.FindPropertyRelative("servedGuests").intValue})",
                        _ => "после ухода гостей"
                    };
                    string title = $"Смена {day + 1}, событие {i + 1} · {timing}";
                    titles[story] = titles.TryGetValue(story, out string previous) ? $"{previous} / {title}" : title;
                }
            }
        }
        return titles;
    }

    private bool Foldout(Object target, string title)
    {
        bool open = EditorGUILayout.Foldout(_expanded.Contains(target), title, true);
        if (open) _expanded.Add(target);
        else _expanded.Remove(target);
        return open;
    }

    private void DrawPresentation(DialogueManager manager)
    {
        _showPresentation = EditorGUILayout.Foldout(_showPresentation, "Имена и разметка диалога", true);
        if (!_showPresentation) return;

        using var data = new SerializedObject(manager);
        DrawProperty(data.FindProperty("playerName"), "Игрок");
        DrawProperty(data.FindProperty("friendName"), "Друг");
        DrawProperty(data.FindProperty("unknownName"), "Гость / незнакомец");
        DrawProperty(data.FindProperty(nameof(DialogueManager.subText)), "Текст реплики");
        DrawProperty(data.FindProperty("speakerText"), "Отдельный текст имени");
        DrawProperty(data.FindProperty("panelRoot"), "Блок диалога");
        DrawProperty(data.FindProperty("panelWidth"), "Макс. ширина блока");
        data.ApplyModifiedProperties();
    }

    private static void DrawShiftRecipes(ShiftManager shift, HashSet<RecipeData> recipes)
    {
        using var data = new SerializedObject(shift);
        SerializedProperty days = data.FindProperty("days");
        for (int day = 0; day < days.arraySize; day++)
        {
            var preset = days.GetArrayElementAtIndex(day).FindPropertyRelative("preset").objectReferenceValue as ShiftPreset;
            if (!preset) continue;

            var visits = new List<string>();
            foreach (RecipeData recipe in preset.menu)
                if (recipe) recipes.Add(recipe);
            foreach (ShiftVisit visit in preset.visits)
            {
                if (visit == null) continue;
                if (visit.orderMode == ShiftOrderMode.Fixed && visit.recipe)
                {
                    recipes.Add(visit.recipe);
                    visits.Add(visit.recipe.drinkName);
                }
                else
                {
                    visits.Add("случайный из меню");
                }
            }
            if (visits.Count > 0)
                EditorGUILayout.LabelField($"Смена {day + 1}, заказы по порядку — {string.Join(" → ", visits)}",
                    EditorStyles.wordWrappedMiniLabel);
        }
    }

    private static void DrawDialogue(SerializedProperty lines, Speaker defaultSpeaker)
    {
        var targets = new LineTargets(lines);
        if (lines.arraySize == 0)
            EditorGUILayout.LabelField("Список пуст.", EditorStyles.miniLabel);
        for (int i = 0; i < lines.arraySize; i++)
        {
            SerializedProperty line = lines.GetArrayElementAtIndex(i);
            using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Реплика {i + 1}", EditorStyles.miniBoldLabel);
                using (new EditorGUI.DisabledScope(i == 0))
                    if (GUILayout.Button("↑", GUILayout.Width(28f)))
                    {
                        lines.MoveArrayElement(i, i - 1);
                        return;
                    }
                using (new EditorGUI.DisabledScope(i == lines.arraySize - 1))
                    if (GUILayout.Button("↓", GUILayout.Width(28f)))
                    {
                        lines.MoveArrayElement(i, i + 1);
                        return;
                    }
                if (GUILayout.Button("Удалить", GUILayout.Width(70f)))
                {
                    lines.DeleteArrayElementAtIndex(i);
                    return;
                }
            }

            DrawProperty(line.FindPropertyRelative(nameof(DialogueData.Text)), "Текст");
            var role = line.FindPropertyRelative(nameof(DialogueData.Speaker));
            int selectedRole = EditorGUILayout.Popup("Роль по умолчанию", role.enumValueIndex, SpeakerRoles);
            if (selectedRole != role.enumValueIndex) role.enumValueIndex = selectedRole;
            DrawProperty(line.FindPropertyRelative(nameof(DialogueData.SpeakerName)), "Имя для этой реплики");
            DrawProperty(line.FindPropertyRelative(nameof(DialogueData.HideSpeaker)), "Скрыть имя");
            line.isExpanded = EditorGUILayout.Foldout(line.isExpanded, "Ответы и переход", true);
            if (line.isExpanded)
            {
                DrawTransition(line.FindPropertyRelative(nameof(DialogueData.Next)), "Если нет доступных ответов", targets);
                DrawChoices(line.FindPropertyRelative(nameof(DialogueData.Choices)), targets);
                DrawProperty(line.FindPropertyRelative(nameof(DialogueData.TextColor)), "Цвет реплики");
            }
        }
        if (!GUILayout.Button("Добавить реплику")) return;
        int nextId = targets.NewId();
        int index = lines.arraySize;
        lines.arraySize++;
        var added = lines.GetArrayElementAtIndex(index);
        added.FindPropertyRelative(nameof(DialogueData.DialogueID)).intValue = nextId;
        added.FindPropertyRelative(nameof(DialogueData.Speaker)).enumValueIndex = (int)defaultSpeaker;
        added.FindPropertyRelative(nameof(DialogueData.SpeakerName)).stringValue = string.Empty;
        added.FindPropertyRelative(nameof(DialogueData.HideSpeaker)).boolValue = false;
        added.FindPropertyRelative(nameof(DialogueData.Text)).stringValue = string.Empty;
        added.FindPropertyRelative(nameof(DialogueData.TextColor)).colorValue = Color.white;
        var next = added.FindPropertyRelative(nameof(DialogueData.Next));
        next.FindPropertyRelative(nameof(DialogueTransition.Mode)).enumValueIndex = 0;
        next.FindPropertyRelative(nameof(DialogueTransition.TargetId)).intValue = 0;
        added.FindPropertyRelative(nameof(DialogueData.Choices)).ClearArray();
        added.isExpanded = false;
    }

    private static void DrawChoices(SerializedProperty choices, LineTargets targets)
    {
        for (int i = 0; i < choices.arraySize; i++)
        {
            SerializedProperty choice = choices.GetArrayElementAtIndex(i);
            using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Ответ {i + 1}", EditorStyles.miniBoldLabel);
                if (GUILayout.Button("Удалить", GUILayout.Width(70f)))
                {
                    choices.DeleteArrayElementAtIndex(i);
                    return;
                }
            }
            DrawProperty(choice.FindPropertyRelative(nameof(DialogueChoice.Text)), "Текст кнопки");
            DrawTransition(choice.FindPropertyRelative(nameof(DialogueChoice.Next)), "После выбора", targets);
            DrawProperty(choice.FindPropertyRelative(nameof(DialogueChoice.Conditions)), "Условия показа", true);
            DrawProperty(choice.FindPropertyRelative(nameof(DialogueChoice.Effects)), "Изменения флагов", true);
        }

        if (!GUILayout.Button("Добавить ответ")) return;
        int index = choices.arraySize;
        choices.arraySize++;
        SerializedProperty added = choices.GetArrayElementAtIndex(index);
        added.FindPropertyRelative(nameof(DialogueChoice.Text)).stringValue = string.Empty;
        added.FindPropertyRelative(nameof(DialogueChoice.Conditions)).ClearArray();
        added.FindPropertyRelative(nameof(DialogueChoice.Effects)).ClearArray();
        SerializedProperty next = added.FindPropertyRelative(nameof(DialogueChoice.Next));
        next.FindPropertyRelative(nameof(DialogueTransition.Mode)).enumValueIndex = (int)DialogueTransition.Destination.NextLine;
        next.FindPropertyRelative(nameof(DialogueTransition.TargetId)).intValue = 0;
    }

    private static void DrawTransition(SerializedProperty transition, string label, LineTargets targets)
    {
        SerializedProperty mode = transition.FindPropertyRelative(nameof(DialogueTransition.Mode));
        SerializedProperty id = transition.FindPropertyRelative(nameof(DialogueTransition.TargetId));
        int selected = mode.enumValueIndex switch
        {
            (int)DialogueTransition.Destination.NextLine => 0,
            (int)DialogueTransition.Destination.EndDialogue => 1,
            _ => targets.Find(id.intValue)
        };
        bool invalid = selected < 0;
        string[] labels = targets.Labels;
        if (invalid)
        {
            selected = labels.Length;
            labels = labels.Append($"Переход требует правки (ID {id.intValue})").ToArray();
        }
        int option = EditorGUILayout.Popup(label, selected, labels);
        if (option == selected) return;

        mode.enumValueIndex = (int)(option switch
        {
            0 => DialogueTransition.Destination.NextLine,
            1 => DialogueTransition.Destination.EndDialogue,
            _ => DialogueTransition.Destination.DialogueId
        });
        if (option >= 2) id.intValue = targets.GetOrAssignId(option);
    }

    private sealed class LineTargets
    {
        private readonly List<SerializedProperty> _allIds = new List<SerializedProperty>();
        private readonly List<SerializedProperty> _targets = new List<SerializedProperty>();
        public string[] Labels { get; }

        public LineTargets(SerializedProperty lines)
        {
            var labels = new List<string> { "Следующая реплика", "Завершить разговор" };
            for (int i = 0; i < lines.arraySize; i++)
            {
                SerializedProperty line = lines.GetArrayElementAtIndex(i);
                SerializedProperty id = line.FindPropertyRelative(nameof(DialogueData.DialogueID));
                _allIds.Add(id);
                string text = line.FindPropertyRelative(nameof(DialogueData.Text)).stringValue;
                if (string.IsNullOrWhiteSpace(text)) continue;
                text = text.Trim().Replace('\r', ' ').Replace('\n', ' ').Replace('/', '∕');
                if (text.Length > 52) text = text.Substring(0, 52) + "…";
                _targets.Add(id);
                labels.Add($"{i + 1}. {text}");
            }
            Labels = labels.ToArray();
        }

        public int Find(int id)
        {
            int index = _targets.FindIndex(target => target.intValue == id);
            return index >= 0 && _targets.Count(target => target.intValue == id) == 1 ? index + 2 : -1;
        }

        public int GetOrAssignId(int option)
        {
            SerializedProperty target = _targets[option - 2];
            if (Find(target.intValue) < 0) target.intValue = NewId();
            return target.intValue;
        }

        public int NewId()
        {
            var used = new HashSet<int>(_allIds.Select(id => id.intValue));
            int id = 0;
            while (used.Contains(id)) id++;
            return id;
        }
    }

    private static void DrawPhone(BarPhone phone)
    {
        using var data = new SerializedObject(phone);
        SerializedProperty calls = data.FindProperty("calls");
        if (calls.arraySize == 0) EditorGUILayout.LabelField("Звонки не настроены.");
        for (int i = 0; i < calls.arraySize; i++)
        {
            SerializedProperty call = calls.GetArrayElementAtIndex(i);
            SerializedProperty contactProperty = call.FindPropertyRelative(nameof(PhoneCallCue.contact));
            var contact = contactProperty.objectReferenceValue as PhoneContact;
            string name = contact ? contact.displayName : "Без контакта";
            int day = call.FindPropertyRelative(nameof(PhoneCallCue.day)).intValue;
            string schedule = day > 0 ? $"смена {day}" : "все смены";
            call.isExpanded = EditorGUILayout.Foldout(call.isExpanded, $"{i + 1}. {name} · {schedule}", true);
            if (!call.isExpanded) continue;

            using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            DrawProperty(contactProperty, "Контакт");
            contact = contactProperty.objectReferenceValue as PhoneContact;
            if (contact)
            {
                using var contactData = new SerializedObject(contact);
                DrawProperty(contactData.FindProperty(nameof(PhoneContact.displayName)), "Имя контакта");
                contactData.ApplyModifiedProperties();
            }
            SerializedProperty lines = call.FindPropertyRelative(nameof(PhoneCallCue.lines));
            for (int lineIndex = 0; lineIndex < lines.arraySize; lineIndex++)
            {
                SerializedProperty line = lines.GetArrayElementAtIndex(lineIndex);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"Реплика {lineIndex + 1}", EditorStyles.miniBoldLabel);
                    if (GUILayout.Button("Удалить", GUILayout.Width(70f)))
                    {
                        lines.DeleteArrayElementAtIndex(lineIndex);
                        break;
                    }
                }
                DrawProperty(line.FindPropertyRelative(nameof(PhoneLine.text)), "Текст");
                DrawProperty(line.FindPropertyRelative(nameof(PhoneLine.voice)), "Озвучка");
                DrawProperty(line.FindPropertyRelative(nameof(PhoneLine.seconds)), "Минимальная длительность, с");
            }
            if (GUILayout.Button("Добавить реплику звонка"))
            {
                int index = lines.arraySize;
                lines.arraySize++;
                SerializedProperty line = lines.GetArrayElementAtIndex(index);
                line.FindPropertyRelative(nameof(PhoneLine.text)).stringValue = string.Empty;
                line.FindPropertyRelative(nameof(PhoneLine.voice)).objectReferenceValue = null;
                line.FindPropertyRelative(nameof(PhoneLine.seconds)).floatValue = 4f;
            }
        }
        data.ApplyModifiedProperties();
    }

    private static void DrawProperty(SerializedProperty property, string label, bool children = false)
    {
        if (property != null) EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip), children);
    }
}
