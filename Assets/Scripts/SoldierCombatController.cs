using UnityEngine;

[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(CombatFighter))]
public class SoldierCombatController : MonoBehaviour
{
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int IsBlockingHash = Animator.StringToHash("IsBlocking");
    private static readonly int BlockSpeedHash = Animator.StringToHash("BlockSpeed");
    private static readonly int JumpHash = Animator.StringToHash("Jump");
    private static readonly int DodgeHash = Animator.StringToHash("Dodge");
    private static readonly int JabHash = Animator.StringToHash("Jab");
    private static readonly int CrossHash = Animator.StringToHash("Cross");
    private static readonly int KickHash = Animator.StringToHash("Kick");
    private static readonly int HitHash = Animator.StringToHash("Hit");
    private static readonly int[] ComboHashes = { JabHash, CrossHash, KickHash };

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 2.2f;
    [SerializeField] private float runSpeed = 5.0f;
    [SerializeField] private float jumpHeight = 1.25f;
    [SerializeField] private float gravity = -22f;
    [SerializeField] private float turnSpeed = 10f;
    [SerializeField] private float minEnemySeparation = 0.80f;

    [Header("Dodge")]
    [SerializeField] private float dodgeSpeed = 4.5f;
    [SerializeField] private float dodgeDuration = 0.35f;

    [Header("Combat")]
    [SerializeField] private bool autoFaceEnemyOnAction = true;

    [Header("Camera & UI")]
    [SerializeField] private bool followWithMainCamera = true;
    [SerializeField] private Camera mainCamera;
    [SerializeField] private bool showControlsHint = true;

    private Animator _animator;
    private CharacterController _controller;
    private CombatFighter _fighter;
    private Camera _mainCam;
    private Vector3 _camOffset;
    private float _verticalVelocity;
    private float _dodgeTimer;
    private int _comboStep;

