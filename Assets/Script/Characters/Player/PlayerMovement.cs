using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Processes the movement and the physics of the player character
/// given the vector/axis values from the player controller.
/// </summary>
[RequireComponent(typeof(PlayerStatManager))]
[RequireComponent(typeof(PlayerAnimController))]
public class PlayerMovement : BaseCharacterMovement
{

    // These values are exposed states for others to read:
    public event Action OnFlyStopped; //

    [Header("Movement values")]
    [SerializeField] private float flyForce;
    [SerializeField] private LayerMask bgPlayerLayer;
    [SerializeField] private LayerMask fgPlayerLayer;

    // stamina related component ref here:
    private PlayerStatManager _statManager;

    // player's animation controller:
    private PlayerAnimController _animController;

    // player's sprite renderer:
    [SerializeField] private SpriteRenderer _childSpriteRender;
    
    [SerializeField] private float blinkCooldownTime = 3.0f;
    [SerializeField] private float dashInitialSpeed = 12f;
    [SerializeField] private float dashDeceleration = 30f;

    private float dashVelocity;
    [SerializeField] private float dashCooldownTime = 3.0f;
    private bool canBlink = true;
    private bool canDash = true;
    public event Action<float> OnBlinkCooldown;
    public event Action<float> OnDashCooldown;
    private IBlinkStrategy _blinkStrat;

    WaitForFixedUpdate CooldownTimerHandle = new WaitForFixedUpdate();

    protected override void Awake()
    {
        // makes sure that we auto-get the reference for the rigidbody at runtime:
        _rb = GetComponent<Rigidbody2D>();

        // makes sure that we get the reference for the stat manager at runtime:
        _statManager = GetComponent<PlayerStatManager>();

        // makes sure that we get the reference for the player anim controller at runtime:
        _animController = GetComponent<PlayerAnimController>();

        _spriteRender = GetComponent<SpriteRenderer>();

        // ignoring the background platform in the beginning
        int layerIndex = (int)Mathf.Log(_isBackground ? bgPlayerLayer : fgPlayerLayer, 2);
        gameObject.layer = layerIndex;
        _blinkStrat = new NormalBlinkStrategy();

        originalScale = transform.localScale;
        heightDistance = 1.5f;
        myLayer = "Player";
        
        remainStunTime = new WaitForSecondsTracked(0f);
    }

    public void ApplyAllGameData(bool isBackground, Vector3 savedPosition, Quaternion savedRotation, Vector3 savedScale)
    {

        gameObject.transform.position = savedPosition;
        gameObject.transform.rotation = savedRotation;
        
        _isBackground = isBackground;
        int layerIndex = (int)Mathf.Log(_isBackground ? bgPlayerLayer : fgPlayerLayer, 2);
        gameObject.layer = layerIndex;
        ChangeOrderInLayer();
    }

    private void OnEnable()
    {
        _statManager.OnStaminaOver += StopFlying;
    }

    private void OnDisable()
    {
        _statManager.OnStaminaOver -= StopFlying;
    }

