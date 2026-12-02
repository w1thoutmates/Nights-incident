using System;
using DG.Tweening;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class CashPayment : MonoBehaviour
{
    private static readonly (float yaw, float side)[] BillOffsets =
    {
        (0f, 0f), (3f, .035f), (-3f, -.035f), (1.5f, .0175f), (-1.5f, -.0175f)
    };

    [Serializable]
    private struct Bill
    {
        [Min(1)] public int value;
        public Mesh mesh;
        public Material[] materials;
    }

    [SerializeField, Tooltip("Configure in descending denomination order, ending with $1.")]
    private Bill[] bills;
    [SerializeField] private AudioClip registerSound;
    [SerializeField, Range(0f, 1f)] private float registerVolume = .45f;
    [SerializeField, Min(.01f)] private float billWidth = .16f;
    [SerializeField, Min(0f)] private float placementSeconds = .22f;

    public int Amount { get; private set; }
    public int BillCount { get; private set; }

    internal void AddPayment(int amount)
    {
        Amount += amount;
        foreach (Bill bill in bills)
        {
            int count = amount / bill.value;
            amount %= bill.value;
            for (int i = 0; i < count; i++) PlaceBill(bill);
            if (amount == 0) break;
        }
    }

    internal void Collect()
    {
        if (Amount <= 0) return;

        int amount = Amount;
        Amount = 0;
        gameObject.SetActive(false);
        Destroy(gameObject);

        if (GameManager.Instance && GameManager.Instance.audioManager)
            GameManager.Instance.audioManager.PlaySFX(registerSound, registerVolume);
        Economy.CollectCash(amount);
    }

    private void PlaceBill(Bill bill)
    {
        var note = new GameObject($"${bill.value} bill");
        Transform visual = note.transform;
        visual.SetParent(transform, false);
        int index = BillCount++;
        float height = .001f + index * .0012f;
        var (yaw, side) = BillOffsets[index % BillOffsets.Length];
        Vector3 position = new Vector3(side * billWidth, height, 0f);
        visual.localRotation = Quaternion.Euler(90f, 90f + yaw, 0f);
        float scale = billWidth / bill.mesh.bounds.size.x;
        visual.localScale = new Vector3(scale, scale, scale * .25f);
        note.AddComponent<MeshFilter>().sharedMesh = bill.mesh;
        note.AddComponent<MeshRenderer>().sharedMaterials = bill.materials;

        visual.localPosition = position;
        if (placementSeconds > 0f)
        {
            visual.localPosition += new Vector3(0f, .045f, .09f);
            visual.DOLocalMove(position, placementSeconds).SetEase(Ease.OutQuad).SetLink(note);
        }

        BoxCollider hitbox = GetComponent<BoxCollider>();
        hitbox.size = new Vector3(billWidth * .77f, height + .035f, billWidth * 1.4f);
        hitbox.center = Vector3.up * (hitbox.size.y * .5f);
    }
}
