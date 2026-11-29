using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using Types;
using System.Runtime.InteropServices;
using System.Linq;

/// <summary>
/// Processes the player's attack logic here
/// including spell switching, firing normal projectiles,
/// and firing charged attacks.
/// </summary>
public class PlayerAttack : MonoBehaviour
{

    [Header("Chloe's attack stats")]
    [SerializeField] private float chargeAttackCDtime = 0f;
    [SerializeField] private float changeSpellCDtime = 0f;
    // how long the button must be held before the charge effect appears (keeps quick taps clean)
    [SerializeField] private float chargeVisualDelay = 0.15f;
    private ChargedProjectileBase _chargingProjectile;
    private Coroutine _chargeVisualRoutine;
    private bool _canFireCharged = true;
    public bool CanFireCharged => _canFireCharged;
    // fired every tick while the charged attack is cooling down; remaining seconds
    public event Action<float> OnChargedAttackCooldown;
    // duration of inactivity before disabling the shoot-point
    [SerializeField] private float attackIdleTime = 1.5f;

    [SerializeField] private float baseDamage = 10f;
    [SerializeField] private float baseAttackSpeed = 1f;

    public float DamageMultiplier { get; private set; } = 1f;
    public float AttackSpeedMultiplier { get; private set; } = 1f;

    public float FinalDamage => baseDamage * DamageMultiplier;
    public float FinalAttackSpeed => baseAttackSpeed * AttackSpeedMultiplier;

    public void AddDamageMultiplier(float amount) => DamageMultiplier += amount;
    public void ReduceDamageMultiplier(float amount) => DamageMultiplier -= amount;
    
    public void AddAttackSpeedMultiplier(float amount) => AttackSpeedMultiplier += amount;
    public void ReduceAttackSpeedMultiplier(float amount) => AttackSpeedMultiplier -= amount;

    private PlayerAnimController _animController;
    private StatManager _stat;

    private float _ATKTimeSnapshot = -1f;
    private float _chargedATKTimeSnapshot = -1f;

    [SerializeField] private Dictionary<ESpawnType, bool> _spellList = new Dictionary<ESpawnType, bool>()
    {
        {ESpawnType.FireBall, true}, {ESpawnType.WaterBall, true},
        {ESpawnType.ElectricBall, false}, {ESpawnType.PoisonBall, false}, {ESpawnType.LightBall, false}
    };

    private ESpawnType _currentSpell = ESpawnType.FireBall;

    [Header("Chloe's shoot point")]
    [SerializeField] private SpriteRenderer _firePointObject;
    [SerializeField] private Transform _firePoint; // static child gameobject that represents the shoot point
    [SerializeField] private float _orbitRadius; // the radius of which the shoot point will rotate around Chloe
    private Vector2 _aimDirection = Vector2.up; // for storing the current aim direction
    private float _aimAngleDeg = 0f;
    private bool _isCrossPlatform = false;

    public bool isBackground;
    
    public Vector2 AimDirection => _aimDirection;

    private void Awake()
    {
        // at first, the fire point object is invisible until the player starts attacking:
        _firePointObject.enabled = false;

        _animController = GetComponent<PlayerAnimController>();
        _stat = GetComponent<StatManager>();
    }

    public void Initialize()
    {
        foreach(var (spell, active) in _spellList)
        {
            Debug.Log(spell + "is " + active);
            if(active)
            {
                UIManager.Instance.Get<UIPlayerHUD>().UpdateProjectileList(spell);
            }
        }

        UIManager.Instance.Get<UIPlayerHUD>().ProjectileSelected((int)_currentSpell);   
    }

    /// <summary>
    /// Rotates and re-positions the shoot-point based on the position of the mouse cursor.
    /// 1. normalizes the direction vector and set the _aimDirection as that value
    /// 2. change the position of the shoot point
    /// 3. rotate the shoot point so that its up direction faces the cursor
    /// </summary>
    /// <param name="dir">the incoming direction</param>
    public void SetAimDirection(Vector2 dir)
    {
        // normalizing the direction vector before multiplying the orbit radius
        Vector2 normalizedDir = Vector2.Normalize(dir);
        _aimDirection = normalizedDir;

        // calculating the aim angle by getting the arctangent and converting the value to degrees
        // (the 2D vector is relative to the positive X axis)
        _aimAngleDeg = Mathf.Atan2(_aimDirection.y, _aimDirection.x) * Mathf.Rad2Deg;

        // setting the shoot point's position based on Chloe's world position:
        _firePoint.position = (Vector2)transform.position + _aimDirection * _orbitRadius;

        // rotating the shoot point so that its up direction faces the cursor
        _firePoint.rotation = Quaternion.Euler(0, 0, _aimAngleDeg - 90f);
    }

    /// <summary>
    /// Helper function that sets the visibility of the shoot point object
    /// </summary>
    /// <param name="shouldEnable">whether to enable/disable the shoot point</param>
    /// <returns>true if enabled, false if disabled</returns>
    private bool SetEnabledShootPoint(bool shouldEnable)
    {
        if (_firePointObject == null) return false;
        _firePointObject.enabled = shouldEnable;
        return _firePointObject.enabled;
    }

