using System.Collections.Generic;
using System.Text;
using UnityEngine;

[System.Serializable]
public class RecipeEntry
{
    public IngredientData ingredient;
    public float ml = 30f;
}

[CreateAssetMenu(menuName = "Bar/Recipe")]
public class RecipeData : ScriptableObject
{
    public string drinkName = "Cocktail";
    public List<RecipeEntry> entries = new List<RecipeEntry>();
    public bool requiresShake = true;
    public int price = 10;

    [Tooltip("Допустимая погрешность по каждому ингредиенту, мл")]
    public float toleranceMl = 5f;

    [Tooltip("Optional dialogue lines for the guest placing this order.")]
    public DialogueData[] orderDialogue;

    [Tooltip("Диалог гостя после оплаты. Пустой список использует стандартную реплику с суммой.")]
    public DialogueData[] paymentDialogue;

    public DialogueData[] GetOrderDialogue()
    {
        if (orderDialogue != null && orderDialogue.Length > 0) return orderDialogue;
        return new[] { new DialogueData { Speaker = Speaker.Unknown, Text = $"{drinkName}, please." } };
    }

    public DialogueData[] GetPaymentDialogue(int paid)
    {
        if (paymentDialogue != null && paymentDialogue.Length > 0) return paymentDialogue;
        string line = paid > 0 ? $"Thanks. I paid ${paid}." : "Thanks. I haven't paid anything.";
        return new[] { new DialogueData { Speaker = Speaker.Unknown, Text = line } };
    }

    public bool Contains(IngredientData ing)
    {
        foreach (var e in entries)
            if (e.ingredient == ing) return true;
        return false;
    }

    public float RequiredAmount(IngredientData ingredient)
    {
        float total = 0f;
        foreach (RecipeEntry entry in entries)
            if (entry?.ingredient == ingredient) total += entry.ml;
        return total;
    }

    public float TotalMl()
    {
        float t = 0f;
        foreach (var e in entries) t += e.ml;
        return t;
    }

    public string GetRecipeText()
    {
        StringBuilder sb = new StringBuilder(drinkName);

        for (int i = 0; i < entries.Count; i++)
        {
            RecipeEntry e = entries[i];
            if (e == null || e.ingredient == null) continue;

            sb.Append('\n')
              .Append(e.ingredient.displayName)
              .Append(' ')
              .Append(Mathf.RoundToInt(e.ml))
              .Append(" ml");
        }

        if (requiresShake) sb.Append("\nshake");
        sb.Append('\n').Append(price).Append(" $");

        return sb.ToString();
    }
}
