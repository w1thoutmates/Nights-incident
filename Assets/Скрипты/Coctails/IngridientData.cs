using UnityEngine;

[CreateAssetMenu(menuName = "Bar/Ingredient")]
public class IngredientData : ScriptableObject
{
    public string displayName = "Ingredient";
    public Color liquidColor = Color.white;
    public bool isAlcohol;

    [Tooltip("Материал жидкости в стакане, когда ингредиент налит без примесей.")]
    public Material pureLiquidMaterial;
    [Min(1f)] public float pureLiquidHeightScale = 1f;
    public Material pureLiquidGlassMaterial;

    [Tooltip("Вязкость струи для визуала: 0 — вода, 1 — густой сироп.")]
    [Range(0f, 1f)] public float pourViscosity = 0.25f;
}
