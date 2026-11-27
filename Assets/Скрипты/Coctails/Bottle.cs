using UnityEngine;

public class Bottle : Usable
{
    public IngredientData ingredient;
    public float pourRate = 30f;

    [Tooltip("Поворот модели вокруг вертикальной оси в руках, чтобы этикетка смотрела на игрока.")]
    [Range(-180f, 180f)]
    public float heldLabelYaw = 180f;

    private void Awake()
    {
        CachePourSpoutFromRenderers(0.12f);
    }

    public override float VisualPourRate => pourRate;
    public override float VisualPourViscosity => ingredient != null ? ingredient.pourViscosity : 0.25f;

    public override Color GetLiquidColor()
    {
        return ingredient != null ? ingredient.liquidColor : Color.white;
    }

    public override bool HasLiquidForPour()
    {
        return ingredient != null;
    }

    public override void PourTo(Container target, float dt)
    {
        if (target != null && ingredient != null) target.Add(ingredient, pourRate * dt);
    }
}
