
using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class RespawnScreen : MonoBehaviour
{
    private VisualElement overlay;
    private Button respawnButton;
    private Button restartMatchButton;

    private PlayerRespawnNetwork localRespawn;
    private MechaHealth localHealth;
    private RoundManager roundManager;

    private ulong currentPlayerObjectId = ulong.MaxValue;
    private Coroutine checkCoroutine;

    private void Awake()
    {
        UIDocument document = GetComponent<UIDocument>();
        VisualElement root = document.rootVisualElement;

        overlay = root.Q<VisualElement>("RespawnOverlay");
        respawnButton = root.Q<Button>("RespawnButton");
        restartMatchButton = root.Q<Button>("RestartMatchButton");

        if (overlay == null ||
            respawnButton == null ||
            restartMatchButton == null)
        {
            Debug.LogError(
                "[RESPAWN] O UXML precisa ter RespawnOverlay, RespawnButton e RestartMatchButton."
            );

            enabled = false;
            return;
        }

        respawnButton.clicked += RequestRespawn;
        restartMatchButton.clicked += RequestRestartMatch;

        overlay.style.display = DisplayStyle.None;

        respawnButton.SetEnabled(false);
        restartMatchButton.SetEnabled(false);
    }

    private void OnEnable()
    {
        if (overlay != null && checkCoroutine == null)
            checkCoroutine = StartCoroutine(CheckPlayer());
    }

    private IEnumerator CheckPlayer()
    {
        while (true)
        {
            UpdateLocalPlayer();
            UpdateRoundManager();
            UpdateScreen();

            yield return new WaitForSeconds(0.2f);
        }
    }

    private void UpdateLocalPlayer()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            manager.SpawnManager == null)
        {
            ClearLocalPlayer();
            return;
        }

        NetworkObject player =
            manager.SpawnManager.GetLocalPlayerObject();

        if (player == null)
        {
            ClearLocalPlayer();
            return;
        }

        if (currentPlayerObjectId == player.NetworkObjectId &&
            localRespawn != null &&
            localHealth != null)
        {
            return;
        }

        currentPlayerObjectId = player.NetworkObjectId;

        localRespawn = player.GetComponent<PlayerRespawnNetwork>();
        localHealth = player.GetComponent<MechaHealth>();

        if (localRespawn == null)
            Debug.LogError("[RESPAWN] PlayerRespawnNetwork não encontrado.");

        if (localHealth == null)
            Debug.LogError("[RESPAWN] MechaHealth não encontrado.");
    }

    private void ClearLocalPlayer()
    {
        localRespawn = null;
        localHealth = null;
        currentPlayerObjectId = ulong.MaxValue;
    }

    private void UpdateRoundManager()
    {
        if (roundManager == null)
            roundManager = FindFirstObjectByType<RoundManager>();
    }

    private void UpdateScreen()
    {
        bool isDead = localHealth != null && localHealth.IsDead;

        if (!isDead)
        {
            Hide();
            return;
        }

        Show();

        bool canRespawn =
            localRespawn != null &&
            localRespawn.CanRespawn.Value;

        respawnButton.SetEnabled(canRespawn);

        restartMatchButton.SetEnabled(
            roundManager != null &&
            NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsClient
        );

        UnityEngine.Cursor.lockState =
            UnityEngine.CursorLockMode.None;

        UnityEngine.Cursor.visible = true;
    }

    public void Show()
    {
        if (overlay != null)
            overlay.style.display = DisplayStyle.Flex;
    }

    public void Hide()
    {
        if (overlay == null)
            return;

        overlay.style.display = DisplayStyle.None;

        if (respawnButton != null)
            respawnButton.SetEnabled(false);

        if (restartMatchButton != null)
            restartMatchButton.SetEnabled(false);
    }

    public void EnableRespawnButton()
    {
        if (respawnButton == null)
            return;

        bool canRespawn =
            localRespawn != null &&
            localRespawn.CanRespawn.Value;

        respawnButton.SetEnabled(canRespawn);
    }

    private void RequestRespawn()
    {
        Debug.Log("[RESPAWN] Botão de respawn clicado.");

        if (localRespawn == null ||
            localHealth == null ||
            !localHealth.IsDead ||
            !localRespawn.CanRespawn.Value)
        {
            Debug.LogWarning(
                "[RESPAWN] Respawn ainda não está disponível."
            );

            return;
        }

        respawnButton.SetEnabled(false);
        localRespawn.RequestRespawnServerRpc();
    }

    private void RequestRestartMatch()
    {
        Debug.Log("[MATCH] Botão de reiniciar clicado.");

        UpdateRoundManager();

        if (roundManager == null)
        {
            Debug.LogError(
                "[MATCH] RoundManager não encontrado na cena."
            );

            return;
        }

        if (NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsClient)
        {
            Debug.LogError(
                "[MATCH] Cliente não está conectado."
            );

            return;
        }

        restartMatchButton.SetEnabled(false);
        roundManager.RequestRestartMatchServerRpc();
    }

    private void OnDisable()
    {
        if (checkCoroutine != null)
        {
            StopCoroutine(checkCoroutine);
            checkCoroutine = null;
        }
    }

    private void OnDestroy()
    {
        if (respawnButton != null)
            respawnButton.clicked -= RequestRespawn;

        if (restartMatchButton != null)
            restartMatchButton.clicked -= RequestRestartMatch;
    }
}
