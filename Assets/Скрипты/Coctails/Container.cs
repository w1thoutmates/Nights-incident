using System.Text;
using System.Collections.Generic;
using UnityEngine;

public class Container : Usable
{
    [Header("Параметры")]
    public float capacity = 300f;
    public bool isShaker;
    public float shakeTimeRequired = 3f;
    public float pourRate = 40f;

    [Header("Визуал жидкости")]
    public Transform liquidTransform;
    public Renderer liquidRenderer;
    public string liquidChildName = "Liquid";

    [SerializeField] private Material dirtyGlassMaterial;

    [Header("Приём струи")]
    [Tooltip("Локальный внутренний радиус отверстия, через которое проходит струя.")]
    [Min(0f)] public float pourOpeningRadius = 0.04f;

    [Tooltip("Локальная глубина от кромки до внутреннего дна. Ноль — контакт на уровне отверстия.")]
    [Min(0f)] public float pourInteriorDepth = 0.118f;

    internal event System.Action ContentsChanged;

    public bool IsDirty { get; private set; }
    public bool IsShaken { get; private set; }
    public float ShakeProgress => IsShaken ? 1f :
        shakeTimeRequired > 0f ? Mathf.Clamp01(shakeTimer / shakeTimeRequired) : 0f;

    public float Total
    {
        get { float t = 0f; foreach (var v in contents.Values) t += v; return t; }
    }

    readonly Dictionary<IngredientData, float> contents = new Dictionary<IngredientData, float>();
    float shakeTimer;

    private MaterialPropertyBlock _liquidProperties;
    private Material _defaultLiquidMaterial;
    private Renderer _glassRenderer;
    private Material _defaultGlassMaterial;

    float baseScaleY = 1f;
    float meshMinY = -0.5f;
    float bottomY;
    bool hasGeometry;

    void Awake()
    {
        FindLiquid();
        if (liquidRenderer) _defaultLiquidMaterial = liquidRenderer.sharedMaterial;
        if (!isShaker && TryGetComponent(out _glassRenderer)) _defaultGlassMaterial = _glassRenderer.sharedMaterial;
        CacheGeometry();
        UpdateVisual();
        CachePourSpoutFromRenderers(0.85f, liquidTransform);
    }

    public override float VisualPourRate => pourRate;

    public override float VisualPourViscosity
    {
        get
        {
            float total = 0f;
            float weighted = 0f;
            foreach (var entry in contents)
            {
                total += entry.Value;
                weighted += entry.Key.pourViscosity * entry.Value;
            }
            return total > 0.01f ? weighted / total : base.VisualPourViscosity;
        }
    }

    public float GetPourContactHeight(Matrix4x4 worldToOpening)
    {
        float bottom = -pourInteriorDepth;
        if (liquidTransform == null || liquidRenderer == null || !liquidTransform.gameObject.activeInHierarchy)
            return bottom;

        Bounds bounds = liquidRenderer.localBounds;
        Vector3 localTop = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
        Vector3 worldTop = liquidTransform.TransformPoint(localTop);
        return Mathf.Clamp(worldToOpening.MultiplyPoint3x4(worldTop).y, bottom, 0f);
    }

    public override Color GetLiquidColor()
    {
        float total = Total;
        if (total <= 0.01f) return Color.white;

        Color c = Color.clear;
        foreach (var kv in contents)
        {
            c += kv.Key.liquidColor * (kv.Value / total);
        }

        return c;
    }

    public override bool HasLiquidForPour()
    {
        return Total > 0.5f;
    }

    internal float AlcoholicPortions
    {
        get
        {
            if (isShaker || IsDirty || capacity <= 0f) return 0f;
            foreach (var entry in contents)
                if (entry.Key && entry.Key.isAlcohol && entry.Value > 0f)
                    return Mathf.Clamp01(Total / capacity);

            return 0f;
        }
    }

    public float GetAmount(IngredientData ingredient)
    {
        return ingredient && contents.TryGetValue(ingredient, out float ml) ? ml : 0f;
    }

