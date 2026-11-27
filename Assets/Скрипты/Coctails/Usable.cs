using UnityEngine;

public class Usable : MonoBehaviour
{
    [Header("Струя")]
    [Tooltip("Оценивать положение горлышка по геометрии при запуске. Отключите для ручной настройки.")]
    public bool fitPourSpoutToMesh = true;

    [Tooltip("Локальный центр отверстия сосуда.")]
    public Vector3 pourSpoutLocal = new Vector3(0f, 0.06f, 0f);

    [Tooltip("Локальная ориентация отверстия. Его ось — +Y.")]
    public Vector3 pourSpoutEuler;

    [Tooltip("Локальный радиус кромки. Ноль — выход из центра носика.")]
    [Min(0f)]
    public float pourSpoutRadius = 0.02f;

    [Tooltip("Доля импульса вдоль нижней кромки. У горлышка бутылки обычно меньше, чем у стакана.")]
    [Range(0f, 1f)] public float pourLipInfluence = 0.75f;

    public Matrix4x4 PourOutletToWorld => transform.localToWorldMatrix
        * Matrix4x4.TRS(pourSpoutLocal, Quaternion.Euler(pourSpoutEuler), Vector3.one);

    public Vector3 WorldPourPoint
    {
        get
        {
            GetPourOutlet(out Vector3 point, out _, out _);
            return point;
        }
    }

    public void GetPourOutlet(out Vector3 point, out Vector3 axis, out Vector3 lip)
    {
        Matrix4x4 outlet = PourOutletToWorld;
        Vector3 lowerLip = LowestRimDirection(outlet);
        point = outlet.MultiplyPoint3x4(lowerLip * pourSpoutRadius);
        axis = outlet.MultiplyVector(Vector3.up).normalized;
        lip = outlet.MultiplyVector(lowerLip).normalized;
    }

    public Vector3 GetPourPoint(Matrix4x4 outlet)
    {
        return outlet.MultiplyPoint3x4(LowestRimDirection(outlet) * pourSpoutRadius);
    }

    private static Vector3 LowestRimDirection(Matrix4x4 outlet)
    {
        // In local coordinates this is the rim point with the lowest world Y.
        return new Vector3(-outlet.m10, 0f, -outlet.m12).normalized;
    }

    public virtual float VisualPourRate => 0f;
    public virtual float VisualPourViscosity => 0.25f;

    public virtual void PourTo(Container target, float dt) { }

    public virtual Color GetLiquidColor() { return Color.white; }
    public virtual bool HasLiquidForPour() { return false; }

    /// <summary>
    /// Считает верхнюю точку и радиус кромки по рендерерам предмета.
    /// </summary>
    protected void CachePourSpoutFromRenderers(float radiusScale, Transform excluded = null)
    {
        if (!fitPourSpoutToMesh) return;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        bool has = false;
        Bounds local = new Bounds();

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r is LineRenderer || (excluded != null && r.transform.IsChildOf(excluded))) continue;

            Matrix4x4 toLocal = transform.worldToLocalMatrix * r.localToWorldMatrix;
            Bounds b = r.localBounds;
            Vector3 c = b.center;
            Vector3 e = b.extents;

            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 cornerPoint = new Vector3(
                    c.x + ((corner & 1) != 0 ? e.x : -e.x),
                    c.y + ((corner & 2) != 0 ? e.y : -e.y),
                    c.z + ((corner & 4) != 0 ? e.z : -e.z));

                Vector3 p = toLocal.MultiplyPoint3x4(cornerPoint);

                if (!has)
                {
                    local = new Bounds(p, Vector3.zero);
                    has = true;
                }
                else
                {
                    local.Encapsulate(p);
                }
            }
        }

        if (!has) return;

        pourSpoutLocal = new Vector3(local.center.x, local.max.y, local.center.z);
        pourSpoutRadius = Mathf.Max(0.003f,
            Mathf.Min(local.extents.x, local.extents.z) * radiusScale);
    }

    private void OnDrawGizmosSelected()
    {
        Matrix4x4 previous = Gizmos.matrix;
        Gizmos.matrix = PourOutletToWorld;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(Vector3.zero, 0.003f);
        Gizmos.DrawLine(Vector3.zero, Vector3.up * 0.04f);
        Vector3 last = Vector3.right * pourSpoutRadius;
        for (int i = 1; i <= 16; i++)
        {
            float angle = i * (2f * Mathf.PI / 16f);
            Vector3 next = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * pourSpoutRadius;
            Gizmos.DrawLine(last, next);
            last = next;
        }
        Gizmos.matrix = previous;
    }
}
