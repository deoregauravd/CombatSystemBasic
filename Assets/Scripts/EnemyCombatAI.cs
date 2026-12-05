using UnityEngine;

[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(CombatFighter))]
public class EnemyCombatAI : MonoBehaviour
{
    private static readonly int LocomotionStateHash = Animator.StringToHash("Locomotion");
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int DodgeHash = Animator.StringToHash("Dodge");
    private static readonly int JabHash = Animator.StringToHash("Jab");
    private static readonly int CrossHash = Animator.StringToHash("Cross");
    private static readonly int KickHash = Animator.StringToHash("Kick");
    private static readonly int[] AttackPattern = { JabHash, CrossHash, KickHash, JabHash, KickHash };

    [Header("Target")]
    [SerializeField] private Transform playerTarget;

    [Header("Movement & Arena")]
    [SerializeField] private float walkSpeed = 2.4f;
    [SerializeField] private float runSpeed = 4.6f;
    [SerializeField] private float turnSpeed = 10f;
    [SerializeField] private float gravity = -22f;
    [SerializeField] private float minSeparation = 0.82f;
    [SerializeField] private Vector2 arenaMinXZ = new Vector2(-5.5f, -4.3f);
    [SerializeField] private Vector2 arenaMaxXZ = new Vector2(5.5f, 6.5f);

    [Header("Dodge & Defense")]
    [SerializeField] private float dodgeSpeed = 4.6f;
    [SerializeField] private float dodgeDuration = 0.36f;
    [SerializeField, Range(0f, 1f)] private float reactiveBlockChance = 0.72f;
    [SerializeField, Range(0f, 1f)] private float reactiveDodgeChance = 0.18f;
    [SerializeField] private int comboBreakerHits = 2;

    [Header("Combat AI")]
     [SerializeField] private float chaseRunDistance = 3.2f;
     [SerializeField] private float attackRange = 1.80f;
     [SerializeField] private float tooCloseDistance = 0.70f;
     [SerializeField] private float minAttackCooldown = 0.25f;
     [SerializeField] private float maxAttackCooldown = 0.65f;

    private Animator _animator;
    private CharacterController _controller;
    private CombatFighter _fighter;
    private CombatFighter _playerFighter;

    private float _verticalVelocity;
    private float _attackCooldown = 0.55f;
    private float _strafeTimer;
    private int _strafeDir = 1;
    private int _attackPatternIndex;
    private int _comboHitsRemaining;

    private float _dodgeTimer;
    private float _guardHoldTimer;
    private bool _guardJustPressed;
    private float _defenseReactCooldown;

    private bool _wasPlayerAttacking;
    private int _consecutiveHitsTaken;
    private float _hitComboWindowTimer;

