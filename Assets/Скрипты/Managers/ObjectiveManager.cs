using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class ObjectiveManager : MonoBehaviour
{
    [Header("Main objective")]
    public TextMeshProUGUI bigRedText;
    public TextMeshProUGUI[] smallYellowText;

    private RecipeData _recipeObjective;

    private void Awake() => ResetAll();

    public void ShowRecipeObjective(RecipeData recipe, string guestLabel = null)
    {
        if (!recipe) return;
        ResetAll();
        SetBigRedText(recipe.drinkName);
        var steps = new List<string>();
        foreach (RecipeEntry entry in recipe.entries)
            if (entry != null && entry.ingredient)
                steps.Add($"{entry.ingredient.displayName} {Mathf.RoundToInt(entry.ml)} ml");
        if (recipe.requiresShake) steps.Add("Shake and pour into a glass");
        steps.Add(string.IsNullOrEmpty(guestLabel) ? "Serve the guest" : $"Serve {guestLabel}");

        if (smallYellowText != null && smallYellowText.Length > 0)
        {
            for (int i = 0; i < steps.Count && i < smallYellowText.Length; i++)
            {
                string step = i == smallYellowText.Length - 1 && i < steps.Count - 1
                    ? string.Join("\n* ", steps.GetRange(i, steps.Count - i))
                    : steps[i];
                SetSmallYellowText(i, step);
            }
        }
        _recipeObjective = recipe;
    }

    public void ClearRecipeObjective(RecipeData recipe)
    {
        if (_recipeObjective && _recipeObjective == recipe) ResetAll();
    }

    public void SetBigRedText(string text)
    {
        _recipeObjective = null;
        SetLabel(bigRedText, text);
    }

    public void SetSmallYellowText(int index, string text)
    {
        if (smallYellowText != null && index >= 0 && index < smallYellowText.Length)
            SetLabel(smallYellowText[index], text);
    }

    public void ResetBigRedText() => SetBigRedText(string.Empty);
    public void ResetSmallYellowText(int index) => SetSmallYellowText(index, string.Empty);

    public void ResetAll()
    {
        ResetBigRedText();
        if (smallYellowText == null) return;
        for (int i = 0; i < smallYellowText.Length; i++)
            ResetSmallYellowText(i);
    }

    private static void SetLabel(TMP_Text label, string text)
    {
        if (!label) return;
        label.text = string.IsNullOrWhiteSpace(text) ? string.Empty : $"* {text}";
    }
}
