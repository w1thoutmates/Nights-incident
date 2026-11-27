using System.Collections;
using UnityEngine;

public class CarsManager : MonoBehaviour
{
    public static CarsManager instance;

    [Header("Prefabs")]
    [SerializeField] private GameObject[] carPfs;
    [SerializeField] private float delay = 150f;

    [Header("Routes (scene objects)")]
    [SerializeField] private Transform[] route1;
    [SerializeField] private Transform[] route2;

    private void Awake()
    {
        if (instance == null)
            instance = this;
        else
            Destroy(gameObject);
    }

    private void Start()
    {
        StartCoroutine(SpawnCars());
    }

    private IEnumerator SpawnCars()
    {
        foreach (GameObject prefab in carPfs)
        {
            if (prefab == null || !prefab.TryGetComponent(out Car carPrefab))
                continue;

            bool isRouteOne = prefab.name == "Bus" || Random.value < 0.5f;
            Transform[] route = isRouteOne ? route1 : route2;
            if (route == null || route.Length < 2 || System.Array.Exists(route, point => point == null))
                continue;

            Transform start = route[0];
            Car car = Instantiate(carPrefab, start.position, start.rotation);
            car.SetRoutes(route1, route2);
            car.StartCar(isRouteOne);

            yield return new WaitForSeconds(delay);
        }
    }
}