    public Transform PlayerTarget
    {
        get => playerTarget;
        set
        {
            playerTarget = value;
            _playerFighter = playerTarget != null ? playerTarget.GetComponent<CombatFighter>() : null;
        }
    }

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _controller = GetComponent<CharacterController>();
        _fighter = GetComponent<CombatFighter>();
        ValidateReferences();
        if (playerTarget != null)
        {
            _playerFighter = playerTarget.GetComponent<CombatFighter>();
            if (_fighter.TargetFighter == null && _playerFighter != null)
            {
                _fighter.TargetFighter = _playerFighter;
            }
        }
    }

    private void OnEnable()
    {
        if (_fighter != null)
        {
            _fighter.OnDamaged += HandleDamaged;
            _fighter.OnAttackBlocked += HandleBlockedIncomingAttack;
            _fighter.OnReset += HandleReset;
        }
    }

    private void OnDisable()
    {
        if (_fighter != null)
        {
            _fighter.OnDamaged -= HandleDamaged;
            _fighter.OnAttackBlocked -= HandleBlockedIncomingAttack;
            _fighter.OnReset -= HandleReset;
        }
    }

    private void OnValidate()
    {
        ValidateReferences();
    }

    private void ValidateReferences()
    {
        if (playerTarget == null)
        {
            Debug.LogError($"{nameof(EnemyCombatAI)} on {name} requires an Inspector reference for {nameof(playerTarget)}.", this);
        }
    }

    private void HandleDamaged(CombatFighter _, float __)
    {
        _consecutiveHitsTaken++;
        _hitComboWindowTimer = 2.0f;

        if (_consecutiveHitsTaken >= comboBreakerHits && !_fighter.IsDead)
        {
            _consecutiveHitsTaken = 0;
            _guardHoldTimer = 0.65f;
            _guardJustPressed = true;
            _comboHitsRemaining = 2;
            _fighter.HasCounterPoise = true;
            _attackCooldown = 0.08f;
        }
    }

    private void HandleBlockedIncomingAttack(CombatFighter _)
    {
        _guardHoldTimer = Mathf.Min(_guardHoldTimer, 0.12f);
        _comboHitsRemaining = Mathf.Max(_comboHitsRemaining, 2);
        _fighter.HasCounterPoise = true;
        _attackCooldown = 0.04f;
    }

    private void HandleReset(CombatFighter _)
    {
        ResetAIState();
    }

    public void ResetAIState()
    {
        _attackCooldown = 0.55f;
        _strafeTimer = 0f;
        _attackPatternIndex = 0;
        _comboHitsRemaining = 0;
        _dodgeTimer = 0f;
        _guardHoldTimer = 0f;
        _guardJustPressed = false;
        _defenseReactCooldown = 0f;
        _wasPlayerAttacking = false;
        _consecutiveHitsTaken = 0;
        _hitComboWindowTimer = 0f;
        _verticalVelocity = -2f;

        if (_fighter != null)
        {
            _fighter.HasCounterPoise = false;
        }

        if (_animator != null)
        {
            _animator.ResetTrigger(JabHash);
            _animator.ResetTrigger(CrossHash);
            _animator.ResetTrigger(KickHash);
            _animator.ResetTrigger(DodgeHash);
            _animator.SetFloat(MoveXHash, 0f);
            _animator.SetFloat(MoveZHash, 0f);
        }
    }

    private void Update()
    {
        UpdateTimers();
        UpdateGravityBaseline();

        if (_fighter.IsDead || playerTarget == null || (_playerFighter != null && _playerFighter.IsDead))
        {
            _fighter.UpdateDefendState(false, false);
            MoveWithGravity(Vector3.zero, 0f, 0f);
            return;
        }

        Vector3 toPlayer = playerTarget.position - transform.position;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;
        Vector3 dirToPlayer = dist > 0.001f ? toPlayer / dist : transform.forward;

        EvaluateReactiveDefense(dist, dirToPlayer);

        bool holdingGuard = _guardHoldTimer > 0f;
        bool pressedGuard = _guardJustPressed;
        _guardJustPressed = false;
        _fighter.UpdateDefendState(pressedGuard, holdingGuard);

        if (_dodgeTimer > 0f)
        {
            _dodgeTimer -= Time.deltaTime;
            RotateToward(dirToPlayer);
            MoveWithGravity(-transform.forward * dodgeSpeed, 0f, 0f);
            return;
        }

        if (holdingGuard || _fighter.IsInDefendAnimation())
        {
            RotateToward(dirToPlayer);
            MoveWithGravity(Vector3.zero, 0f, 0f);
            return;
        }

        if (_fighter.IsInHitStun())
        {
            MoveWithGravity(Vector3.zero, 0f, 0f);
            return;
        }

        if (_fighter.IsAttacking())
        {
            AnimatorStateInfo cur = _animator.GetCurrentAnimatorStateInfo(0);
            if (cur.normalizedTime < 0.28f)
            {
                RotateToward(dirToPlayer);
            }
            MoveWithGravity(Vector3.zero, 0f, 0f);
            return;
        }

        if (_comboHitsRemaining <= 0)
        {
            _fighter.HasCounterPoise = false;
        }

        RotateToward(dirToPlayer);

        if (dist > attackRange)
        {
            bool shouldRun = dist > chaseRunDistance || _comboHitsRemaining > 0;
            float speed = shouldRun ? runSpeed : walkSpeed;
            float animZ = shouldRun ? 2f : 1f;
            MoveWithGravity(dirToPlayer * speed, 0f, animZ);
            return;
        }

        _attackCooldown -= Time.deltaTime;
        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
        bool canAttack = _attackCooldown <= 0f
                         && _controller.isGrounded
                         && state.shortNameHash == LocomotionStateHash
                         && !_animator.IsInTransition(0);

        if (canAttack)
        {
            TriggerNextAttack();
            MoveWithGravity(Vector3.zero, 0f, 0f);
            return;
        }

        UpdateFootwork(dirToPlayer, dist);
    }

    private void UpdateTimers()
    {
        if (_guardHoldTimer > 0f) _guardHoldTimer -= Time.deltaTime;
        if (_defenseReactCooldown > 0f) _defenseReactCooldown -= Time.deltaTime;

        if (_hitComboWindowTimer > 0f)
        {
            _hitComboWindowTimer -= Time.deltaTime;
            if (_hitComboWindowTimer <= 0f)
            {
                _consecutiveHitsTaken = 0;
            }
        }
    }

    private void EvaluateReactiveDefense(float dist, Vector3 dirToPlayer)
    {
        bool playerAttacking = _playerFighter != null && _playerFighter.IsAttacking();
        bool risingAttack = playerAttacking && !_wasPlayerAttacking;
        _wasPlayerAttacking = playerAttacking;

        if (!risingAttack || dist > 3.0f || _defenseReactCooldown > 0f) return;
        if (_guardHoldTimer > 0f || _dodgeTimer > 0f || _fighter.IsAttacking()) return;

        float roll = Random.value;
        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);

        if (roll < reactiveBlockChance)
        {
            RotateToward(dirToPlayer);
            _guardHoldTimer = Random.Range(0.55f, 0.90f);
            _guardJustPressed = true;
            _defenseReactCooldown = 0.70f;
        }
        else if (roll < reactiveBlockChance + reactiveDodgeChance
                 && _controller.isGrounded
                 && state.shortNameHash == LocomotionStateHash
                 && !_animator.IsInTransition(0))
        {
            RotateToward(dirToPlayer);
            _dodgeTimer = dodgeDuration;
            _animator.SetTrigger(DodgeHash);
            _defenseReactCooldown = 0.85f;
            _attackCooldown = 0.25f;
        }
    }

    private void UpdateFootwork(Vector3 dirToPlayer, float dist)
    {
        if (dist < tooCloseDistance)
        {
            MoveWithGravity(-dirToPlayer * (walkSpeed * 0.75f), 0f, -0.8f);
            return;
        }

        _strafeTimer -= Time.deltaTime;
        if (_strafeTimer <= 0f)
        {
            _strafeTimer = Random.Range(0.65f, 1.35f);
            float roll = Random.value;
            _strafeDir = roll < 0.40f ? -1 : (roll < 0.80f ? 1 : 0);
        }

        Vector3 right = Vector3.Cross(Vector3.up, dirToPlayer).normalized;
        Vector3 strafeMove = right * (_strafeDir * walkSpeed * 0.75f);
        MoveWithGravity(strafeMove, _strafeDir * 0.85f, 0f);
    }

    private void TriggerNextAttack()
    {
        _animator.ResetTrigger(JabHash);
        _animator.ResetTrigger(CrossHash);
        _animator.ResetTrigger(KickHash);

        if (_comboHitsRemaining <= 0)
        {
            _comboHitsRemaining = Random.Range(3, 5);
        }

        int chosen = AttackPattern[_attackPatternIndex];
        _attackPatternIndex = (_attackPatternIndex + 1) % AttackPattern.Length;

        _animator.SetTrigger(chosen);
        _comboHitsRemaining--;

        _attackCooldown = _comboHitsRemaining > 0
            ? 0.08f
            : Random.Range(minAttackCooldown, maxAttackCooldown);
    }

    private void RotateToward(Vector3 flatDir)
    {
        if (flatDir.sqrMagnitude < 0.0001f) return;
        Quaternion targetRot = Quaternion.LookRotation(flatDir, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
    }

    private void UpdateGravityBaseline()
    {
        if (_controller.isGrounded && _verticalVelocity < 0f)
        {
            _verticalVelocity = -2f;
        }
    }

    private void MoveWithGravity(Vector3 horizontalVelocity, float animX, float animZ)
    {
        if (playerTarget != null && horizontalVelocity.sqrMagnitude > 0.0001f)
        {
            Vector3 nextDelta = (transform.position + horizontalVelocity * Time.deltaTime) - playerTarget.position;
            nextDelta.y = 0f;
            if (nextDelta.sqrMagnitude < minSeparation * minSeparation)
            {
                Vector3 toTarget = playerTarget.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.0001f)
                {
                    toTarget.Normalize();
                    float towardDot = Vector3.Dot(horizontalVelocity, toTarget);
                    if (towardDot > 0f)
                    {
                        horizontalVelocity -= toTarget * towardDot;
                    }
                }
            }
        }

        Vector3 predictedPos = transform.position + horizontalVelocity * Time.deltaTime;
        if (predictedPos.x < arenaMinXZ.x && horizontalVelocity.x < 0f) horizontalVelocity.x = 0f;
        if (predictedPos.x > arenaMaxXZ.x && horizontalVelocity.x > 0f) horizontalVelocity.x = 0f;
        if (predictedPos.z < arenaMinXZ.y && horizontalVelocity.z < 0f) horizontalVelocity.z = 0f;
        if (predictedPos.z > arenaMaxXZ.y && horizontalVelocity.z > 0f) horizontalVelocity.z = 0f;

        _verticalVelocity += gravity * Time.deltaTime;
        Vector3 move = horizontalVelocity;
        move.y = _verticalVelocity;
        _controller.Move(move * Time.deltaTime);

        _animator.SetFloat(MoveXHash, animX, 0.1f, Time.deltaTime);
        _animator.SetFloat(MoveZHash, animZ, 0.1f, Time.deltaTime);
        _animator.SetBool(IsGroundedHash, _controller.isGrounded);
    }
}
