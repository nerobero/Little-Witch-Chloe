using UnityEngine;
using Types;
using Unity.VisualScripting;
using System.Collections;

[RequireComponent(typeof(SpriteRenderer))]
public class EnemyControllerBase : MonoBehaviour, IResetable, IStatusEffect
{
    #region ReferenceClasses
    // Handler for enemy's movement
    protected EnemyMovement enemyMove;
    public EnemyMovement EnemyMove => enemyMove;
    
    // Handler for enemy's stat
    protected EnemyCharacterBase enemyStat;

    // Handler for enemy's attack system
    protected EnemyAttack enemyAttack;
    //protected StatusEffectController statusEffects;

    [SerializeField] protected EMonsterState enemyState;
    #endregion

    [Header("Attack")]
    [SerializeField] protected ESpawnType currentSpell = ESpawnType.FireBall;

    public bool isAttacking {get; protected set;}
    [SerializeField] protected float chargeThreshold = 1.5f; // seconds to trigger a charged attack
    [SerializeField] protected float maxChargeTime = 3f;
    protected float _attackPressTime = -1f;
    [SerializeField] protected float loseTargetTime = 4.0f; // time to change idle after missing the target (between 3 and 5 seconds)
    protected float _loseTimer = 0f;
    protected bool _hasTarget = false; // Is this monster detected player(target)
    [SerializeField] protected bool isProjectile; // Does this monster projectile attack?

    // Used Time.time instead of Time.deltaTime because
    // the charge logic is directly related to the actual timestamp,
    // which is not something that accumlates PER frame
    public float CurrentChargeRatio =>
        _attackPressTime < 0f ? 0f : Mathf.Clamp01((Time.time - _attackPressTime / maxChargeTime));

    // Jump => Flying transition related variables:
    // [Header("Jump => Flying transition")]
    // [SerializeField] private float flyingThreshold = 1.5f;
    // public bool IsFlying => _isFlying;
    // private bool _isFlying = false;
    // private float _jumpPressTime = -1f;

    [Header("Detection")]
    [SerializeField] protected Vector3 eyePoint;
    [SerializeField] protected LayerMask playerLayer;
    [SerializeField] protected float viewDistance;
    [SerializeField] protected float viewHeight;
    [SerializeField] protected float viewAngle;

    [SerializeField] protected float targetTimer = 0f;
    [SerializeField] protected const float FORGET_TIME = 5f;

    protected Coroutine thinkRoutine;
    protected WaitForSecondsTracked _interval;

    #region Setup
    protected virtual void Awake()
    {
        // Caching once, never having to re-fetch again:
        enemyMove = GetComponent<EnemyMovement>();
        enemyMove.OnBlinkFinished += ChangeStateToATKorChase;
        enemyAttack = GetComponent<EnemyAttack>();
        enemyStat = GetComponent<EnemyCharacterBase>();
        //statusEffects = GetComponent<StatusEffectController>();
        _interval = new WaitForSecondsTracked(0f);
        _detectElapsed = UnityEngine.Random.Range(0f, DETECT_INTERVAL); // stagger enemies across ticks
        // _animator = GetComponent<PlayerAnimator>();
    }

    protected virtual void Start()
    {
        //enemyState = EMonsterState.Idle;
        enemyMove = GetComponent<EnemyMovement>();

        enemyState = EMonsterState.Patrol;
        _interval.Reset(0.5f);
        thinkRoutine = StartCoroutine(ThinkRoutine());
        
        LevelManager.Instance.RegisterInstance(this);
    }
    #endregion

    protected virtual void FixedUpdate()
    {
        // if (statusEffects != null && statusEffects.IsStunned)
        //     return;
            
        // Detect player as target
        DetectPlayer();
    }

    // detection runs on a fixed interval instead of every physics tick
    private const float DETECT_INTERVAL = 0.1f;
    private float _detectElapsed;