    // Physics is based on time (in seconds), thus we should use FixedUpdate
    // which is not called per-tick.
    private void FixedUpdate()
    {
        // fixing horizontal drift:
        if (MoveDir > -0.3f && MoveDir < 0.3f)
            MoveDir = 0f;

        dashVelocity  = Mathf.MoveTowards(
        dashVelocity,
        0f,
        dashDeceleration * Time.fixedDeltaTime
    );

        // moving the rigidbody:
        // the y-axis remains constant here.
        _rb.linearVelocity = new Vector2(
        MoveDir * speed + dashVelocity,
        _rb.linearVelocity.y
    );
        // if (_statusEffects != null && !_statusEffects.CanMove)
        //     MoveDir = 0f;

        // _rb.linearVelocity = new Vector2(MoveDir * GetModifiedMoveSpeed(), _rb.linearVelocity.y);
        
        // if MoveDir != 0, it means that the player is moving in either direction:
        _animController.SetToWalk(_rb.linearVelocity.x != 0f);
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="newStrat"></param>
    public void SetBlinkStrat(IBlinkStrategy newStrat)
    {
        _blinkStrat = newStrat;
    }

    /// <summary>
    /// Sets the player's move direction. Also flips the character via anim controller
    /// -1 = left
    /// 0 = idle
    /// 1 = right
    /// </summary>
    /// <param name="direction">the direction value in float</param>
    public override void SetMoveDirection(float direction)
    {
        base.SetMoveDirection(direction);
        _animController.FlipCharacter(direction);
        _rb.linearVelocity = new Vector2(MoveDir * speed, _rb.linearVelocity.y);
    }

    /// <summary>
    /// Adds force to the character to have it jump.
    /// Only works if the character is currently grounded.
    /// </summary>
    public override void Jump()
    {
        //if (_statusEffects != null && !_statusEffects.CanMove) return;
        if (IsGrounded)
        {
            _rb.AddForce(Vector2.up * curJumpHeight, ForceMode2D.Impulse);
            FMODUnity.RuntimeManager.PlayOneShot("event:/SFX/Jump");
        }
        // BONUS logic here if needed:
    }

    /// <summary>
    /// Prepares the character before flying. 
    /// - If the character is already flying OR the stamina is below 0, then early return
    /// - Modifies the gravity for flying that looks more floaty 
    /// - Sets the anim state to start flying
    /// </summary>
    public void StartFlying()
    {
        //if (_statusEffects != null && !_statusEffects.CanMove) return;
        // if this function is called when the character is NOT set to fly,
        // then return.
        if (!PlayerController.Instance.IsFlying ||
        _statManager.CurrStamina <= 0) return;

        // flying physics logic here
        _rb.gravityScale = 0.5f; // reducing the gravity by a quarter for more floaty feel 

        // add the start flying animation state change here:
        _animController.SetToStartFlying();
    }

    /// <summary>
    /// Stops the character from flying.
    /// - Resets the gravity back to 1f
    /// - Invokes OnFlyStopped event
    /// - Changes the anim state to Stop Flying
    /// </summary>
    public void StopFlying()
    {
        _rb.gravityScale = 1f;

        // add the stop flying animation state change here:
        OnFlyStopped?.Invoke();
        _animController.SetToStopFlying();
    }

    /// <summary>
    /// Applies flight force to the character's rigidbody per tick.
    /// - Also uses 10% of stamina per tick.
    /// </summary>
    public void FlyTick()
    {
        //if (_statusEffects != null && !_statusEffects.CanMove) return;
        if (_statManager.CurrStamina <= 0f)
        {
            StopFlying();
            return;
        }
        _rb.AddForce(Vector2.up * flyForce, ForceMode2D.Force);
        _statManager.UseStamina(0.01f);
    }

    /// <summary>
    /// Instantly relocates the player to a fixed position within the same scene
    /// (e.g. handoff into the crafting QTE area) - a plain transform move, not the
    /// physics-based Blink ability.
    /// </summary>
    public void TeleportTo(Vector3 position)
    {
        if (_moveCoroutine != null)
        {
            StopCoroutine(_moveCoroutine);
            _moveCoroutine = null;
        }

        transform.position = position;
    }

    private Coroutine _moveCoroutine;

    /// <summary>
    /// Smoothly moves the player to a fixed position over time (e.g. a scripted cutscene
    /// beat) - a plain transform lerp, not physics-based. Cancels any move already in progress.
    /// </summary>
    public void MoveTo(Vector3 target, float duration)
    {
        if (_moveCoroutine != null)
            StopCoroutine(_moveCoroutine);

        _moveCoroutine = StartCoroutine(MoveToRoutine(target, duration));
    }

    private IEnumerator MoveToRoutine(Vector3 target, float duration)
    {
        Vector3 start = transform.position;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            transform.position = Vector3.Lerp(start, target, elapsed / duration);
            yield return null;
        }

        transform.position = target;
        _moveCoroutine = null;
    }

