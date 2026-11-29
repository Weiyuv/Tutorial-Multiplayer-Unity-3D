
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(MechaHealth))]
public class PlayerRespawnNetwork : NetworkBehaviour
{
    public NetworkVariable<bool> CanRespawn = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    [Header("Respawn")]
    [SerializeField, Min(1f)] private float respawnHealth = 25f;

    private MechaHealth health;
    private RoundManager roundManager;

    private int deathRound = -1;
    private bool deathRecorded;

    public override void OnNetworkSpawn()
    {
        health = GetComponent<MechaHealth>();

        if (IsServer)
        {
            roundManager = FindFirstObjectByType<RoundManager>();
            CanRespawn.Value = false;

            Debug.Log(
                $"[RESPAWN] Sistema iniciado para o jogador {OwnerClientId}."
            );
        }
    }

    private void Update()
    {
        if (!IsServer || health == null)
            return;

        if (roundManager == null)
            roundManager = FindFirstObjectByType<RoundManager>();

        if (roundManager == null)
            return;

        if (!health.IsDead)
        {
            deathRecorded = false;
            deathRound = -1;

            if (CanRespawn.Value)
                CanRespawn.Value = false;

            return;
        }

        if (!deathRecorded)
        {
            deathRound = roundManager.CurrentRound.Value;
            deathRecorded = true;

            Debug.Log(
                $"[RESPAWN] Jogador {OwnerClientId} morreu na rodada {deathRound}."
            );
        }

        NetworkManager manager = NetworkManager.Singleton;

        int playerCount = manager != null
            ? manager.ConnectedClientsList.Count
            : 0;

        bool matchEnded = roundManager.MatchFinished.Value;
        bool newRoundStarted =
            roundManager.CurrentRound.Value > deathRound;

        bool canRespawn =
            playerCount >= 2 &&
            newRoundStarted &&
            !matchEnded;

        if (CanRespawn.Value != canRespawn)
        {
            CanRespawn.Value = canRespawn;

            Debug.Log(
                $"[RESPAWN] Jogador {OwnerClientId} | " +
                $"Pode renascer: {canRespawn} | " +
                $"Jogadores: {playerCount} | " +
                $"Rodada da morte: {deathRound} | " +
                $"Rodada atual: {roundManager.CurrentRound.Value} | " +
                $"Partida encerrada: {matchEnded}"
            );
        }
    }

    [ServerRpc]
    public void RequestRespawnServerRpc(ServerRpcParams rpcParams = default)
    {
        if (!IsServer)
            return;

        ulong clientId = rpcParams.Receive.SenderClientId;

        Debug.Log(
            $"[RESPAWN] Solicitação recebida do cliente {clientId}."
        );

        if (clientId != OwnerClientId)
        {
            Debug.LogWarning("[RESPAWN] Cliente não é o dono deste jogador.");
            return;
        }

        if (roundManager == null)
            roundManager = FindFirstObjectByType<RoundManager>();

        if (roundManager == null)
        {
            Debug.LogError("[RESPAWN] RoundManager não encontrado.");
            return;
        }

        if (roundManager.MatchFinished.Value)
        {
            Debug.LogWarning("[RESPAWN] A partida já terminou.");
            return;
        }

        if (NetworkManager.Singleton == null ||
            NetworkManager.Singleton.ConnectedClientsList.Count < 2)
        {
            Debug.LogWarning("[RESPAWN] São necessários pelo menos dois jogadores.");
            return;
        }

        if (health == null)
            health = GetComponent<MechaHealth>();

        if (health == null || !health.IsDead)
        {
            Debug.LogWarning("[RESPAWN] O jogador não está morto.");
            return;
        }

        if (!CanRespawn.Value)
        {
            Debug.LogWarning("[RESPAWN] CanRespawn está falso.");
            return;
        }

        if (!deathRecorded ||
            roundManager.CurrentRound.Value <= deathRound)
        {
            Debug.LogWarning("[RESPAWN] A rodada ainda não avançou desde a morte.");
            return;
        }

        NetworkManager manager = NetworkManager.Singleton;

        GameObject playerPrefab = manager.NetworkConfig.PlayerPrefab;

        if (playerPrefab == null)
        {
            Debug.LogError("[RESPAWN] Player Prefab não configurado no NetworkManager.");
            return;
        }

        Vector3 position =
            roundManager.GetPlayerRespawnPosition(clientId);

        Quaternion rotation =
            roundManager.GetPlayerRespawnRotation();

        NetworkObject oldPlayer = NetworkObject;

        if (oldPlayer == null || !oldPlayer.IsSpawned)
        {
            Debug.LogError("[RESPAWN] O jogador antigo não está Spawned.");
            return;
        }

        CanRespawn.Value = false;

        oldPlayer.Despawn(true);

        GameObject newPlayer = Instantiate(
            playerPrefab,
            position,
            rotation
        );

        MechaHealth newHealth =
            newPlayer.GetComponent<MechaHealth>();

        if (newHealth == null)
        {
            Debug.LogError("[RESPAWN] Novo Player não possui MechaHealth.");
            Destroy(newPlayer);
            return;
        }

        newHealth.SetInitialHealthBeforeSpawn(respawnHealth);

        NetworkObject newNetworkObject =
            newPlayer.GetComponent<NetworkObject>();

        if (newNetworkObject == null)
        {
            Debug.LogError("[RESPAWN] Novo Player não possui NetworkObject.");
            Destroy(newPlayer);
            return;
        }

        newNetworkObject.SpawnAsPlayerObject(clientId, true);

        Debug.Log(
            $"[RESPAWN] Jogador {clientId} renasceu na rodada " +
            $"{roundManager.CurrentRound.Value} com {respawnHealth} HP."
        );
    }
}
