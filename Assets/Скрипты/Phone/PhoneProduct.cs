using UnityEngine;

[CreateAssetMenu(menuName = "Bar/Phone/Product")]
public sealed class PhoneProduct : ScriptableObject
{
    public enum Fulfilment { IngredientDelivery, BarUpgrade }

    public string displayName;
    [TextArea] public string description;
    [Min(0)] public int price;
    [Tooltip("Первая смена, в которую товар можно купить.")]
    [Min(1)] public int availableFromShift = 1;
    public Fulfilment fulfilment;
    [Tooltip("Для доставки — префаб бутылки. Для оснащения — префаб, если не указан готовый объект сцены.")]
    public GameObject prefab;
    [Min(0)] public float deliverySeconds = 30;
}
