using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CombatHUD : MonoBehaviour
{
    [Header("Fighters")]
    [SerializeField] private CombatFighter playerFighter;
    [SerializeField] private CombatFighter enemyFighter;
    [SerializeField] private EnemyCombatAI enemyAI;

    [Header("Scene UI References")]
    [SerializeField] private TMP_Text playerHealthText;
    [SerializeField] private TMP_Text enemyHealthText;
    [SerializeField] private GameObject endMatchPanel;
    [SerializeField] private GameObject gameOverObject;
    [SerializeField] private GameObject youWonObject;
    [SerializeField] private UnityEngine.UI.Button restartButton;

    private Vector3 _playerStartPos;
    private Quaternion _playerStartRot;
    private Vector3 _enemyStartPos;
    private Quaternion _enemyStartRot;
    private EnemyCombatAI _enemyAI;
    private int _lastPlayerHealth = int.MinValue;
    private int _lastEnemyHealth = int.MinValue;
    private bool _lastPlayerDefending;
    private bool _lastEnemyDefending;
    private bool _hasPlayerLabelState;
    private bool _hasEnemyLabelState;

    private void Awake()
    {
        ValidateReferences();
        CacheSpawnTransforms();

        if (restartButton != null)
        {
            restartButton.onClick.RemoveListener(RestartMatch);
            restartButton.onClick.AddListener(RestartMatch);
        }

        if (endMatchPanel != null)
        {
            endMatchPanel.SetActive(false);
        }
    }

    private void OnEnable()
    {
        SubscribeEvents();
        _hasPlayerLabelState = false;
        _hasEnemyLabelState = false;
        RefreshLabels();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void Update()
    {
        RefreshLabels();

        if (Input.GetKeyDown(KeyCode.R))
        {
            RestartMatch();
        }
    }

    private void OnValidate()
    {
        ValidateReferences();
    }

    private void ValidateReferences()
    {
        ValidateReference(playerFighter, nameof(playerFighter));
        ValidateReference(enemyFighter, nameof(enemyFighter));
        ValidateReference(enemyAI, nameof(enemyAI));
        ValidateReference(playerHealthText, nameof(playerHealthText));
        ValidateReference(enemyHealthText, nameof(enemyHealthText));
        ValidateReference(endMatchPanel, nameof(endMatchPanel));
        ValidateReference(gameOverObject, nameof(gameOverObject));
        ValidateReference(youWonObject, nameof(youWonObject));
        ValidateReference(restartButton, nameof(restartButton));
        _enemyAI = enemyAI;
    }

    private void ValidateReference(Object reference, string fieldName)
    {
        if (reference == null)
        {
            Debug.LogError($"{nameof(CombatHUD)} on {name} requires an Inspector reference for {fieldName}.", this);
        }
    }

    private void CacheSpawnTransforms()
    {
        if (playerFighter != null)
        {
            _playerStartPos = playerFighter.transform.position;
            _playerStartRot = playerFighter.transform.rotation;
        }
        if (enemyFighter != null)
        {
            _enemyStartPos = enemyFighter.transform.position;
            _enemyStartRot = enemyFighter.transform.rotation;
        }
    }

    private void SubscribeEvents()
    {
        if (playerFighter != null)
        {
            playerFighter.OnDied -= HandlePlayerDied;
            playerFighter.OnDied += HandlePlayerDied;
        }
        if (enemyFighter != null)
        {
            enemyFighter.OnDied -= HandleEnemyDied;
            enemyFighter.OnDied += HandleEnemyDied;
        }
    }

    private void UnsubscribeEvents()
    {
        if (playerFighter != null) playerFighter.OnDied -= HandlePlayerDied;
        if (enemyFighter != null) enemyFighter.OnDied -= HandleEnemyDied;
    }

    private void HandlePlayerDied(CombatFighter _)
    {
        ShowEndPanel(playerWon: false);
    }

    private void HandleEnemyDied(CombatFighter _)
    {
        ShowEndPanel(playerWon: true);
    }

    private void ShowEndPanel(bool playerWon)
    {
        if (endMatchPanel == null) return;
        endMatchPanel.SetActive(true);
        if (gameOverObject != null) gameOverObject.SetActive(!playerWon);
        if (youWonObject != null) youWonObject.SetActive(playerWon);
    }

    public void RestartMatch()
    {
        if (endMatchPanel != null) endMatchPanel.SetActive(false);

        ResetFighterTransform(playerFighter, _playerStartPos, _playerStartRot);
        ResetFighterTransform(enemyFighter, _enemyStartPos, _enemyStartRot);

        if (playerFighter != null) playerFighter.ResetFighter();
        if (enemyFighter != null) enemyFighter.ResetFighter();
        if (_enemyAI != null) _enemyAI.ResetAIState();

        RefreshLabels();
    }

    private static void ResetFighterTransform(CombatFighter fighter, Vector3 pos, Quaternion rot)
    {
        if (fighter == null) return;
        CharacterController cc = fighter.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        fighter.transform.SetPositionAndRotation(pos, rot);
        if (cc != null) cc.enabled = true;
    }

    private void RefreshLabels()
    {
        RefreshLabel(playerFighter, playerHealthText, ref _lastPlayerHealth, ref _lastPlayerDefending, ref _hasPlayerLabelState);
        RefreshLabel(enemyFighter, enemyHealthText, ref _lastEnemyHealth, ref _lastEnemyDefending, ref _hasEnemyLabelState);
    }

    private static void RefreshLabel(
        CombatFighter fighter,
        TMP_Text label,
        ref int lastHealth,
        ref bool lastDefending,
        ref bool hasState)
    {
        if (label == null || fighter == null) return;

        int health = Mathf.CeilToInt(fighter.CurrentHealth);
        bool defending = fighter.IsDefending();
        if (hasState && health == lastHealth && defending == lastDefending) return;

        label.text = $"HP: {health}/{Mathf.CeilToInt(fighter.MaxHealth)}{(defending ? " [BLOCK]" : "")}";
        lastHealth = health;
        lastDefending = defending;
        hasState = true;
    }
}