    protected virtual void DetectPlayer()
    {
        _detectElapsed += Time.fixedDeltaTime;
        if (_detectElapsed < DETECT_INTERVAL) return;
        float elapsed = _detectElapsed; // real time since the last detection pass
        _detectElapsed = 0f;

        Collider2D hit;
        PlayerMovement playerMove = null;
        Vector3 worldEyePoint = transform.TransformPoint(eyePoint); 

        // 1. First detect the player to check the current platform layer of player movement
        hit = Physics2D.OverlapBox(worldEyePoint, new Vector2(viewDistance, viewHeight), 0.0f, playerLayer);
        //DrawDebugBox(eyePoint, new Vector2(viewDistance, viewHeight), Color.green);

        if(hit != null)
        {
            //Debug.Log(hit.gameObject);
            playerMove = hit.GetComponent<PlayerMovement>();
        }

        // 2. When player detected
        if(playerMove != null)
        {
            // if the player is on the different platform.
            if(enemyMove.IsBackground != playerMove.IsBackground)
            {
                PlayerDetected(true, hit.gameObject.transform.position);

                return;
            }
            // if the player is on the same platform
            else
            {
                // 3. Calculate the angle
                // the forward vector
                float cosThreshold = Mathf.Cos(viewAngle * 0.5f * Mathf.Deg2Rad); 

                //Vector2 forward = transform.right * enemyMove.MoveDir;
                Vector2 baseForward = transform.right * enemyMove.MoveDir;
                Vector2 forward = baseForward;
                Vector2 dirToPlayer = (hit.transform.position - transform.position).normalized;

                if(_hasTarget)
                {
                    if (Vector2.Dot(baseForward, dirToPlayer) > 0f) 
                    {
                        // Aligns the central axis of the field of view with the player (turns head to look).
                        forward = dirToPlayer; 
                    }
                }

                // Calculate the angle of two vectors
                float dot = Vector2.Dot(forward, dirToPlayer);

                // if the calculated angle is smaller than the half of the view angle
                if(dot > cosThreshold)
                {
                    // Check the obstacles(wall) between player and this
                    Vector2 dirToTarget = (hit.gameObject.transform.position - worldEyePoint).normalized;
                    float distsToTarget = Vector2.Distance(hit.gameObject.transform.position, transform.position);

                    LayerMask mask = enemyMove.IsBackground ? LayerMask.GetMask("Background_Platform") : LayerMask.GetMask("Foreground_Platform");

                    // Do raycast for dectect the obstacles
                    RaycastHit2D rayHit = Physics2D.Raycast(worldEyePoint, dirToTarget, distsToTarget, mask);


                    if(rayHit.collider == null)
                    {
                        // the player is in view triangle
                        PlayerDetected(false, hit.gameObject.transform.position);
                        
                        return;
                    }
                }
            }
        }

        // already has target
        if (_hasTarget)
        {
            targetTimer -= elapsed; // Reduce the timer

            // the timer is over
            if (targetTimer <= 0)
            {
                // when the timer is over, or there is no target, 
                enemyState = EMonsterState.Patrol;
                enemyMove.shouldStop = false;
                if(_hasTarget)
                {
                    enemyMove.StopChasing();
                    //Think();
                }
                _hasTarget = false;
                return;
            }
        }
    }

    protected void OnDrawGizmos()
    {
        if (enemyMove == null)
            return;

        Vector3 worldEyePoint = transform.TransformPoint(eyePoint);

        // OverlapBox
        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(worldEyePoint, new Vector3(viewDistance, viewHeight, 0));

        Vector2 baseForward = transform.right * enemyMove.MoveDir;
        Vector2 forward = baseForward;

        Collider2D hit = Physics2D.OverlapBox(
            worldEyePoint,
            new Vector2(viewDistance, viewHeight),
            0f,
            playerLayer);

        if (_hasTarget && hit != null)
        {
            Vector2 dirToPlayer =
                (hit.transform.position - transform.position).normalized;

            if (Vector2.Dot(baseForward, dirToPlayer) > 0f)
                forward = dirToPlayer;
        }

        // ===== FOV =====

        Gizmos.color = Color.yellow;

        Vector3 left =
            Quaternion.Euler(0, 0, viewAngle * 0.5f) * forward;

        Vector3 right =
            Quaternion.Euler(0, 0, -viewAngle * 0.5f) * forward;

        Gizmos.DrawLine(worldEyePoint, worldEyePoint + left * viewDistance);
        Gizmos.DrawLine(worldEyePoint, worldEyePoint + right * viewDistance);
        Gizmos.DrawLine(
            worldEyePoint + left * viewDistance,
            worldEyePoint + right * viewDistance);

        // ===== Center Axis =====

        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(worldEyePoint, forward * viewDistance);

        Gizmos.color = Color.green;
        Gizmos.DrawRay(worldEyePoint, baseForward * viewDistance);
    }

