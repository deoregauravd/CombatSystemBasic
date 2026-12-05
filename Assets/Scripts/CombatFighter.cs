using System;
using UnityEngine;

[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(CharacterController))]
public class CombatFighter : MonoBehaviour
{
    public enum HitOutcome
    {
        Ignored,
        Blocked,
        Damaged,
        Killed
    }

    private struct AttackSpec
    {
        public int StateHash;
        public float ImpactNormalizedTime;
        public float Damage;
        public float Reach;
        public float Knockback;
    }

    private static readonly int LocomotionStateHash = Animator.StringToHash("Locomotion");
    private static readonly int BlockStateHash = Animator.StringToHash("Block");
    private static readonly int PunchJabStateHash = Animator.StringToHash("Punch_Jab");
    private static readonly int PunchCrossStateHash = Animator.StringToHash("Punch_Cross");
    private static readonly int KickRoundhouseStateHash = Animator.StringToHash("Kick_Roundhouse");
    private static readonly int HitReactionStateHash = Animator.StringToHash("Hit_Reaction");
    private static readonly int DeathStateHash = Animator.StringToHash("Death");

    private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
    private static readonly int IsBlockingHash = Animator.StringToHash("IsBlocking");
    private static readonly int BlockSpeedHash = Animator.StringToHash("BlockSpeed");
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    private static readonly int JabHash = Animator.StringToHash("Jab");
    private static readonly int CrossHash = Animator.StringToHash("Cross");
    private static readonly int KickHash = Animator.StringToHash("Kick");
    private static readonly int BlockHash = Animator.StringToHash("Block");
    private static readonly int HitHash = Animator.StringToHash("Hit");

    [Header("Stats")]
    [SerializeField] private string displayName = "Soldier";
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float jabDamage = 12f;
    [SerializeField] private float crossDamage = 18f;
    [SerializeField] private float kickDamage = 24f;
    [SerializeField] private float jabReach = 1.75f;
    [SerializeField] private float crossReach = 1.85f;
    [SerializeField] private float kickReach = 1.95f;
    [SerializeField, Range(0f, 1f)] private float attackFrontDotThreshold = 0.25f;

    [Header("Target")]
    [SerializeField] private CombatFighter targetFighter;

    private Animator _animator;
    private CharacterController _controller;
    private AttackSpec[] _attackSpecs;

    private float _currentHealth;
    private float _blockGraceTimer;
    private int _lastProcessedStateHash;
    private bool _strikeDeliveredThisState;
    private Vector3 _externalImpulse;

    public string DisplayName => displayName;
    public float MaxHealth => maxHealth;
    public float CurrentHealth => _currentHealth;
    public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(_currentHealth / maxHealth) : 0f;
    public bool IsDead { get; private set; }
    public int BlockedHitsCount { get; private set; }
    public int HitsTakenCount { get; private set; }
    public bool HasCounterPoise { get; set; }

    public CombatFighter TargetFighter
    {
        get => targetFighter;
        set => targetFighter = value;
    }

    public event Action<CombatFighter, float> OnDamaged;
    public event Action<CombatFighter> OnAttackBlocked;
    public event Action<CombatFighter> OnDied;
    public event Action<CombatFighter> OnReset;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _controller = GetComponent<CharacterController>();
        _currentHealth = maxHealth;

