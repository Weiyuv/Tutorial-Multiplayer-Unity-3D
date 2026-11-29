
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NetworkObject))]
public class RoundManager : NetworkBehaviour
{
    [Header("Bot")]
    [SerializeField] private GameObject botPrefab;
    [SerializeField] private Transform[] spawnPoints;
    [SerializeField] private float spawnInterval = 0.8f;
    [SerializeField] private float spawnRadius = 2f;
    [SerializeField] private float navMeshSampleDistance = 5f;
    [SerializeField, Range(0f, 1f)] private float armedChance = 0.65f;

    [Header("Player Respawn")]
    [SerializeField] private string playerSpawnPointName = "PlayerSpawn";
    [SerializeField] private float playerSpacing = 2f;

    [Header("Rounds")]
    [SerializeField] private int maxRounds = 10;
    [SerializeField] private float firstRoundDelay = 3f;
    [SerializeField] private float intermissionDuration = 10f;

    [Header("Enemies Per Round")]
    [SerializeField]
    private List<int> enemiesPerRound = new List<int>
    {
        3, 4, 5, 6, 8, 9, 11, 13, 15, 18
    };

    public NetworkVariable<int> CurrentRound = new NetworkVariable<int>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<int> EnemiesRemaining = new NetworkVariable<int>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<bool> IsIntermission = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<float> IntermissionRemaining = new NetworkVariable<float>(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<bool> MatchFinished = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private readonly List<ulong> activeBotIds = new List<ulong>();

    private Coroutine roundCoroutine;
    private Coroutine restartCoroutine;
    private bool restartInProgress;

    public string PlayerSpawnPointName => playerSpawnPointName;
    public float PlayerSpacing => playerSpacing;

    private void OnValidate()
    {
        maxRounds = Mathf.Max(1, maxRounds);

        if (enemiesPerRound == null)
            enemiesPerRound = new List<int>();

        if (enemiesPerRound.Count > 0)
            maxRounds = Mathf.Min(maxRounds, enemiesPerRound.Count);

        for (int i = 0; i < enemiesPerRound.Count; i++)
            enemiesPerRound[i] = Mathf.Max(0, enemiesPerRound[i]);
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        if (botPrefab == null ||
            botPrefab.GetComponent<NetworkObject>() == null)
        {
            Debug.LogError("RoundManager: Configure um Bot Prefab com NetworkObject.");
            return;
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogError("RoundManager: Nenhum Spawn Point dos bots configurado.");
            return;
        }

        if (enemiesPerRound == null || enemiesPerRound.Count == 0)
        {
            Debug.LogError("RoundManager: Configure os inimigos por round.");
            return;
        }

        maxRounds = Mathf.Clamp(maxRounds, 1, enemiesPerRound.Count);
        roundCoroutine = StartCoroutine(RunRounds());
    }

    public override void OnNetworkDespawn()
    {
        if (roundCoroutine != null)
        {
            StopCoroutine(roundCoroutine);
            roundCoroutine = null;
        }

        if (restartCoroutine != null)
        {
            StopCoroutine(restartCoroutine);
            restartCoroutine = null;
        }
    }

    private IEnumerator RunRounds()
    {
        yield return new WaitForSeconds(firstRoundDelay);

        while (CurrentRound.Value < maxRounds && !MatchFinished.Value)
        {
            if (!AnyAlivePlayers())
            {
                FinishMatch();
                yield break;
            }

            CurrentRound.Value++;

            int round = CurrentRound.Value;
            int playerCount = NetworkManager.Singleton.ConnectedClientsList.Count;
            playerCount = Mathf.Max(1, playerCount);

            int enemyCount = enemiesPerRound[round - 1] * playerCount;

            Debug.Log(
                "Iniciando Round " + round +
                " com " + enemyCount +
                " inimigos para " + playerCount + " jogadores."
            );

            for (int i = 0; i < enemyCount; i++)
            {
                if (!AnyAlivePlayers())
                {
                    FinishMatch();
                    yield break;
                }

                if (!SpawnBot(round))
                {
                    Debug.LogError("RoundManager: Falha ao criar bot.");
                    FinishMatch();
                    yield break;
                }

                EnemiesRemaining.Value = GetAliveBotCount();
                yield return new WaitForSeconds(spawnInterval);
            }

            while (GetAliveBotCount() > 0)
            {
                EnemiesRemaining.Value = GetAliveBotCount();

                if (!AnyAlivePlayers())
                {
                    FinishMatch();
                    yield break;
                }

                yield return new WaitForSeconds(0.5f);
            }

            EnemiesRemaining.Value = 0;

            Debug.Log("Round " + round + " concluído.");

            if (round < maxRounds)
            {
                IsIntermission.Value = true;

                float remaining = intermissionDuration;

                while (remaining > 0f)
                {
                    if (!AnyAlivePlayers())
                    {
                        FinishMatch();
                        yield break;
                    }

                    IntermissionRemaining.Value = remaining;
                    remaining -= 1f;

                    yield return new WaitForSeconds(1f);
                }

                IntermissionRemaining.Value = 0f;
                IsIntermission.Value = false;
            }
        }

        FinishMatch();
    }

    public Vector3 GetPlayerRespawnPosition(ulong clientId)
    {
        GameObject spawnObject = GameObject.Find(playerSpawnPointName);

        if (spawnObject == null)
        {
            Debug.LogError(
                "RoundManager: Não encontrou o Empty chamado " +
                playerSpawnPointName
            );

            return Vector3.zero;
        }

        int index = (int)clientId;
        float angle = index * 137.5f * Mathf.Deg2Rad;
        float radius = playerSpacing * Mathf.Sqrt(index);

        Vector3 offset = new Vector3(
            Mathf.Cos(angle) * radius,
            0f,
            Mathf.Sin(angle) * radius
        );

        return spawnObject.transform.position + offset;
    }

    public Quaternion GetPlayerRespawnRotation()
    {
        GameObject spawnObject = GameObject.Find(playerSpawnPointName);

        return spawnObject != null
            ? spawnObject.transform.rotation
            : Quaternion.identity;
    }

    [ServerRpc(RequireOwnership = false)]
    public void RequestRestartMatchServerRpc(ServerRpcParams rpcParams = default)
    {
        if (!IsServer || restartInProgress)
            return;

        ulong senderId = rpcParams.Receive.SenderClientId;

        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.ConnectedClients.ContainsKey(senderId))
        {
            Debug.LogWarning("[MATCH] Solicitação de reinício de cliente inválido.");
            return;
        }

        GameObject playerPrefab = manager.NetworkConfig.PlayerPrefab;

        if (playerPrefab == null)
        {
            Debug.LogError("[MATCH] Player Prefab não configurado no NetworkManager.");
            return;
        }

        if (restartCoroutine != null)
            StopCoroutine(restartCoroutine);

        restartCoroutine = StartCoroutine(RestartMatchRoutine());
    }

