using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Types;

/// <summary>
/// Player charged-attack projectile. Unlike <see cref="ProjectileBase"/> (fire-and-forget,
/// returns to pool on first hit), this runs through three phases after being fired:
/// Charge (windup, no damage) -> Execute (deals periodic AoE damage, behavior depends on
/// <see cref="EChargedDeliveryMode"/>) -> Dissipate (plays its dissipate animation, then
/// returns to pool). Instantiation/pooling is managed by <see cref="PoolObjectManager"/>,
/// same as ProjectileBase.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Collider2D))]
[RequireComponent(typeof(Animator))]
public class ChargedProjectileBase : MonoBehaviour, IResetable
{
    [Header("Delivery")]
    // Projectile: flies for flightDuration, then settles in place and bursts.
    // Stationary: never moves from the cast point, only bursts (may spin cosmetically).
    [SerializeField] private EChargedDeliveryMode deliveryMode = EChargedDeliveryMode.Projectile;

    [SerializeField] private float dealtDamage;
    [SerializeField] private float speed;
    [SerializeField] private ESpawnType spawnType;
    [SerializeField] private EElementType elementType;
    [SerializeField] private string fmodEventName = "";
    // added to the spawn rotation to correct for the sprite's authored facing; set 180 if the sprite points back at the player
    [SerializeField] private float spriteAngleOffset = 0f;

    [Header("Phase durations (seconds)")]
    // the Charge phase has no fixed duration: it lasts as long as the player holds the button
    // total time spent in the Execute phase - this differs per element type, tune per prefab
    [SerializeField] private float executePhaseDuration = 2f;
    [SerializeField] private float dissipatePhaseDuration = 0.3f;

    [Header("Execute - Projectile mode only")]
    // how long it travels before settling in place to start bursting; ignored in Stationary mode
    [SerializeField] private float flightDuration = 1f;
    // when true, anything the projectile touches while flying takes damage once (same shape as the AoE)
    [SerializeField] private bool damageDuringFlight = true;

    [Header("Execute - Stationary mode only")]
    // cosmetic spin while it sits in place bursting; ignored in Projectile mode
    [SerializeField] private float rotationSpeed = 180f;

    [Header("Execute - periodic AoE damage (both modes)")]
    [SerializeField] private float damageTickInterval = 1f;
    [SerializeField] private float damageRadius = 1f;
    // when true, the AoE burst uses a capsule shape (damageRadius + damageHalfHeight) instead of a circle
    [SerializeField] private bool useCapsuleAoE = false;
    [SerializeField] private float damageHalfHeight = 0f;

    private Collider2D _collider;
    private Rigidbody2D _projRB;
    private SpriteRenderer _spriteRenderer;
    private Collider2D _instigatorCollider;
    private Animator _animator;

    private static readonly int ChargeHash = Animator.StringToHash("Charge");
    private static readonly int ExecuteHash = Animator.StringToHash("Execute");
    private static readonly int BurstHash = Animator.StringToHash("Burst");
    private static readonly int DissipateHash = Animator.StringToHash("Dissipate");
    private static readonly int IsResetHash = Animator.StringToHash("IsReset");

    private bool _isFired = false;
    private bool _isBackground;
    private bool _isRotating = false;
    private bool _isCharging = false;
    private readonly HashSet<StatManager> _flightHits = new HashSet<StatManager>();
    private Transform _followPoint;
    private Coroutine _phaseRoutine;

    protected int fgLayer;
    protected int bgLayer;

    protected GameObject instigator;
    protected StatManager instigatorStat;

    public EChargedProjectilePhase CurrentPhase { get; private set; }

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        _projRB = GetComponent<Rigidbody2D>();
        _animator = GetComponent<Animator>();
        _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        _projRB.gravityScale = 0f;

