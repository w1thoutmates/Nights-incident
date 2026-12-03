using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

public enum ShiftOrderMode { Fixed, Random }

[Serializable]
public sealed class ShiftSeconds
{
    [Min(0)] public int value;
    [Min(0)] public int randomMin;
    [Min(0)] public int randomMax;

    public ShiftSeconds(int value, int randomMin, int randomMax)
    {
        this.value = value;
        this.randomMin = randomMin;
        this.randomMax = randomMax;
    }
}

[Serializable]
public sealed class ShiftVisit
{
    public Customer guest;
    public ShiftOrderMode orderMode = ShiftOrderMode.Random;
    public RecipeData recipe;
    public bool overrideDrinkTime;
    [Min(0)] public int drinkSeconds = 24;
    [Tooltip("Разговор у стойки после расчёта, перед тем как гость уйдёт с напитком.")]
    public DialogueData[] afterPaymentDialogue;
}

[CreateAssetMenu(menuName = "Bar/Shift Preset")]
public sealed class ShiftPreset : ScriptableObject
{
    [Tooltip("Рецепты, которые гости могут заказать в эту смену.")]
    public List<RecipeData> menu = new List<RecipeData>();

    [Header("Темп смены")]
    [InspectorName("Между приходами")]
    [Tooltip("Минимальная пауза после появления предыдущего гостя. Свободный маршрут и место у стойки всё ещё обязательны.")]
    public ShiftSeconds arrivalInterval = new ShiftSeconds(20, 15, 25);

    [InspectorName("За напитком")]
    [Tooltip("Сколько гость проводит за напитком после завершения обслуживания и прихода к месту отдыха.")]
    public ShiftSeconds drinkTime = new ShiftSeconds(24, 18, 30);

    [InspectorName("Ожидание компании")]
    [Tooltip("Дополнительное время после напитка, если другой гость ещё может подсесть.")]
    public ShiftSeconds companyWait = new ShiftSeconds(12, 8, 15);

    [InspectorName("Беседа")]
    [Tooltip("Время беседы после встречи. Сохраняется и минимальное время за напитком.")]
    public ShiftSeconds conversation = new ShiftSeconds(14, 10, 18);

    [Tooltip("Одна строка соответствует одному обязательному визиту. Порядок строк задаёт порядок прихода.")]
    public List<ShiftVisit> visits = new List<ShiftVisit>();

    public string GetConfigurationError()
    {
        if (arrivalInterval == null || drinkTime == null || companyWait == null || conversation == null ||
            arrivalInterval.value < 0 || drinkTime.value < 0 || companyWait.value < 0 || conversation.value < 0)
            return "Проверь время между приходами, за напитком, ожидание компании и длительность беседы.";

        if (visits.Count > 0 && menu.Count == 0) return "Для визитов требуется хотя бы один рецепт.";
        var recipes = new HashSet<RecipeData>();
        foreach (RecipeData recipe in menu)
        {
            if (!recipe || !recipes.Add(recipe)) return "В меню есть пустой или повторяющийся рецепт.";
            if (recipe.entries == null || recipe.entries.Count == 0 ||
                !float.IsFinite(recipe.toleranceMl) || recipe.toleranceMl < 0f)
                return $"Проверь состав и допуск рецепта «{recipe.name}».";
            foreach (RecipeEntry entry in recipe.entries)
                if (entry == null || !entry.ingredient || !float.IsFinite(entry.ml) || entry.ml <= 0f)
                    return $"Проверь ингредиенты и их объёмы в рецепте «{recipe.name}».";
        }

        for (int i = 0; i < visits.Count; i++)
        {
            ShiftVisit visit = visits[i];
            if (visit == null || !visit.guest) return $"Визит {i + 1}: выбери префаб гостя.";
            if (visit.overrideDrinkTime && visit.drinkSeconds < 0)
                return $"Визит {i + 1}: время за напитком должно быть от нуля.";
            if (visit.orderMode == ShiftOrderMode.Fixed && !recipes.Contains(visit.recipe))
                return $"Визит {i + 1}: выбери рецепт из меню смены.";
        }
        return null;
    }

    internal PlannedVisit[] ResolveVisits()
    {
        var result = new PlannedVisit[visits.Count];
        for (int i = 0; i < visits.Count; i++)
        {
            ShiftVisit visit = visits[i];
            RecipeData recipe = visit.orderMode == ShiftOrderMode.Fixed ? visit.recipe : null;
            int seconds = visit.overrideDrinkTime ? visit.drinkSeconds : drinkTime.value;
            result[i] = new PlannedVisit(visit.guest, recipe, seconds, visit.afterPaymentDialogue);
        }
        return result;
    }

    internal readonly struct PlannedVisit
    {
        internal readonly Customer Guest;
        internal readonly RecipeData Recipe;
        internal readonly int DrinkSeconds;
        internal readonly DialogueData[] AfterPaymentDialogue;

        internal PlannedVisit(Customer guest, RecipeData recipe, int drinkSeconds, DialogueData[] afterPaymentDialogue)
        {
            Guest = guest;
            Recipe = recipe;
            DrinkSeconds = drinkSeconds;
            AfterPaymentDialogue = afterPaymentDialogue;
        }
    }
}
