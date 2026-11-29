
using UnityEngine;
using Unity.Netcode;
using System.Collections;

public class NetworkPlayerSpawn : MonoBehaviour
{
    [Header("Separação entre jogadores")]
    [SerializeField] private float playerSpacing = 2f;

    private NetworkManager networkManager;

    private void Start()
    {
        networkManager = NetworkManager.Singleton;

        if (networkManager == null)
            return;

        networkManager.OnClientConnectedCallback += OnClientConnected;

        if (networkManager.IsClient)
            StartCoroutine(PositionLocalPlayer());
    }

    private void OnDestroy()
    {
        if (networkManager != null)
            networkManager.OnClientConnectedCallback -= OnClientConnected;
    }

    private void OnClientConnected(ulong clientId)
    {
        if (!networkManager.IsClient)
            return;

        if (clientId == networkManager.LocalClientId)
            StartCoroutine(PositionLocalPlayer());
    }

    private IEnumerator PositionLocalPlayer()
    {
        NetworkObject player = null;

        float timeout = 10f;
        float elapsed = 0f;

        while (player == null && elapsed < timeout)
        {
            if (networkManager == null || !networkManager.IsClient)
                yield break;

            player = networkManager.SpawnManager.GetLocalPlayerObject();

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (player == null || !player.IsOwner)
            yield break;

        yield return null;

        int index = (int)networkManager.LocalClientId;

        float angle = index * 137.5f * Mathf.Deg2Rad;
        float radius = playerSpacing * Mathf.Sqrt(index);

        Vector3 offset = new Vector3(
            Mathf.Cos(angle) * radius,
            0f,
            Mathf.Sin(angle) * radius
        );

        Vector3 position = transform.position + offset;

        CharacterController controller =
            player.GetComponent<CharacterController>();

        if (controller != null)
            controller.enabled = false;

        player.transform.SetPositionAndRotation(
            position,
            transform.rotation
        );

        if (controller != null)
            controller.enabled = true;
    }
}