    private IEnumerator RestartMatchRoutine()
    {
        restartInProgress = true;

        Debug.Log("[MATCH] Reiniciando partida para todos os jogadores.");

        if (roundCoroutine != null)
        {
            StopCoroutine(roundCoroutine);
            roundCoroutine = null;
        }

        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsServer)
        {
            restartInProgress = false;
            yield break;
        }

        List<ulong> connectedClientIds = new List<ulong>();

        foreach (NetworkClient client in manager.ConnectedClientsList)
            connectedClientIds.Add(client.ClientId);

        GameObject playerPrefab = manager.NetworkConfig.PlayerPrefab;

        if (playerPrefab == null)
        {
            Debug.LogError("[MATCH] Player Prefab não configurado.");
            restartInProgress = false;
            yield break;
        }

        List<NetworkObject> spawnedObjects =
            new List<NetworkObject>(
                manager.SpawnManager.SpawnedObjects.Values
            );

        foreach (NetworkObject networkObject in spawnedObjects)
        {
            if (networkObject == null || !networkObject.IsSpawned)
                continue;

            bool isBot =
                networkObject.CompareTag("Enemy") ||
                networkObject.GetComponent<MechaBotAI>() != null ||
                networkObject.GetComponentInChildren<MechaBotAI>(true) != null;

            if (isBot)
                networkObject.Despawn(true);
        }

        foreach (ulong clientId in connectedClientIds)
        {
            if (!manager.ConnectedClients.TryGetValue(
                clientId,
                out NetworkClient client))
                continue;

            if (client.PlayerObject != null &&
                client.PlayerObject.IsSpawned)
            {
                client.PlayerObject.Despawn(true);
            }
        }

        activeBotIds.Clear();