        fgLayer = LayerMask.NameToLayer("Foreground_Projectiles");
        bgLayer = LayerMask.NameToLayer("Background_Projectiles");
    }

    private void Update()
    {
        if (_isRotating)
            transform.Rotate(0f, 0f, rotationSpeed * Time.deltaTime);
    }

    private void LateUpdate()
    {
        // while the player is still holding the button, the charge effect tracks the attack point
        if (_isCharging && _followPoint != null)
            ApplyPoseFromFollowPoint();
    }

    private void ApplyPoseFromFollowPoint()
    {
        // the fire point's up vector points at the cursor, so the aim angle is its z rotation + 90
        float aimAngle = _followPoint.eulerAngles.z + 90f + spriteAngleOffset;

        // skip the write when the aim hasn't moved, so a still cursor causes no transform/physics sync
        if (transform.position == _followPoint.position && Mathf.Approximately(transform.eulerAngles.z, Mathf.Repeat(aimAngle, 360f)))
            return;

        transform.SetPositionAndRotation(_followPoint.position, Quaternion.Euler(0f, 0f, aimAngle));
    }

    /// <summary>
    /// Called when the player starts holding the attack button: shows the Charge phase
    /// effect at the attack point and keeps it there until <see cref="Release"/> or
    /// <see cref="CancelCharge"/> is called. No damage is dealt in this state.
    /// </summary>
    public void BeginCharge(Transform firePointTransform, bool firedAtBackground, GameObject Instigator, StatManager instigatorStat)
    {
        _instigatorCollider = Instigator.GetComponent<Collider2D>();
        this.instigatorStat = instigatorStat;

        if (_collider != null && _instigatorCollider != null)
            Physics2D.IgnoreCollision(_collider, _instigatorCollider, true);

        // the collider isn't used for damage (AoE overlap queries do that), so keep it off while
        // the effect follows the cursor to avoid re-evaluating trigger overlaps every frame
        if (_collider != null) _collider.enabled = false;

        _followPoint = firePointTransform;
        _isBackground = firedAtBackground;
        instigator = Instigator;
        gameObject.layer = _isBackground ? bgLayer : fgLayer;
        _spriteRenderer.sortingOrder = _isBackground ? -1 : 1;
        ApplyPoseFromFollowPoint();

        _isFired = true;
        _isCharging = true;
        CurrentPhase = EChargedProjectilePhase.Charge;
        _animator.SetTrigger(ChargeHash);
    }

    /// <summary>
    /// Called when the player releases the button after holding long enough: ends the
    /// Charge phase and runs Execute -> Dissipate automatically.
    /// </summary>
    /// <param name="chargeRatio">how fully the attack was charged, 0.0 (min) - 1.0 (full)</param>
    public void Release(float damage, float chargeRatio)
    {
        if (!_isCharging) return;

        _isCharging = false;
        dealtDamage = damage;
        ApplyPoseFromFollowPoint();
        if (_collider != null) _collider.enabled = true;

        if (_phaseRoutine != null) StopCoroutine(_phaseRoutine);
        _phaseRoutine = StartCoroutine(PhaseRoutine(_followPoint.up));
    }

    /// <summary>
    /// Called when the player releases the button too early: drops the charge effect
    /// without dealing any damage.
    /// </summary>
    public void CancelCharge()
    {
        if (!_isCharging) return;
        _isCharging = false;
        ReturnToPool();
    }

    private IEnumerator PhaseRoutine(Vector2 fireDirection)
    {
        // ---- Execute: moves (Projectile mode only), then periodically bursts AoE damage ----
        CurrentPhase = EChargedProjectilePhase.Execute;
        _animator.SetTrigger(ExecuteHash);
        FMODUnity.RuntimeManager.PlayOneShot(fmodEventName);

        float burstDuration = executePhaseDuration;

        if (deliveryMode == EChargedDeliveryMode.Projectile)
        {
            float flightTime = Mathf.Min(flightDuration, executePhaseDuration);
            _projRB.linearVelocity = fireDirection * speed;

            if (damageDuringFlight)
            {
                // check every physics step so nothing is skipped between ticks; each target is hit once per flight
                _flightHits.Clear();
                float flown = 0f;
                while (flown < flightTime)
                {
                    DealBurstDamage(_flightHits);
                    yield return new WaitForFixedUpdate();
                    flown += Time.fixedDeltaTime;
                }
            }
            else
            {
                yield return new WaitForSeconds(flightTime);
            }

            _projRB.linearVelocity = Vector2.zero;

            burstDuration = executePhaseDuration - flightTime;
        }

        yield return StartCoroutine(BurstRoutine(burstDuration));

        // ---- Dissipate: stop and play the dissipate animation before returning to pool ----
        CurrentPhase = EChargedProjectilePhase.Dissipate;
        _isRotating = false;
        _projRB.linearVelocity = Vector2.zero;
        _animator.SetTrigger(DissipateHash);
        yield return new WaitForSeconds(dissipatePhaseDuration);

        ReturnToPool();
    }

    /// <summary>
    /// Repeatedly deals AoE damage every damageTickInterval for the given duration.
    /// In Stationary mode, also spins the object cosmetically while it runs.
    /// </summary>
    private IEnumerator BurstRoutine(float duration)
    {
        if (deliveryMode == EChargedDeliveryMode.Stationary)
            _isRotating = true;

        // always burst at least once, even if flight used up the whole Execute phase (duration <= 0)
        float elapsed = 0f;
        do
        {
            DealBurstDamage();
            _animator.SetTrigger(BurstHash);

            float wait = Mathf.Min(damageTickInterval, duration - elapsed);
            if (wait > 0f) yield return new WaitForSeconds(wait);
            elapsed += Mathf.Max(wait, 0f);
        }
        while (elapsed < duration);

        _isRotating = false;
    }

    // alreadyHit: when given, targets already in the set are skipped and new targets are added (one hit per target)
    private void DealBurstDamage(HashSet<StatManager> alreadyHit = null)
    {
        string instigatorLayerName = LayerMask.LayerToName(instigator.layer);
        // capsule size.x is the total length (the two end-cap centers are damageHalfHeight apart,
        // plus a damageRadius cap on each end); size.y is the diameter of the rounded caps
        Collider2D[] hits = useCapsuleAoE
            ? Physics2D.OverlapCapsuleAll(transform.position, new Vector2(damageHalfHeight * 2f + damageRadius * 2f, damageRadius * 2f), CapsuleDirection2D.Vertical, 0f)
            : Physics2D.OverlapCircleAll(transform.position, damageRadius);

        foreach (var hit in hits)
        {
            // Physics2D.Overlap* ignores Physics2D.IgnoreCollision, so skip the caster (and any of its
            // colliders, not just the first one) by object instead
            if (hit == _instigatorCollider) continue;
            if (hit.gameObject == instigator || hit.transform.IsChildOf(instigator.transform)) continue;

            // overlap queries also ignore the layer collision matrix, so only hit the same foreground/background side
            if (!LayerManager.IsSameSide(gameObject, hit.gameObject)) continue;

            // prevent team kill
            string targetLayerName = LayerMask.LayerToName(hit.gameObject.layer);
            if (instigatorLayerName.Contains("Enemy") && targetLayerName.Contains("Enemy")) continue;

            var stats = hit.GetComponent<StatManager>();
            if (stats == null) continue;
            if (alreadyHit != null && !alreadyHit.Add(stats)) continue;

            stats.TakeDamageHelper(instigator, dealtDamage, elementType);
        }
    }

    /// <summary>
    /// Helper method that returns this gameobject back to the pool
    /// </summary>
    private void ReturnToPool()
    {
        _isFired = false;
        _isRotating = false;
        _isCharging = false;
        _followPoint = null;
        _phaseRoutine = null;

        if (_instigatorCollider != null)
        {
            Physics2D.IgnoreCollision(_collider, _instigatorCollider, false);
            _instigatorCollider = null;
        }
        instigator = null;

        PoolObjectManager.Instance.Return(spawnType, gameObject);
        _animator.SetBool(IsResetHash, true);
    }

    public void ResetState()
    {
        if (!_isFired) return;

        StopAllCoroutines();
        _phaseRoutine = null;
        _isRotating = false;
        _projRB.linearVelocity = Vector2.zero;

        ReturnToPool();
        gameObject.SetActive(false);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;

        if (useCapsuleAoE)
            DrawWireCapsule2D(transform.position, damageRadius, damageHalfHeight);
        else
            Gizmos.DrawWireSphere(transform.position, damageRadius);
    }

    // Draws a horizontal capsule matching the shape passed to Physics2D.OverlapCapsuleAll:
    // two end-cap circles of the given radius, their centers damageHalfHeight apart, joined by lines.
    private static void DrawWireCapsule2D(Vector3 center, float capRadius, float halfHeight)
    {
        Vector3 up = center + new Vector3( 0f, halfHeight,0f);
        Vector3 down = center - new Vector3(0f, halfHeight, 0f);

        Gizmos.DrawWireSphere(up, capRadius);
        Gizmos.DrawWireSphere(down, capRadius);
        Gizmos.DrawLine(down + Vector3.right * capRadius, up + Vector3.right * capRadius);
        Gizmos.DrawLine(down + Vector3.left * capRadius, up + Vector3.left * capRadius);
    }
}
