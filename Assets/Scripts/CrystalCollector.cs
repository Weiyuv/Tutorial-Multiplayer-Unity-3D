
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class CrystalCollector : NetworkBehaviour
{
    [Header("Crystal Settings")]
    [SerializeField] private float collectDistance = 3f;
    [SerializeField] private Transform holdPoint;

    [Header("Animator")]
    [SerializeField] private Animator animator;
    [SerializeField] private string hasWeaponParameter = "HasWeapon";

    private Crystal heldCrystal;
    private bool pickupPending;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (holdPoint == null)
        {
            Transform found = transform.Find("HoldPoint");

            if (found != null)
                holdPoint = found;
        }
    }

    private void Update()
    {
        UpdateHeldCrystal();
        UpdateWeaponAnimation();

        if (!IsSpawned || !IsOwner)
            return;

        if (Keyboard.current == null ||
            !Keyboard.current.eKey.wasPressedThisFrame)
            return;

        if (pickupPending)
            return;

        if (heldCrystal != null &&
            heldCrystal.IsSpawned &&
            heldCrystal.IsHeld &&
            heldCrystal.HolderClientId == OwnerClientId)
            return;

        if (NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsListening)
            return;

        Crystal crystal = FindClosestCrystal();

        if (crystal == null || !crystal.IsSpawned)
            return;

        pickupPending = true;

        CollectCrystalServerRpc(crystal.NetworkObjectId);
    }

    private void UpdateHeldCrystal()
    {
        if (!IsSpawned || NetworkManager.Singleton == null)
        {
            heldCrystal = null;
            return;
        }

        if (heldCrystal != null &&
            heldCrystal.IsSpawned &&
            heldCrystal.IsHeld &&
            heldCrystal.HolderClientId == OwnerClientId)
            return;

        heldCrystal = null;

        foreach (Crystal crystal in FindObjectsByType<Crystal>(
                     FindObjectsSortMode.None))
        {
            if (crystal == null || !crystal.IsSpawned)
                continue;

            if (!crystal.IsHeld ||
                crystal.HolderClientId != OwnerClientId)
                continue;

            heldCrystal = crystal;
            break;
        }
    }

    private void UpdateWeaponAnimation()
    {
        if (animator == null)
            return;

        bool hasWeapon =
            heldCrystal != null &&
            heldCrystal.IsSpawned &&
            heldCrystal.IsHeld &&
            heldCrystal.HolderClientId == OwnerClientId;

        animator.SetBool(hasWeaponParameter, hasWeapon);
    }

    private Crystal FindClosestCrystal()
    {
        Crystal[] crystals =
            FindObjectsByType<Crystal>(FindObjectsSortMode.None);

        Crystal closest = null;
        float closestDistance = collectDistance;

        foreach (Crystal crystal in crystals)
        {
            if (crystal == null ||
                !crystal.IsSpawned ||
                crystal.IsHeld)
                continue;

            float distance = Vector3.Distance(
                transform.position,
                crystal.transform.position
            );

            if (distance <= closestDistance)
            {
                closest = crystal;
                closestDistance = distance;
            }
        }

        return closest;
    }

    [ServerRpc]
    private void CollectCrystalServerRpc(
        ulong crystalId,
        ServerRpcParams rpcParams = default)
    {
        ulong clientId = rpcParams.Receive.SenderClientId;

        NetworkObject playerNetworkObject =
            GetComponent<NetworkObject>();

        if (playerNetworkObject == null ||
            !playerNetworkObject.IsSpawned ||
            playerNetworkObject.OwnerClientId != clientId)
        {
            PickupResultClientRpc(false, clientId);
            return;
        }

        if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(
            crystalId,
            out NetworkObject crystalObject))
        {
            PickupResultClientRpc(false, clientId);
            return;
        }

        Crystal crystal = crystalObject.GetComponent<Crystal>();

        if (crystal == null)
        {
            PickupResultClientRpc(false, clientId);
            return;
        }

        bool success = crystal.PickupServer(
            clientId,
            playerNetworkObject,
            collectDistance
        );

        PickupResultClientRpc(success, clientId);
    }

    [ClientRpc]
    private void PickupResultClientRpc(
        bool success,
        ulong clientId)
    {
        if (NetworkManager.Singleton == null ||
            NetworkManager.Singleton.LocalClientId != clientId)
            return;

        pickupPending = false;

        if (!success)
            Debug.LogWarning("[COLLECTOR] O servidor recusou a coleta.");
    }

    public void SetHeldCrystal(Crystal crystal)
    {
        heldCrystal = crystal;
        pickupPending = false;

        UpdateWeaponAnimation();

        Debug.Log("[COLLECTOR] Espada equipada no jogador.");
    }

    public void ClearHeldCrystal(Crystal crystal)
    {
        if (heldCrystal == crystal)
        {
            heldCrystal = null;
            pickupPending = false;

            UpdateWeaponAnimation();
        }
    }

    public Transform GetHoldPoint()
    {
        return holdPoint;
    }
}