    public void EnableCrossPlatformAttack(bool isEnabled)
    {
        _isCrossPlatform = isEnabled;
    } 

    /// <summary>
    /// Shoots normal damage projectiles. 
    /// </summary>
    public void FireNormal()
    {
        if (SetEnabledShootPoint(true))
        {
            var projectile = PoolObjectManager.Instance.Get(_currentSpell).GetComponent<ProjectileBase>();
            if (projectile == null) return;

            // taking the time snapshot for checking for inactivity:
            _ATKTimeSnapshot = Time.time;
            // _animController?.SetToIsAttacking(true);
            _animController.SetToIsAttacking();
            bool isProjectileBG = isBackground ^ _isCrossPlatform;
            projectile.OnFired(_firePoint, _aimAngleDeg, FinalDamage, isProjectileBG, gameObject, _stat);
        }

    }

    /// <summary>
    /// Maps a normal castable spell to its charged-attack counterpart.
    /// </summary>
    private static ESpawnType GetChargedSpawnType(ESpawnType normalType)
    {
        switch (normalType)
        {
            case ESpawnType.FireBall: return ESpawnType.ChargedFireBall;
            case ESpawnType.WaterBall: return ESpawnType.ChargedWaterBall;
            case ESpawnType.ElectricBall: return ESpawnType.ChargedElectricBall;
            case ESpawnType.PoisonBall: return ESpawnType.ChargedPoisonBall;
            case ESpawnType.LightBall: return ESpawnType.ChargedLightBall;
            default: return ESpawnType.None;
        }
    }

    /// <summary>
    /// Fires the charged attack for the currently selected spell type, then
    /// starts the charged-attack cooldown. Only the charged attack is gated by
    /// this cooldown - the normal attack remains usable while it is on cooldown.
    /// </summary>
    /// <param name="chargeRatio">how fully the attack was charged, 0.0 (min) - 1.0 (full)</param>
    public void FireCharged(float chargeRatio)
    {
        if (_chargingProjectile == null) return;

        _ATKTimeSnapshot = Time.time;
        _chargedATKTimeSnapshot = Time.time;
        _animController.SetToIsAttacking();

        var projectile = _chargingProjectile;
        _chargingProjectile = null;
        projectile.Release(FinalDamage, chargeRatio);

        StartCoroutine(ChargedAttackCooldownRoutine(chargeAttackCDtime));
    }

    /// <summary>
    /// Called when the attack button goes down. After a short delay (so quick taps
    /// don't flash the effect), spawns the charged projectile in its Charge phase at
    /// the attack point. It stays there until FireCharged or CancelCharge is called.
    /// </summary>
    public void BeginCharge()
    {
        CancelCharge();
        if (!_canFireCharged) return;
        if (GetChargedSpawnType(_currentSpell) == ESpawnType.None) return;

        _chargeVisualRoutine = StartCoroutine(BeginChargeAfterDelay());
    }

    private IEnumerator BeginChargeAfterDelay()
    {
        if (chargeVisualDelay > 0f) yield return new WaitForSeconds(chargeVisualDelay);
        _chargeVisualRoutine = null;

        if (!SetEnabledShootPoint(true)) yield break;

        var pooled = PoolObjectManager.Instance.Get(GetChargedSpawnType(_currentSpell));
        var projectile = pooled != null ? pooled.GetComponent<ChargedProjectileBase>() : null;
        if (projectile == null) yield break;

        bool isProjectileBG = isBackground ^ _isCrossPlatform;
        projectile.BeginCharge(_firePoint, isProjectileBG, gameObject, _stat);
        _chargingProjectile = projectile;
    }

    /// <summary>
    /// Drops any pending or visible charge effect without firing (early release).
    /// </summary>
    public void CancelCharge()
    {
        if (_chargeVisualRoutine != null)
        {
            StopCoroutine(_chargeVisualRoutine);
            _chargeVisualRoutine = null;
        }

        if (_chargingProjectile != null)
        {
            _chargingProjectile.CancelCharge();
            _chargingProjectile = null;
        }
    }

    private IEnumerator ChargedAttackCooldownRoutine(float cool)
    {
        _canFireCharged = false;

        while (cool > 0f)
        {
            cool -= Time.deltaTime;
            OnChargedAttackCooldown?.Invoke(Mathf.Max(cool, 0f));
            yield return null;
        }

        _canFireCharged = true;
    }

    private void Update()
    {
        //if the player hadn't attacked for some time,
        //then set the shoot point invisible:
        if (_ATKTimeSnapshot >= 0f)
        {
            float idleFor = Time.time - _ATKTimeSnapshot;
            if (idleFor >= attackIdleTime)
            {
                // _animController?.SetToIsAttacking(false);
                SetEnabledShootPoint(false);
            }

        }
    }