    private string _feedbackBanner = "";
    private float _feedbackTimer;
    private Color _feedbackColor = Color.white;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _controller = GetComponent<CharacterController>();
        _fighter = GetComponent<CombatFighter>();
        ValidateReferences();
        _mainCam = mainCamera;
        if (_mainCam != null)
        {
            _camOffset = _mainCam.transform.position - transform.position;
        }
    }

    private void OnValidate()
    {
        ValidateReferences();
    }

    private void ValidateReferences()
    {
        if (followWithMainCamera && mainCamera == null)
        {
            Debug.LogError($"{nameof(SoldierCombatController)} on {name} requires an Inspector reference for {nameof(mainCamera)} when camera following is enabled.", this);
        }
    }

    private void OnEnable()
    {
        if (_fighter != null)
        {
            _fighter.OnAttackBlocked += HandleAttackBlocked;
            _fighter.OnDamaged += HandleDamaged;
            _fighter.OnReset += HandleReset;
            if (_fighter.TargetFighter != null)
            {
                _fighter.TargetFighter.OnAttackBlocked += HandleEnemyBlocked;
            }
        }
    }

    private void OnDisable()
    {
        if (_fighter != null)
        {
            _fighter.OnAttackBlocked -= HandleAttackBlocked;
            _fighter.OnDamaged -= HandleDamaged;
            _fighter.OnReset -= HandleReset;
            if (_fighter.TargetFighter != null)
            {
                _fighter.TargetFighter.OnAttackBlocked -= HandleEnemyBlocked;
            }
        }
    }

    private void HandleEnemyBlocked(CombatFighter enemy)
    {
        _feedbackBanner = "ENEMY BLOCKED!";
        _feedbackColor = new Color(1f, 0.72f, 0.25f);
        _feedbackTimer = 0.9f;
    }

    private void HandleAttackBlocked(CombatFighter fighter)
    {
        _feedbackBanner = "BLOCKED! (0 DMG)";
        _feedbackColor = new Color(0.35f, 0.9f, 1f);
        _feedbackTimer = 1.15f;
    }

    private void HandleDamaged(CombatFighter fighter, float damage)
    {
        _feedbackBanner = $"HIT! -{Mathf.RoundToInt(damage)} HP";
        _feedbackColor = new Color(1f, 0.35f, 0.35f);
        _feedbackTimer = 1.0f;
    }

    private void HandleReset(CombatFighter fighter)
    {
        _dodgeTimer = 0f;
        _verticalVelocity = -2f;
        _feedbackTimer = 0f;
        _feedbackBanner = "";
        _animator.SetFloat(BlockSpeedHash, 1f);
        _animator.SetBool(IsBlockingHash, false);
    }

    private void Update()
    {
        if (_feedbackTimer > 0f)
        {
            _feedbackTimer -= Time.deltaTime;
        }

        if (Input.GetKeyDown(KeyCode.K))
        {
            _fighter.SetDeadManual(!_fighter.IsDead);
        }

        if (_fighter.IsDead)
        {
            _animator.SetBool(IsBlockingHash, false);
            _animator.SetFloat(BlockSpeedHash, 1f);
            ApplyGravityOnly();
            return;
        }

        HandleDefendInput();
        HandleMovement();
        HandleCombatActions();
    }

    private void LateUpdate()
    {
        if (!followWithMainCamera || _mainCam == null) return;
        Vector3 desiredPos = transform.position + _camOffset;
        _mainCam.transform.position = Vector3.Lerp(_mainCam.transform.position, desiredPos, 8f * Time.deltaTime);
    }

    private void HandleDefendInput()
    {
        bool blockPressed = Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.F);
        bool blockHeld = Input.GetMouseButton(1) || Input.GetKey(KeyCode.Alpha4) || Input.GetKey(KeyCode.F);

        if (blockPressed)
        {
            FaceTargetIfClose();
        }
        _fighter.UpdateDefendState(blockPressed, blockHeld);
    }

    private void HandleMovement()
    {
        bool grounded = _controller.isGrounded;
        if (grounded && _verticalVelocity < 0f)
        {
            _verticalVelocity = -2f;
        }

        if (_fighter.IsDefending() || _fighter.IsInHitStun())
        {
            ApplyGravityOnly();
            return;
        }

        float inputX = Input.GetAxisRaw("Horizontal");
        float inputZ = Input.GetAxisRaw("Vertical");
        Vector3 inputDir = new Vector3(inputX, 0f, inputZ);
        if (inputDir.sqrMagnitude > 1f) inputDir.Normalize();

        bool isRunning = Input.GetKey(KeyCode.LeftShift) && inputDir.sqrMagnitude > 0.01f;

        if (_dodgeTimer > 0f)
        {
            _dodgeTimer -= Time.deltaTime;
            Vector3 dodgeMove = -transform.forward * dodgeSpeed;
            _verticalVelocity += gravity * Time.deltaTime;
            dodgeMove.y = _verticalVelocity;
            _controller.Move(dodgeMove * Time.deltaTime);
            _animator.SetBool(IsGroundedHash, _controller.isGrounded);
            return;
        }

        if (grounded && Input.GetKeyDown(KeyCode.Space))
        {
            _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            _animator.SetTrigger(JumpHash);
        }
        else if (grounded && (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.LeftAlt)))
        {
            _dodgeTimer = dodgeDuration;
            _animator.SetTrigger(DodgeHash);
        }

        Vector3 moveWorld;
        if (_mainCam != null)
        {
            Vector3 camFwd = _mainCam.transform.forward;
            camFwd.y = 0f;
            camFwd.Normalize();
            Vector3 camRight = _mainCam.transform.right;
            camRight.y = 0f;
            camRight.Normalize();
            moveWorld = camFwd * inputDir.z + camRight * inputDir.x;
        }
        else
        {
            moveWorld = new Vector3(inputDir.x, 0f, inputDir.z);
        }

        if (isRunning && moveWorld.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveWorld, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, turnSpeed * Time.deltaTime);
        }

        float speed = isRunning ? runSpeed : walkSpeed;
        Vector3 velocity = moveWorld * speed;

        if (_fighter.TargetFighter != null && !_fighter.TargetFighter.IsDead && velocity.sqrMagnitude > 0.0001f)
        {
            Vector3 nextDelta = (transform.position + velocity * Time.deltaTime) - _fighter.TargetFighter.transform.position;
            nextDelta.y = 0f;
            if (nextDelta.sqrMagnitude < minEnemySeparation * minEnemySeparation)
            {
                Vector3 toEnemy = _fighter.TargetFighter.transform.position - transform.position;
                toEnemy.y = 0f;
                if (toEnemy.sqrMagnitude > 0.0001f)
                {
                    toEnemy.Normalize();
                    float toward = Vector3.Dot(velocity, toEnemy);
                    if (toward > 0f) velocity -= toEnemy * toward;
                }
            }
        }

        _verticalVelocity += gravity * Time.deltaTime;
        velocity.y = _verticalVelocity;
        _controller.Move(velocity * Time.deltaTime);

        Vector3 localMove = transform.InverseTransformDirection(moveWorld);
        float animScale = isRunning ? 2f : 1f;
        _animator.SetFloat(MoveXHash, localMove.x * animScale, 0.08f, Time.deltaTime);
        _animator.SetFloat(MoveZHash, localMove.z * animScale, 0.08f, Time.deltaTime);
        _animator.SetBool(IsGroundedHash, _controller.isGrounded);
    }

    private void ApplyGravityOnly()
    {
        if (_controller.isGrounded && _verticalVelocity < 0f)
        {
            _verticalVelocity = -2f;
        }
        _verticalVelocity += gravity * Time.deltaTime;
        _controller.Move(new Vector3(0f, _verticalVelocity, 0f) * Time.deltaTime);
        _animator.SetFloat(MoveXHash, 0f, 0.1f, Time.deltaTime);
        _animator.SetFloat(MoveZHash, 0f, 0.1f, Time.deltaTime);
        _animator.SetBool(IsGroundedHash, _controller.isGrounded);
    }

    private void HandleCombatActions()
    {
        if (_fighter.IsDefending()) return;

        if (Input.GetMouseButtonDown(0))
        {
            FaceTargetIfClose();
            TriggerComboStep();
        }
        else if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            FaceTargetIfClose();
            _animator.SetTrigger(JabHash);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            FaceTargetIfClose();
            _animator.SetTrigger(CrossHash);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            FaceTargetIfClose();
            _animator.SetTrigger(KickHash);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.H))
        {
            _animator.SetTrigger(HitHash);
        }
    }

    private void FaceTargetIfClose()
    {
        if (!autoFaceEnemyOnAction || _fighter.TargetFighter == null || _fighter.TargetFighter.IsDead) return;
        Vector3 dir = _fighter.TargetFighter.transform.position - transform.position;
        dir.y = 0f;
        float distanceSquared = dir.sqrMagnitude;
        if (distanceSquared > 0.01f && distanceSquared <= 16f)
        {
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
    }

    private void TriggerComboStep()
    {
        _animator.SetTrigger(ComboHashes[_comboStep]);
        _comboStep = (_comboStep + 1) % ComboHashes.Length;
    }
}