    protected virtual void PlayerDetected(bool bIsDifferentPlatform, Vector2 hitPosition)
    {
        _hasTarget = true;
        targetTimer = FORGET_TIME; // initialize the timer as 5 seconds.

        // Remove the delayed function call(think)
        CancelInvoke();

        if(bIsDifferentPlatform)
        {
            enemyMove.targetPosition = hitPosition;
            enemyMove.OnBlinkCallback();
        }
        else
        {
            ChangeStateToATKorChase(hitPosition);
        }
    }

    protected virtual void ChangeStateToATKorChase(Vector2 position)
    {
        enemyMove.AnimController.SetToIsAttacking(true);
        
        enemyAttack.isBackground = enemyMove.IsBackground;
        
        if(isProjectile)
        {
            enemyState = EMonsterState.Attack;
            enemyMove.targetPosition = position;
            enemyMove.shouldStop = true;
        }
        else
        {
            enemyState = EMonsterState.Chase;
            enemyMove.MoveToTarget(position);
        }
        
        //Think();
    }

    protected virtual void onAttack()
    {
        if(enemyStat.IsDead) return;
        //if(enemyStat.IsDead || (statusEffects != null && !statusEffects.CanAttack)) return;
        
        bool shouldFacingLeft = enemyMove.targetPosition.x < transform.position.x;
        // IsFacingRight of enemy is same as is facing left
        if (shouldFacingLeft != enemyMove.AnimController.IsFacingRight)
        {
            Debug.Log("Turn?");
            
            enemyMove.SetMoveDirection(enemyMove.MoveDir * -1);
        }
    }

    protected IEnumerator ThinkRoutine()
    {
        while(!enemyStat.IsDead)
        {
            Think();
            yield return _interval;
        }
    }

    // AI behavior
    protected virtual void Think()
    {
        // if (statusEffects != null && !statusEffects.CanAttack)
        //     return;
        switch(enemyState)
        {
            case EMonsterState.Attack:
                // HERE ATTACK LOGIC
                FireProjectile();
                //Invoke("Think", 0.5f);
            break;
            case EMonsterState.Chase:
                //enemyMove.MoveToTarget();
                //Invoke("Think", 0.5f);
            break;
            case EMonsterState.Idle:
                //CancelInvoke();
            break;
            default:
                enemyMove.Think();
                //Invoke("Think", 0.5f);
            break;

        }
    }

    // protected virtual void OnBecameVisible()
    // {
    //     //Debug.Log("Become Visible");
    //     enabled = true;
    //     enemyMove.enabled = true;
    //     enemyState = EMonsterState.Patrol;
    //     _interval.Reset(0.5f);
    //     thinkRoutine = StartCoroutine(ThinkRoutine());
    //     //Think();
    // }

    // protected virtual void OnBecameInvisible()
    // {
    //     //Debug.Log("Become Invisible");
    //     enabled = false;
    //     enemyMove.enabled = false;
    //     enemyState = EMonsterState.Idle;
    //     StopAllCoroutines();
    //     // StopCoroutine(thinkRoutine);
    // }

    void OnEnable()
    {
        // subscribe the event: OnHit
        enemyStat.OnHPChanged += OnHit;
        enemyStat.OnDeath += Death;
    }

    void OnDisable()
    {
        // release subscription for escaping memory leak
        enemyStat.OnHPChanged -= OnHit;
        enemyStat.OnDeath -= Death;
    }

    void OnHit(float currentHP, float maxHP, GameObject instigator)
    {
        // 여기서 타겟을 플레이어로 설정하고 타이머를 5초로 세팅
        var playerMove = instigator.GetComponent<PlayerMovement>();

        if(playerMove == null)
        {
            return;
        }

        bool shouldFacingLeft = instigator.transform.position.x < transform.position.x;
        // IsFacingRight of enemy is same as is facing left
        if (shouldFacingLeft != enemyMove.AnimController.IsFacingRight)
        {
            enemyMove.SetMoveDirection(enemyMove.MoveDir * -1);
        }

        PlayerDetected(enemyMove.IsBackground != playerMove.IsBackground, instigator.transform.position);
    }


    protected virtual void FireProjectile()
    {
        float probability = (float)Random.Range(0, 100) / 100.0f;

        if(probability >= 0.7f)
        {
            FireNormal();
        }
        else
        {
            // Temp
            FireCharged(0.0f);
        }
    }

