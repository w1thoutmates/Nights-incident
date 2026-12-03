using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class PhoneShop
{
    [Serializable]
    internal sealed class Listing
    {
        public PhoneProduct product;
        [Tooltip("Позиция установки для префаба оснащения.")]
        public Transform installationPoint;
        [Tooltip("Готовый объект сцены, который включается при установке.")]
        public GameObject sceneUpgrade;
        [Tooltip("Для ингредиента: место на полке с выключенной бутылкой, у которой настроен Home.")]
        public BarStation ingredientShelfSlot;
    }

    internal sealed class Order
    {
        internal readonly Listing Listing;
        internal readonly float DueAt;
        internal string Status;

        internal Order(Listing listing, float dueAt, string status)
        {
            Listing = listing;
            DueAt = dueAt;
            Status = status;
        }
    }

    private readonly List<Order> _orders = new();
    private readonly Queue<Order> _deliveries = new();
    private readonly Transform _deliveryPoint;
    private GameObject _delivered;
    private Order _atPickup;
    private float _time;

    internal IReadOnlyList<Order> Orders => _orders;
    internal event Action Changed;
    internal event Action<Order> Delivered;

    internal PhoneShop(Transform deliveryPoint) => _deliveryPoint = deliveryPoint;

    internal string PurchaseError(Listing listing, int shift, bool canInstall)
    {
        PhoneProduct product = listing?.product;
        if (!product || product.price < 0) return "Товар не настроен";
        if (_orders.Exists(order => order.Listing.product == product)) return "Уже заказано";
        int firstShift = Mathf.Max(1, product.availableFromShift);
        if (shift < firstShift) return $"Доступно с {firstShift}-й смены";
        if (product.fulfilment == PhoneProduct.Fulfilment.IngredientDelivery)
        {
            if (!_deliveryPoint || !_deliveryPoint.gameObject.activeInHierarchy || !product.prefab ||
                !product.prefab.TryGetComponent(out Bottle bottle) || !bottle.ingredient || bottle.Home)
                return "Доставка не настроена";
            BarStation shelfSlot = listing.ingredientShelfSlot;
            if (shelfSlot && (!shelfSlot.bottleSlot || !shelfSlot.bottleSlot.Home))
                return "Место на полке не настроено";
            if (shelfSlot && (shelfSlot.bottleSlot.gameObject.activeSelf ||
                _orders.Exists(order => order.Listing.ingredientShelfSlot == shelfSlot)))
                return "Место на полке занято";
        }
        else
        {
            if (!listing.sceneUpgrade && (!listing.installationPoint || !product.prefab))
                return "Установка не настроена";
            if (!canInstall) return "Установка сейчас недоступна";
        }
        return Economy.Money < product.price ? "Недостаточно денег" : null;
    }

    internal Order Purchase(Listing listing, int shift, bool canInstall)
    {
        if (PurchaseError(listing, shift, canInstall) != null) return null;
        PhoneProduct product = listing.product;
        bool delivery = product.fulfilment == PhoneProduct.Fulfilment.IngredientDelivery;
        var order = new Order(listing, _time + product.deliverySeconds, delivery ? "В пути" : "Установка");
        _orders.Add(order);
        if (delivery) _deliveries.Enqueue(order);
        Economy.Money -= product.price;
        Changed?.Invoke();
        return order;
    }

    internal void Install(Order order)
    {
        Listing listing = order.Listing;
        if (listing.sceneUpgrade)
            listing.sceneUpgrade.SetActive(true);
        else if (listing.installationPoint && listing.product.prefab)
            UnityEngine.Object.Instantiate(listing.product.prefab, listing.installationPoint.position,
                listing.installationPoint.rotation, listing.installationPoint);
        else
        {
            _orders.Remove(order);
            Economy.Money += listing.product.price;
            Changed?.Invoke();
            return;
        }

        order.Status = "Установлено";
        Changed?.Invoke();
    }

    internal void Tick(float seconds)
    {
        _time += seconds;
        if (_atPickup != null)
        {
            if (_delivered && _delivered.transform.parent == _deliveryPoint) return;
            _atPickup.Status = _delivered ? "Получено" : "Утрачено";
            _atPickup = null;
            Changed?.Invoke();
        }
        if (_deliveries.Count == 0 || _deliveries.Peek().DueAt > _time || !_deliveryPoint) return;

        _atPickup = _deliveries.Dequeue();
        _delivered = UnityEngine.Object.Instantiate(_atPickup.Listing.product.prefab,
            _deliveryPoint.position, _deliveryPoint.rotation, _deliveryPoint);
        Bottle bottle = _delivered.GetComponent<Bottle>();
        if (!_delivered.activeSelf) _delivered.SetActive(true);
        Renderer[] renderers = _delivered.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            float bottom = renderers[0].bounds.min.y;
            foreach (Renderer renderer in renderers) bottom = Mathf.Min(bottom, renderer.bounds.min.y);
            _delivered.transform.position += Vector3.up * (_deliveryPoint.position.y - bottom);
        }
        BarStation shelfSlot = _atPickup.Listing.ingredientShelfSlot;
        if (shelfSlot && shelfSlot.bottleSlot && shelfSlot.bottleSlot.Home)
        {
            bottle.AssignHome(shelfSlot.bottleSlot.Home);
            shelfSlot.bottleSlot = bottle;
        }
        bottle.WaitAtDeliveryPoint();
        _atPickup.Status = "У мусорного бака";
        Changed?.Invoke();
        Delivered?.Invoke(_atPickup);
    }
}
