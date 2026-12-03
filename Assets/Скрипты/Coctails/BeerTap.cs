using UnityEngine;

[DisallowMultipleComponent]
public sealed class BeerTap : MonoBehaviour
{
    [SerializeField] private RecipeData beerRecipe;
    [SerializeField, Min(1f)] private float pourRate = 80f;
    [SerializeField] private Vector3 outletLocal;
    [SerializeField, Min(.01f)] private float rimGap = .035f;

    private bool _firstOrderTaken;

    private RecipeEntry Portion => beerRecipe && beerRecipe.entries?.Count == 1 ? beerRecipe.entries[0] : null;
    internal IngredientData Ingredient => Portion?.ingredient;
    internal RecipeData Recipe => isActiveAndEnabled && Ingredient ? beerRecipe : null;
    internal Vector3 Outlet => transform.TransformPoint(outletLocal);
    internal Vector3 GlassRim => Outlet - Vector3.up * rimGap;

    internal RecipeData TakeFirstOrder()
    {
        RecipeData recipe = Recipe;
        if (!recipe || _firstOrderTaken) return null;
        _firstOrderTaken = true;
        return recipe;
    }

    internal bool Accepts(Container glass) => Recipe && glass && !glass.IsDirty && !glass.isShaker &&
        glass.Total <= glass.GetAmount(Ingredient);

    internal float Remaining(Container glass) => Mathf.Max(0f, Mathf.Min(Portion.ml, glass.capacity) - glass.Total);

    internal bool Pour(Container glass, float seconds)
    {
        return Accepts(glass) && glass.Add(Ingredient, Mathf.Min(Remaining(glass), pourRate * seconds));
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(Outlet, GlassRim);
        Gizmos.DrawWireSphere(GlassRim, .015f);
    }
}