    #region SpellUnlocking
    /// <summary>
    /// Unlocks the given spell by setting the value to be true
    /// </summary>
    /// <param name="unlockedType">the new spell type to attempt unlocking</param>
    /// <returns>true if the spell has been properly unlocked</returns>
    public bool UnlockSpell(ESpawnType unlockedType)
    {
        if (!_spellList.ContainsKey(unlockedType)) return false;

        if(_spellList[unlockedType] == false)
        {
            UIManager.Instance.Get<UIPlayerHUD>().UpdateProjectileList(unlockedType);
        }

        _spellList[unlockedType] = true;

        foreach(var (spell, active) in _spellList)
        {
            Debug.Log($"{spell}: {active}");
        }

        return true;
    }

    public void SelectWeapon(int slot)
    {
        (ESpawnType selected, _) = UIManager.Instance.Get<UIPlayerHUD>().ProjectileSelected(slot);   
        
        SetCurrentSpell(selected);
    }

    /// <summary>
    /// Changes the current spell type to the given type.
    /// Returns boolean for any potential visual/auditory feedback.
    /// </summary>
    /// <param name="type">the spell type to attempt to change to.</param>
    /// <returns>true when the spell has been successfully changed</returns>
    public bool SetCurrentSpell(ESpawnType type)
    {
        // if you can't cast this spell, then you can't set to the current spell either.
        if (!CanCastThisSpell(type)) return false;

        // otherwise, set the given type as the current:
        _currentSpell = type;
        
        return true;
    }

    /// <summary>
    /// Checks if the given spell type can be used by the player.
    /// </summary>
    /// <param name="type">the spell type to check</param>
    /// <returns>true if 1. the spell exists in the dictionary and 2. returned value is true</returns>
    public bool CanCastThisSpell(ESpawnType type)
    {
        bool value = false;
        return _spellList.TryGetValue(type, out value) && value;
    }

    public List<ESpawnType> GetUnlockedSpell()
    {
        List<ESpawnType> unlockedSpell = new List<ESpawnType>();

        foreach(KeyValuePair<ESpawnType, bool> pair in _spellList)
        {
            if(pair.Value)
            {
                unlockedSpell.Add(pair.Key);
            }
        }

        return unlockedSpell;    
    }

    // public HashSet<ESpawnType> GetUnlockedSpellSet()
    // {
    //     HashSet<ESpawnType> unlockedSpell = new HashSet<ESpawnType>();

    //     foreach(KeyValuePair<ESpawnType, bool> pair in _spellList)
    //     {
    //         if(pair.Value)
    //         {
    //             unlockedSpell.Add(pair.Key);
    //         }
    //     }

    //     return unlockedSpell;    
    // }

    #endregion 

    public void ResetState()
    {
        foreach(var key in _spellList.Keys.ToList())
        {
            switch(key)
            {
                case ESpawnType.FireBall:
                case ESpawnType.WaterBall:
                    continue;
            }

            _spellList[key] = false;
        }

        _currentSpell = ESpawnType.FireBall;
        UIManager.Instance.Get<UIPlayerHUD>().ProjectileSelected((int)_currentSpell);   
        // _spellList = new Dictionary<ESpawnType, bool>()
        // {
        //     {ESpawnType.FireBall, true}, {ESpawnType.WaterBall, true},
        //     {ESpawnType.PoisonBall, false}, {ESpawnType.ElectricBall, false}, {ESpawnType.LightBall, false}
        // };
        GameManager.Instance.ResetState();
    }

    // #region Buff/Debuff Status Effect
    // public void AppliedEffect(EStatusEffectType type, float magnitude)
    // {
    //     switch(type)
    //     {
    //         case EStatusEffectType.AttackUp:
    //             AddDamageMultiplier(magnitude);
    //         break;
    //         case EStatusEffectType.AttackSpeedUp:
    //             AddAttackSpeedMultiplier(magnitude);
    //         break;
    //         case EStatusEffectType.AttackDown:
    //             ReduceDamageMultiplier(magnitude);
    //         break;
    //         case EStatusEffectType.AttackSpeedDown:
    //             ReduceAttackSpeedMultiplier(magnitude);
    //         break;
    //         default:
    //         return;
    //     }
    // }

    // public void RemoveEffect(EStatusEffectType type, float magnitude)
    // {
    //     switch(type)
    //     {
    //         case EStatusEffectType.AttackUp:
    //         ReduceDamageMultiplier(magnitude);
    //         break;
    //         case EStatusEffectType.AttackSpeedUp:
    //         ReduceAttackSpeedMultiplier(magnitude);
    //         break;
    //         case EStatusEffectType.AttackDown:
    //         AddDamageMultiplier(magnitude);
    //         break;
    //         case EStatusEffectType.AttackSpeedDown:
    //         AddAttackSpeedMultiplier(magnitude);
    //         break;
    //         default:
    //         return;
    //     }
    // }
    // #endregion
}