    void FindLiquid()
    {
        if (liquidTransform != null)
        {
            if (liquidRenderer == null) liquidRenderer = liquidTransform.GetComponent<Renderer>();
            return;
        }

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i].transform == transform) continue;

            string n = renderers[i].gameObject.name;
            bool byName = n == liquidChildName || n.ToLowerInvariant().Contains("liquid");
            if (!byName) continue;

            liquidTransform = renderers[i].transform;
            liquidRenderer = renderers[i];
            return;
        }
    }

    void CacheGeometry()
    {
        hasGeometry = false;

        if (liquidTransform == null)
        {
            liquidTransform = null;
            return;
        }

        if (liquidRenderer == null) liquidRenderer = liquidTransform.GetComponent<Renderer>();
        if (liquidRenderer == null) return;

        baseScaleY = liquidTransform.localScale.y;
        if (Mathf.Abs(baseScaleY) < 0.00001f) baseScaleY = 1f;

        Bounds lb = liquidRenderer.localBounds;
        float h = lb.size.y;
        if (h <= 0.00001f)
        {
            h = 1f;
            lb = new Bounds(Vector3.zero, Vector3.one);
        }

        meshMinY = lb.center.y - h * 0.5f;
        bottomY = liquidTransform.localPosition.y + meshMinY * baseScaleY;
        hasGeometry = true;
    }

    public bool Add(IngredientData ing, float ml)
    {
        if (!AddInternal(ing, ml)) return false;
        IsShaken = false;
        shakeTimer = 0f;
        UpdateVisual();
        ContentsChanged?.Invoke();
        return true;
    }

    bool AddInternal(IngredientData ing, float ml)
    {
        float space = capacity - Total;
        if (IsDirty || space <= 0f || ml <= 0f) return false;
        ml = Mathf.Min(ml, space);
        contents.TryGetValue(ing, out float cur);
        contents[ing] = cur + ml;
        return true;
    }

    public void PourInto(Container target, float ml)
    {
        float total = Total;
        if (IsDirty || !target || target.IsDirty || total <= 0.01f || target == this) return;
        ml = Mathf.Min(ml, total, target.capacity - target.Total);
        if (ml <= 0f) return;

        bool targetWasEmpty = target.Total <= 0.01f;
        float ratio = ml / total;
        foreach (var key in new List<IngredientData>(contents.Keys))
        {
            float part = contents[key] * ratio;
            contents[key] -= part;
            target.AddInternal(key, part);
        }
        target.IsShaken = IsShaken && (targetWasEmpty || target.IsShaken);
        target.shakeTimer = 0f;

        if (Total <= 0.5f) Clear();
        else
        {
            UpdateVisual();
            ContentsChanged?.Invoke();
        }
        target.UpdateVisual();
        target.ContentsChanged?.Invoke();
    }

    public string GetMeasureText()
    {
        var text = new StringBuilder();
        foreach (var entry in contents)
        {
            if (entry.Value <= 0.5f) continue;
            if (text.Length > 0) text.Append("  |  ");
            text.Append(entry.Key.displayName).Append(' ').Append(Mathf.RoundToInt(entry.Value)).Append(" мл");
        }
        return text.ToString();
    }

    internal void MarkDirty()
    {
        IsDirty = true;
        Clear();
    }

    internal bool TryWash()
    {
        if (!IsDirty) return false;
        IsDirty = false;
        UpdateVisual();
        return true;
    }

    public void Clear()
    {
        contents.Clear();
        IsShaken = false;
        shakeTimer = 0f;
        UpdateVisual();
        ContentsChanged?.Invoke();
    }

    public string GetRecipeMismatch(RecipeData recipe)
    {
        if (!recipe || recipe.entries == null || recipe.entries.Count == 0) return "Рецепт недоступен";
        foreach (RecipeEntry entry in recipe.entries)
        {
            if (entry == null || !entry.ingredient) return "В рецепте отсутствует ингредиент";
            float amount = GetAmount(entry.ingredient);
            string ingredientName = entry.ingredient.displayName;
            if (amount <= 0f) return $"Добавь {ingredientName}";

            int portion = recipe.ComparePortion(entry.ingredient, amount);
            if (portion < 0) return $"Долей: {ingredientName}";
            if (portion > 0) return $"Перелив: {ingredientName}";
        }

        IngredientData extra = GetExtraIngredient(recipe);
        if (extra) return $"Лишний ингредиент: {extra.displayName}";

        if (recipe.requiresShake && !IsShaken) return "Встряхни коктейль в шейкере";
        return null;
    }

    internal IngredientData GetExtraIngredient(RecipeData recipe)
    {
        foreach (var portion in contents)
            if (portion.Value > 0f && !recipe.Contains(portion.Key))
                return portion.Key;
        return null;
    }

    public float Evaluate(RecipeData recipe)
    {
        float need = recipe.TotalMl();
        if (need <= 0f) return 0f;

        float diff = 0f;
        foreach (var e in recipe.entries)
        {
            contents.TryGetValue(e.ingredient, out float have);
            diff += Mathf.Max(0f, Mathf.Abs(have - recipe.RequiredAmount(e.ingredient)) - recipe.toleranceMl);
        }

        foreach (var kv in contents)
            if (!recipe.Contains(kv.Key)) diff += kv.Value;

        float score = 1f - diff / need;
        if (recipe.requiresShake && !IsShaken) score *= 0.6f;
        return Mathf.Clamp01(score);
    }

    public override void PourTo(Container target, float dt)
    {
        if (target != null) PourInto(target, pourRate * dt);
    }

    public void AdvanceShake(float dt)
    {
        if (!isShaker || IsShaken || Total <= 0.5f) return;

        shakeTimer += dt;
        if (shakeTimer < shakeTimeRequired) return;
        IsShaken = true;
        ContentsChanged?.Invoke();
    }

    void UpdateVisual()
    {
        float total = Total;
        bool has = total > 0.5f;
        IngredientData pureIngredient = null;
        if (has && !isShaker && contents.Count == 1)
            foreach (IngredientData ingredient in contents.Keys) pureIngredient = ingredient;

        if (_glassRenderer)
        {
            Material glass = pureIngredient && pureIngredient.pureLiquidGlassMaterial
                ? pureIngredient.pureLiquidGlassMaterial : _defaultGlassMaterial;
            if (IsDirty && dirtyGlassMaterial) glass = dirtyGlassMaterial;
            if (_glassRenderer.sharedMaterial != glass) _glassRenderer.sharedMaterial = glass;
        }
        if (liquidTransform == null) return;

        liquidTransform.gameObject.SetActive(has);
        if (!has) return;

        float ratio = Mathf.Clamp01(total / capacity);
        if (pureIngredient && pureIngredient.pureLiquidHeightScale > 1f && hasGeometry && pourInteriorDepth > 0f)
        {
            float fullHeight = Mathf.Abs(baseScaleY) * liquidRenderer.localBounds.size.y;
            ratio = Mathf.Min(ratio * pureIngredient.pureLiquidHeightScale, pourInteriorDepth / fullHeight);
        }

        Vector3 s = liquidTransform.localScale;
        s.y = baseScaleY * ratio;
        liquidTransform.localScale = s;

        Vector3 p = liquidTransform.localPosition;
        if (hasGeometry)
        {
            p.y = bottomY - meshMinY * baseScaleY * ratio;
        }
        else
        {
            p.y = bottomY + baseScaleY * ratio * 0.5f;
        }
        liquidTransform.localPosition = p;

        if (liquidRenderer != null)
        {
            Material material = pureIngredient && pureIngredient.pureLiquidMaterial
                ? pureIngredient.pureLiquidMaterial : _defaultLiquidMaterial;
            if (liquidRenderer.sharedMaterial != material) liquidRenderer.sharedMaterial = material;

            Color c = GetLiquidColor();
            c.a = 1f;
            _liquidProperties ??= new MaterialPropertyBlock();
            liquidRenderer.GetPropertyBlock(_liquidProperties);
            _liquidProperties.SetColor("_BaseColor", c);
            _liquidProperties.SetColor("_EmissionColor", c * .12f);
            liquidRenderer.SetPropertyBlock(_liquidProperties);
        }
    }
}