        _attackSpecs = new[]
        {
            new AttackSpec { StateHash = PunchJabStateHash, ImpactNormalizedTime = 0.34f, Damage = jabDamage, Reach = jabReach, Knockback = 1.6f },
            new AttackSpec { StateHash = PunchCrossStateHash, ImpactNormalizedTime = 0.38f, Damage = crossDamage, Reach = crossReach, Knockback = 2.2f },
            new AttackSpec { StateHash = KickRoundhouseStateHash, ImpactNormalizedTime = 0.36f, Damage = kickDamage, Reach = kickReach, Knockback = 3.0f }
        };
    }

    private void Update()
    {
        if (_blockGraceTimer > 0f)
        {
            _blockGraceTimer -= Time.deltaTime;
        }

        if (_externalImpulse.sqrMagnitude > 0.001f && _controller != null && _controller.enabled)
        {
            _controller.Move(_externalImpulse * Time.deltaTime);
            _externalImpulse = Vector3.Lerp(_externalImpulse, Vector3.zero, 10f * Time.deltaTime);
        }

        ProcessActiveAttackImpact();
    }

    public void NotifyBlockTriggered()
    {
        _blockGraceTimer = 0.08f;
    }

    public void UpdateDefendState(bool defendPressed, bool defendHeld)
    {
        if (_animator == null || IsDead) return;

        _animator.SetBool(IsBlockingHash, defendHeld);
        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
        bool inTransition = _animator.IsInTransition(0);

        if (defendPressed)
        {
            NotifyBlockTriggered();
            _animator.SetFloat(BlockSpeedHash, 1f);
            if (state.shortNameHash == BlockStateHash && !inTransition && state.normalizedTime > 0.52f)
            {
                _animator.CrossFade(BlockStateHash, 0.08f, 0, 0.18f);
            }
            else
            {
                _animator.SetTrigger(BlockHash);
            }
            return;
        }

        if (defendHeld)
        {
            NotifyBlockTriggered();
            if (state.shortNameHash == LocomotionStateHash && !inTransition)
            {
                _animator.SetFloat(BlockSpeedHash, 1f);
                _animator.SetTrigger(BlockHash);
            }
            else if (state.shortNameHash == BlockStateHash && !inTransition)
            {
                if (state.normalizedTime >= 0.34f && state.normalizedTime <= 0.56f)
                {
                    _animator.SetFloat(BlockSpeedHash, 0f);
                }
                else if (state.normalizedTime > 0.56f)
                {
                    _animator.SetFloat(BlockSpeedHash, 1f);
                    _animator.CrossFade(BlockStateHash, 0.08f, 0, 0.22f);
                }
                else
                {
                    _animator.SetFloat(BlockSpeedHash, 1f);
                }
            }
        }
        else
        {
            _animator.SetFloat(BlockSpeedHash, 1f);
        }
    }

    public bool IsInDefendAnimation()
    {
        if (_animator == null) return false;

        AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(0);
        if (_animator.IsInTransition(0))
        {
            AnimatorStateInfo next = _animator.GetNextAnimatorStateInfo(0);
            if (next.shortNameHash == BlockStateHash) return true;
            if (current.shortNameHash == BlockStateHash && next.shortNameHash != LocomotionStateHash) return true;
            return false;
        }

        return current.shortNameHash == BlockStateHash;
    }

    public bool IsDefending()
    {
        if (IsDead) return false;
        if (IsInDefendAnimation()) return true;
        if (_blockGraceTimer > 0f) return true;
        return _animator != null && _animator.GetBool(IsBlockingHash);
    }

    public bool IsAttacking()
    {
        if (_animator == null) return false;
        AnimatorStateInfo cur = _animator.GetCurrentAnimatorStateInfo(0);
        for (int i = 0; i < _attackSpecs.Length; i++)
        {
            if (cur.shortNameHash == _attackSpecs[i].StateHash) return true;
        }
        if (_animator.IsInTransition(0))
        {
            AnimatorStateInfo next = _animator.GetNextAnimatorStateInfo(0);
            for (int i = 0; i < _attackSpecs.Length; i++)
            {
                if (next.shortNameHash == _attackSpecs[i].StateHash) return true;
            }
        }
        return false;
    }

    public bool IsInHitStun()
    {
        if (_animator == null) return false;
        AnimatorStateInfo cur = _animator.GetCurrentAnimatorStateInfo(0);
        if (cur.shortNameHash == HitReactionStateHash || cur.shortNameHash == DeathStateHash) return true;
        if (_animator.IsInTransition(0))
        {
            AnimatorStateInfo next = _animator.GetNextAnimatorStateInfo(0);
            if (next.shortNameHash == HitReactionStateHash || next.shortNameHash == DeathStateHash) return true;
        }
        return false;
    }

    public HitOutcome TryReceiveHit(float damage, Vector3 attackerPosition, float knockback = 1.8f)
    {
        if (IsDead) return HitOutcome.Ignored;

        if (IsDefending())
        {
            BlockedHitsCount++;
            AddImpulse(attackerPosition, knockback * 0.25f);
            OnAttackBlocked?.Invoke(this);
            return HitOutcome.Blocked;
        }

        _currentHealth = Mathf.Max(0f, _currentHealth - damage);
        HitsTakenCount++;
        AddImpulse(attackerPosition, knockback);

        if (_currentHealth <= 0f)
        {
            IsDead = true;
            if (_animator != null)
            {
                _animator.SetBool(IsBlockingHash, false);
                _animator.SetBool(IsDeadHash, true);
            }
            OnDamaged?.Invoke(this, damage);
            OnDied?.Invoke(this);
            return HitOutcome.Killed;
        }

        if (_animator != null && !(HasCounterPoise && IsAttacking()))
        {
            _animator.SetTrigger(HitHash);
        }
        OnDamaged?.Invoke(this, damage);
        return HitOutcome.Damaged;
    }

    public void SetDeadManual(bool dead)
    {
        IsDead = dead;
        if (!dead && _currentHealth <= 0f)
        {
            _currentHealth = maxHealth;
        }
        if (_animator != null)
        {
            _animator.SetBool(IsDeadHash, dead);
        }
    }

    public void ResetFighter()
    {
        IsDead = false;
        HasCounterPoise = false;
        _currentHealth = maxHealth;
        BlockedHitsCount = 0;
        HitsTakenCount = 0;
        _externalImpulse = Vector3.zero;
        _blockGraceTimer = 0f;
        _strikeDeliveredThisState = false;
        _lastProcessedStateHash = 0;

        if (_animator != null)
        {
            _animator.SetBool(IsDeadHash, false);
            _animator.SetBool(IsBlockingHash, false);
            _animator.SetFloat(BlockSpeedHash, 1f);
            _animator.SetFloat(MoveXHash, 0f);
            _animator.SetFloat(MoveZHash, 0f);
            _animator.ResetTrigger(HitHash);
            _animator.ResetTrigger(JabHash);
            _animator.ResetTrigger(CrossHash);
            _animator.ResetTrigger(KickHash);
            _animator.ResetTrigger(BlockHash);
            _animator.Play(LocomotionStateHash, 0, 0f);
        }

        OnReset?.Invoke(this);
    }

    private void AddImpulse(Vector3 attackerPosition, float strength)
    {
        Vector3 dir = transform.position - attackerPosition;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            dir = -transform.forward;
        }
        _externalImpulse = dir.normalized * strength;
    }

    private void ProcessActiveAttackImpact()
    {
        if (IsDead || _animator == null || targetFighter == null || targetFighter.IsDead)
        {
            _lastProcessedStateHash = 0;
            _strikeDeliveredThisState = false;
            return;
        }

        AnimatorStateInfo cur = _animator.GetCurrentAnimatorStateInfo(0);
        if (cur.shortNameHash != _lastProcessedStateHash)
        {
            _lastProcessedStateHash = cur.shortNameHash;
            _strikeDeliveredThisState = false;
        }

        if (_strikeDeliveredThisState) return;

        for (int i = 0; i < _attackSpecs.Length; i++)
        {
            AttackSpec spec = _attackSpecs[i];
            if (cur.shortNameHash != spec.StateHash) continue;

            if (cur.normalizedTime >= spec.ImpactNormalizedTime)
            {
                _strikeDeliveredThisState = true;
                TryStrikeTarget(spec);
            }
            break;
        }
    }

    private void TryStrikeTarget(AttackSpec spec)
    {
        Vector3 delta = targetFighter.transform.position - transform.position;
        float verticalDelta = Mathf.Abs(delta.y);
        delta.y = 0f;

        float distanceSquared = delta.sqrMagnitude;
        if (distanceSquared > spec.Reach * spec.Reach || verticalDelta > 1.35f) return;

        if (distanceSquared > 0.0025f)
        {
            delta.Normalize();
            float dot = Vector3.Dot(transform.forward, delta);
            if (dot < attackFrontDotThreshold) return;
        }

        targetFighter.TryReceiveHit(spec.Damage, transform.position, spec.Knockback);
    }
}