    /// <summary>
    /// Checks if the player can 'blink' to another platform
    /// and performs the action if so.
    /// </summary>
    public void BlinkToOtherPlatform()
    {
        //if (_statusEffects != null && !_statusEffects.CanCast) return;
        /*
        'Blinking' is basically the term for teleporting between the foreground and background platforms.
        We may need to have our own calculation system for determining where on the platform Chloe should
        teleport to. 
        */

        // If blink is unlocked
        if(!GameManager.Instance.IsSpellUnlocked(Types.EAbilityType.Blink)) return;

        
        if(!canBlink) return;

        canBlink = false;


        bool enableBlink = true;
        Vector2 teleportLocation;
        
        // 3. reposition the player character:
        (enableBlink, teleportLocation) = _blinkStrat.ProcessTeleport(1.5f * 3f, _isBackground, 
            _animController.IsFacingRight, transform); //new Vector2(hitresult.point.x, hitresult.point.y + 1.0f);

        if(enableBlink == false)
        {
            Debug.Log("failed to teleport");
            StartCoroutine(BlinkCooltimeChk(blinkCooldownTime));
            return;
        }
        
        _rb.position = teleportLocation;

        _animController.SetToIsBlinkingStartTrig();
        
        FMODUnity.RuntimeManager.PlayOneShot("event:/SFX/Blink");

        // 1. flip the _isBackground value before we reposition the character:
        _isBackground = !_isBackground;
        
        // 2. ignoring the colliders of the source ground
        // and enabling the colliders for the destination ground:
        int layerIndex = (int)Mathf.Log(_isBackground ? bgPlayerLayer : fgPlayerLayer, 2);
        gameObject.layer = layerIndex;

        // 4. changing the order in layer:
        ChangeOrderInLayer();

        
        StartCoroutine(BlinkCooltimeChk(blinkCooldownTime));
    }

    public override void ForceToBeOnForeground()
    {
        base.ForceToBeOnForeground();
        int layerIndex = (int)Mathf.Log(_isBackground ? bgPlayerLayer : fgPlayerLayer, 2);
        gameObject.layer = layerIndex;
        ChangeOrderInLayer();
    }

    public int GetCurrentLayer()
    {
        return IsBackground ? _bgLayerIndex : _fgLayerIndex;
    }

    public void OnDash()
    {
        if (!canDash) return;
        if(!GameManager.Instance.IsSpellUnlocked(Types.EAbilityType.Dash)) return;

        canDash = false;

        float direction = MoveDir != 0
            ? Mathf.Sign(MoveDir)
            : (_animController.IsFacingRight ? 1f : -1f);

        dashVelocity = direction * dashInitialSpeed;

        StartCoroutine(DashCooltimeChk(dashCooldownTime));
    }

    #region Cooltime
    IEnumerator BlinkCooltimeChk(float cool)
    {
        Debug.Log("Cooltime start");
        UIManager.Instance.Get<UIPlayerHUD>().SlotCooldown(cool, Types.EAbilityType.Blink);

        while (cool > 1.0f)
        {
            cool -= Time.deltaTime;
            OnBlinkCooldown?.Invoke(cool);
            yield return CooldownTimerHandle;
        }

        canBlink = true;
    }

    IEnumerator DashCooltimeChk(float cool)
    {
        UIManager.Instance.Get<UIPlayerHUD>().SlotCooldown(cool, Types.EAbilityType.Dash);

        while(cool > 1.0f)
        {
            cool -= Time.deltaTime;
            OnDashCooldown?.Invoke(cool);
            yield return CooldownTimerHandle;
        }
        
        canDash = true;
    }
    #endregion

    public override void ResetState()
    {
        _animController.ResetState();
        _isBackground = false;
        int layerIndex = (int)Mathf.Log(_isBackground ? bgPlayerLayer : fgPlayerLayer, 2);
        gameObject.layer = layerIndex;
        ChangeOrderInLayer();
    }
}