        CurrentRound.Value = 0;
        EnemiesRemaining.Value = 0;
        IsIntermission.Value = false;
        IntermissionRemaining.Value = 0f;

        yield return null;

        foreach (ulong clientId in connectedClientIds)
        {
            if (!manager.ConnectedClients.ContainsKey(clientId))
                continue;

            Vector3 position = GetPlayerRespawnPosition(clientId);
            Quaternion rotation = GetPlayerRespawnRotation();

            GameObject newPlayer = Instantiate(
                playerPrefab,
                position,
                rotation
            );

            NetworkObject newNetworkObject =
                newPlayer.GetComponent<NetworkObject>();

            if (newNetworkObject == null)
            {
                Debug.LogError(
                    "[MATCH] O Player Prefab não possui NetworkObject."
                );

                Destroy(newPlayer);
                continue;
            }

            newNetworkObject.SpawnAsPlayerObject(clientId, true);

            Debug.Log(
                "[MATCH] Jogador " + clientId + " recriado."
            );
        }

        MatchFinished.Value = false;

        restartInProgress = false;
        restartCoroutine = null;

        roundCoroutine = StartCoroutine(RunRounds());

        Debug.Log("[MATCH] Nova partida iniciada.");
    }

    private bool SpawnBot(int round)
    {
        if (botPrefab == null || !IsServer)
            return false;

        Vector3 spawnPosition = GetSpawnPosition();

        GameObject bot = Instantiate(
            botPrefab,
            spawnPosition,
            Quaternion.identity
        );

        if (bot.GetComponent<MechaBotAI>() == null ||
            bot.GetComponent<MechaHealth>() == null)
        {
            Debug.LogError("RoundManager: Bot precisa de MechaBotAI e MechaHealth.");
            Destroy(bot);
            return false;
        }

        NetworkObject networkObject = bot.GetComponent<NetworkObject>();

        if (networkObject == null)
        {
            Destroy(bot);
            return false;
        }

        networkObject.Spawn(true);
        activeBotIds.Add(networkObject.NetworkObjectId);

        Debug.Log(
            "Bot criado no Round " + round +
            ". ID: " + networkObject.NetworkObjectId
        );

        return true;
    }

    private Vector3 GetSpawnPosition()
    {
        List<Transform> validSpawnPoints = new List<Transform>();

        foreach (Transform point in spawnPoints)
        {
            if (point != null)
                validSpawnPoints.Add(point);
        }

        if (validSpawnPoints.Count == 0)
            return Vector3.zero;

        Transform selectedPoint = validSpawnPoints[
            Random.Range(0, validSpawnPoints.Count)
        ];

        Vector3 randomOffset = Random.insideUnitSphere * spawnRadius;
        randomOffset.y = 0f;

        Vector3 candidatePosition = selectedPoint.position + randomOffset;

        if (NavMesh.SamplePosition(
            candidatePosition,
            out NavMeshHit hit,
            navMeshSampleDistance,
            NavMesh.AllAreas))
        {
            return hit.position;
        }

        if (NavMesh.SamplePosition(
            selectedPoint.position,
            out hit,
            navMeshSampleDistance,
            NavMesh.AllAreas))
        {
            return hit.position;
        }

        return selectedPoint.position;
    }

    private int GetAliveBotCount()
    {
        if (NetworkManager.Singleton == null ||
            NetworkManager.Singleton.SpawnManager == null)
            return 0;

        activeBotIds.RemoveAll(id =>
        {
            if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(
                id, out NetworkObject botObject))
                return true;

            if (botObject == null || !botObject.IsSpawned)
                return true;

            MechaHealth health = botObject.GetComponent<MechaHealth>();

            return health == null || health.IsDead;
        });

        return activeBotIds.Count;
    }

    private bool AnyAlivePlayers()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || manager.ConnectedClientsList.Count == 0)
            return false;

        foreach (NetworkClient client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            MechaHealth health = client.PlayerObject.GetComponent<MechaHealth>();

            if (health != null && !health.IsDead)
                return true;
        }

        return false;
    }

    private void FinishMatch()
    {
        if (MatchFinished.Value)
            return;

        MatchFinished.Value = true;
        IsIntermission.Value = false;
        IntermissionRemaining.Value = 0f;
        EnemiesRemaining.Value = GetAliveBotCount();

        Debug.Log(
            "Partida finalizada. Todos os jogadores morreram ou os rounds acabaram."
        );
    }
}