    protected virtual void FireNormal()
    {
        PoolObjectManager.Instance.Get(currentSpell);
        
    }

    protected virtual void FireCharged(float chargeRatio)
    {
        
    }

    protected virtual void Death()
    {
        enemyMove.Death();
    }

    public virtual void ResetState()
    {
        gameObject.SetActive(true);
        enemyMove.ResetState();
        enemyStat.ResetState();
        _interval.Reset(0.5f);
        thinkRoutine = StartCoroutine(ThinkRoutine());
    }

    
    public virtual void Fallen()
    {
       enemyStat.TakeDamageHelper(null, enemyStat.MaxHP, EElementType.None);

       enemyMove.Fallen();
    }

    #region StatusEffect
    public void ApplyStatusEffect(ActiveStatusEffect effect)
    {
        switch(effect.definition.Type)
        {
            case EStatusEffectType.AttackUp:
                enemyAttack.AddDamageMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.AttackDown:
                enemyAttack.ReduceDamageMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.AttackSpeedUp:
                enemyAttack.AddAttackSpeedMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.AttackSpeedDown:
                enemyAttack.ReduceAttackSpeedMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.MoveSpeedUp:
                enemyMove.AddSpeedMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.Slow:
                enemyMove.ReduceSpeedMultiplier(effect.definition.Magnitude);
            break;

            // Not implemented
            case EStatusEffectType.DefenseUp:
            case EStatusEffectType.Shield:
            case EStatusEffectType.DefenseDown:
            break;

            // CC
            // These things make the character not be able to move.
            case EStatusEffectType.Stun:
                enemyStat.AddCrowdControl(effect.definition.CCType);
                enemyMove.SetCouldMove(false);
            break;
            case EStatusEffectType.Root:
                enemyStat.AddCrowdControl(effect.definition.CCType);
                enemyMove.SetCouldMove(false);
            break;
            case EStatusEffectType.Knockback:
                Vector2 knockbackDir = (transform.position - effect.instigator.transform.position).normalized;
                enemyStat.AddCrowdControl(effect.definition.CCType);
                enemyMove.ApplyKnockback(knockbackDir, effect.definition.Magnitude);
            break;
            case EStatusEffectType.Fear:
                enemyStat.AddCrowdControl(effect.definition.CCType);
            break;
            case EStatusEffectType.Blind:
                enemyStat.AddCrowdControl(effect.definition.CCType);
            break;

        }
    }

    //public void RemoveStatusEffect(EStatusEffectType type, float magnitude)
    public void RemoveStatusEffect(ActiveStatusEffect effect)
    {
        switch(effect.definition.Type)
        {
            case EStatusEffectType.AttackUp:
                enemyAttack.ReduceDamageMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.AttackDown:
                enemyAttack.AddDamageMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.AttackSpeedUp:
                enemyAttack.ReduceAttackSpeedMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.AttackSpeedDown:
                enemyAttack.AddAttackSpeedMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.MoveSpeedUp:
                enemyMove.ReduceSpeedMultiplier(effect.definition.Magnitude);
            break;
            case EStatusEffectType.Slow:
                enemyMove.AddSpeedMultiplier(effect.definition.Magnitude);
            break;

            // Not implemented
            case EStatusEffectType.DefenseUp:
            case EStatusEffectType.Shield:
            case EStatusEffectType.DefenseDown:
            break;
            
            // CC
            case EStatusEffectType.Stun:
                enemyStat.RemoveCrowdControl(effect.definition.CCType);
                enemyMove.SetCouldMove(true);
            break;
            case EStatusEffectType.Root:
                enemyStat.RemoveCrowdControl(effect.definition.CCType);
                enemyMove.SetCouldMove(true);
            break;
            case EStatusEffectType.Knockback:
                enemyStat.RemoveCrowdControl(effect.definition.CCType);
            break;
            case EStatusEffectType.Fear:
                enemyStat.RemoveCrowdControl(effect.definition.CCType);
            break;
            case EStatusEffectType.Blind:
                enemyStat.RemoveCrowdControl(effect.definition.CCType);
            break;
        }
    }
    #endregion

    #region Stun
    protected virtual void Stun()
    {
        enemyMove.SetCouldMove(false);
        StopCoroutine(thinkRoutine);
    }

    protected virtual void StunFinished()
    {
        enemyMove.SetCouldMove(true);
        thinkRoutine = StartCoroutine(ThinkRoutine());
    }
    #endregion
}
