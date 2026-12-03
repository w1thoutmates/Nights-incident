using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

public class ObjectiveManager : MonoBehaviour
{
    [Header("Main objective")]
    public TextMeshProUGUI bigRedText;
    public TextMeshProUGUI[] smallYellowText;

    private readonly List<IngredientData> _ingredients = new List<IngredientData>();
    private readonly List<string> _steps = new List<string>();
    private readonly StringBuilder _lastLabel = new StringBuilder();
    private RecipeData _recipeObjective;
    private Container _recipeVessel;
    private Container _transferShaker;
    private string _guestLabel;

    private void Awake() => ResetAll();

    private void LateUpdate()
    {
        if (!_recipeObjective) return;
        if (!ReferenceEquals(_recipeVessel, null) && !_recipeVessel)
        {
            SetRecipeVessel(null);
            UpdateRecipeSteps();
        }
        else if (!ReferenceEquals(_transferShaker, null) && !_transferShaker)
        {
            UpdateRecipeSteps();
        }
    }

    private void OnDestroy() => SetRecipeVessel(null);

    public void ShowRecipeObjective(RecipeData recipe, string guestLabel = null)
    {
        if (!recipe) return;
        ResetAll();
        SetBigRedText(recipe.drinkName);
        _recipeObjective = recipe;
        _guestLabel = guestLabel;
        _ingredients.Clear();
        foreach (RecipeEntry entry in recipe.entries)
            if (entry?.ingredient && !_ingredients.Contains(entry.ingredient))
                _ingredients.Add(entry.ingredient);
        UpdateRecipeSteps();
    }

    internal void TrackRecipeVessel(Container vessel, bool receivedPour = false, Container pourSource = null)
    {
        if (!_recipeObjective || !vessel || vessel.IsDirty) return;
        if (!receivedPour && (vessel == _transferShaker ||
            (_recipeVessel && _recipeVessel.Total > .5f && vessel.Total <= .5f))) return;
        if (vessel == _recipeVessel) return;

        bool transferring = receivedPour && _recipeObjective.requiresShake && !vessel.isShaker &&
            vessel.IsShaken && pourSource && pourSource.isShaker && pourSource.IsShaken &&
            (pourSource == _recipeVessel || pourSource == _transferShaker);
        SetRecipeVessel(vessel);
        if (transferring) SetTransferShaker(pourSource);
        UpdateRecipeSteps();
    }

    private void SetRecipeVessel(Container vessel)
    {
        SetTransferShaker(null);
        if (!ReferenceEquals(_recipeVessel, null)) _recipeVessel.ContentsChanged -= UpdateRecipeSteps;
        _recipeVessel = vessel;
        if (vessel) vessel.ContentsChanged += UpdateRecipeSteps;
    }

    private void SetTransferShaker(Container shaker)
    {
        if (!ReferenceEquals(_transferShaker, null)) _transferShaker.ContentsChanged -= UpdateRecipeSteps;
        _transferShaker = shaker;
        if (shaker) shaker.ContentsChanged += UpdateRecipeSteps;
    }

    private void UpdateRecipeSteps()
    {
        if (!_recipeObjective) return;

        if (!ReferenceEquals(_transferShaker, null) &&
            (!_transferShaker || !_transferShaker.IsShaken || !_recipeVessel || !_recipeVessel.IsShaken))
            SetTransferShaker(null);

        if (smallYellowText == null || smallYellowText.Length == 0) return;

        _steps.Clear();
        foreach (IngredientData ingredient in _ingredients)
        {
            float required = _recipeObjective.RequiredAmount(ingredient);
            float actual = _recipeVessel ? _recipeVessel.GetAmount(ingredient) : 0f;
            // During a transfer, the same mix is split between the shaker and the glass.
            if (_transferShaker) actual += _transferShaker.GetAmount(ingredient);
            int status = _recipeObjective.ComparePortion(ingredient, actual);
            string portion = $"{ingredient.displayName} {Mathf.RoundToInt(actual)}/{Mathf.RoundToInt(required)} мл";
            if (status > 0) portion = $"<color=#FF9E87>{portion} — перелив</color>";
            _steps.Add(Step(portion, status == 0));
        }

        bool ready = _recipeVessel && !_recipeVessel.isShaker && _recipeVessel.Total >= 1f &&
            _recipeVessel.GetRecipeMismatch(_recipeObjective) == null;

        if (_recipeObjective.requiresShake)
        {
            bool shaken = _recipeVessel && _recipeVessel.IsShaken;
            _steps.Add(Step("Встряхнуть в шейкере", shaken));
            _steps.Add(Step("Перелить в стакан", ready));
        }

        IngredientData extra = _recipeVessel ? _recipeVessel.GetExtraIngredient(_recipeObjective) : null;
        if (!extra && _transferShaker) extra = _transferShaker.GetExtraIngredient(_recipeObjective);
        if (extra) _steps.Add($"<color=#FF9E87>Лишний ингредиент: {extra.displayName}</color>");

        string serve = string.IsNullOrEmpty(_guestLabel) ? "Подать напиток" : $"Подать напиток • {_guestLabel}";

        _steps.Add(ready ? $"<color=#9AE8B2>{serve}</color>" : serve);

        for (int i = 0; i < smallYellowText.Length; i++)
        {
            string step = i < _steps.Count ? _steps[i] : string.Empty;
            if (i == smallYellowText.Length - 1 && i + 1 < _steps.Count)
            {
                _lastLabel.Clear().Append(step);
                for (int n = i + 1; n < _steps.Count; n++) _lastLabel.Append("\n* ").Append(_steps[n]);
                step = _lastLabel.ToString();
            }

            SetSmallYellowText(i, step);
        }
    }

    private static string Step(string text, bool complete) =>
        complete ? $"<color=#FFFFFF>✓ {text}</color>" : text;

    public void ClearRecipeObjective(RecipeData recipe)
    {
        if (_recipeObjective && _recipeObjective == recipe) ResetAll();
    }

    public void SetBigRedText(string text)
    {
        _recipeObjective = null;
        SetRecipeVessel(null);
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
        for (int i = 0; i < smallYellowText.Length; i++) ResetSmallYellowText(i);
    }

    private static void SetLabel(TMP_Text label, string text)
    {
        if (!label) return;
        string value = string.IsNullOrWhiteSpace(text) ? string.Empty : $"* {text}";
        if (label.text != value) label.text = value;
    }
}
