
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(NetworkTransform))]
public class Crystal : NetworkBehaviour
{
    private readonly NetworkVariable<bool> isHeld =
        new NetworkVariable<bool>(false);

    private readonly NetworkVariable<ulong> holderClientId =
        new NetworkVariable<ulong>(ulong.MaxValue);

    private Rigidbody rb;
    private NetworkTransform networkTransform;
    private Collider[] colliders;
    private CrystalCollector holderCollector;

    private readonly HashSet<Collider> attackColliders =
        new HashSet<Collider>();

    public bool IsHeld => isHeld.Value;
    public ulong HolderClientId => holderClientId.Value;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        networkTransform = GetComponent<NetworkTransform>();

        if (rb == null)
            rb = gameObject.AddComponent<Rigidbody>();

        colliders = GetComponentsInChildren<Collider>(true);

        SwordDamage[] damages =
            GetComponentsInChildren<SwordDamage>(true);

        foreach (SwordDamage damage in damages)
        {
            if (damage == null)
                continue;

            Collider attackCollider =
                damage.GetComponent<Collider>();

            if (attackCollider == null)
            {
                Debug.LogError("[CRYSTAL] Collider de ataque ausente.");
                continue;
            }

            attackColliders.Add(attackCollider);
            attackCollider.enabled = false;
        }

        ApplyHeldState();
    }

    public override void OnNetworkSpawn()
    {
        isHeld.OnValueChanged += OnHeldChanged;
        holderClientId.OnValueChanged += OnHolderChanged;

        ApplyHeldState();

        if (isHeld.Value)
            FindHolderCollector();
    }

    public override void OnNetworkDespawn()
    {
        isHeld.OnValueChanged -= OnHeldChanged;
        holderClientId.OnValueChanged -= OnHolderChanged;

        holderCollector = null;
    }

    private void Update()
    {
        if (!IsSpawned || !IsClient || !isHeld.Value)
            return;

        if (holderCollector == null ||
            !holderCollector.IsSpawned ||
            holderCollector.OwnerClientId != holderClientId.Value)
        {
            FindHolderCollector();
        }

        if (holderCollector == null)
            return;

        Transform point = holderCollector.GetHoldPoint();

        if (point == null)
            return;

        transform.SetPositionAndRotation(
            point.position,
            point.rotation
        );
    }

    public bool PickupServer(
        ulong clientId,
        NetworkObject playerObject,
        float maxDistance)
    {
        if (!IsServer || isHeld.Value)
            return false;

        if (playerObject == null || !playerObject.IsSpawned)
            return false;

        if (playerObject.OwnerClientId != clientId)
            return false;

        float distance = Vector3.Distance(
            playerObject.transform.position,
            transform.position
        );

        if (distance > maxDistance)
            return false;

        holderClientId.Value = clientId;
        isHeld.Value = true;

        ApplyHeldState();
        FindHolderCollector();

        NotifyPickupClientRpc(
            clientId,
            playerObject.NetworkObjectId
        );

        return true;
    }

    [ClientRpc]
    private void NotifyPickupClientRpc(
        ulong clientId,
        ulong playerNetworkObjectId)
    {
        if (NetworkManager.Singleton == null ||
            NetworkManager.Singleton.LocalClientId != clientId)
            return;

        FindHolderCollector(playerNetworkObjectId);

        if (holderCollector != null)
            holderCollector.SetHeldCrystal(this);
    }

    private void OnHeldChanged(bool previous, bool current)
    {
        ApplyHeldState();

        if (current)
            FindHolderCollector();
        else
            holderCollector = null;
    }

    private void OnHolderChanged(ulong previous, ulong current)
    {
        holderCollector = null;

        if (current != ulong.MaxValue && isHeld.Value)
            FindHolderCollector();
    }

    private void ApplyHeldState()
    {
        bool held = isHeld.Value;

        if (rb != null)
        {
            rb.isKinematic = held;

            if (held)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }

        // Enquanto equipada, cada cliente controla a posição
        // visual localmente, usando o HoldPoint do jogador.
        if (networkTransform != null)
            networkTransform.enabled = !held;

        if (colliders == null)
            return;

        foreach (Collider col in colliders)
        {
            if (col == null || attackColliders.Contains(col))
                continue;

            col.enabled = !held;
        }
    }

    private void FindHolderCollector(
        ulong playerNetworkObjectId = ulong.MaxValue)
    {
        holderCollector = null;

        if (NetworkManager.Singleton == null ||
            NetworkManager.Singleton.SpawnManager == null)
            return;

        var spawnedObjects =
            NetworkManager.Singleton.SpawnManager.SpawnedObjects;

        // Primeiro tenta encontrar pelo NetworkObjectId recebido.
        if (playerNetworkObjectId != ulong.MaxValue &&
            spawnedObjects.TryGetValue(
                playerNetworkObjectId,
                out NetworkObject specificPlayer))
        {
            CrystalCollector collector =
                specificPlayer.GetComponentInChildren<CrystalCollector>(true);

            if (collector != null &&
                collector.OwnerClientId == holderClientId.Value)
            {
                holderCollector = collector;
                return;
            }
        }

        // Procura o jogador que possui o Crystal em cada cliente.
        foreach (NetworkObject playerObject in spawnedObjects.Values)
        {
            if (playerObject == null ||
                !playerObject.IsSpawned ||
                playerObject.OwnerClientId != holderClientId.Value)
                continue;

            CrystalCollector collector =
                playerObject.GetComponentInChildren<CrystalCollector>(true);

            if (collector == null)
                continue;

            holderCollector = collector;
            return;
        }
    }
}
