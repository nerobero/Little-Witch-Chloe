using System.Collections.Generic;
using System;
using System.IO;
using UnityEngine;
using Types;
using Unity.VisualScripting;

/// <summary>
/// This is a global enum type namespace
/// </summary>
namespace Types
{
    /// <summary>
    /// Defines a type of enemy
    /// </summary>
    public enum EElementType // Have to rename EElementType
    {
        None = 0,
        Fire,
        Plant,
        Poison,
        Darkness,
        Ice,
        Light,
        Electricity,
        Water,
    }

    /// <summary>
    /// Defines a state of enemy
    /// </summary>
    public enum EMonsterState
    {
        Idle = 0,   // Idle state(do nothing)
        Patrol,     // Patrol
        Chase,      // Chase the target
        Attack,     // Attack the target
        Dead,       // Dead state
        Seen,       // Some monsters have a separate interaction with the player when 'seen'
    }

    public enum EBossState
    {
        None = 0,
        Idle,       // Normal State(Not in the boss field)
        Attack,     // Attack
        Rampage,      // HP under 50%
    }

    /// <summary>
    /// Defines a type of pool object that can be spawned
    /// and be managed by the PoolObjectManager
    /// </summary>
    public enum ESpawnType
    {
        // PC normal projectiles (excluding the charged attacks).
        // NPCs can also spawn these projectiles.
        FireBall = 0,
        WaterBall,
        ElectricBall,
        PoisonBall,
        LightBall,
        // NPC projectiles
        FireSlash,
        FirePillar,
        WaterBallNPC,
        PlantBall,
        PoisonPool,
        PoisonSplash,
        PoisonBallNPC,
        DarknessBall,
        DarknessCloud,
        IceShard,
        IceBall,
        IceGroundShards,
        ScrollItem,
        HPItem,
        StaminaItem,
        Collections,
        // PC charged attack projectiles, one per normal spell above.
        // Appended at the end (rather than next to their normal counterparts)
        // so existing serialized ESpawnType values above are not renumbered.
        ChargedFireBall,
        ChargedWaterBall,
        ChargedElectricBall,
        ChargedPoisonBall,
        ChargedLightBall,
        None, // the end and nothing
    }

    /// <summary>
    /// Lifecycle phase of a charged attack projectile (<see cref="ChargedProjectileBase"/>).
    /// </summary>
    public enum EChargedProjectilePhase
    {
        Charge = 0,
        Execute,
        Dissipate,
    }

    /// <summary>
    /// How a charged attack behaves during its Execute phase.
    /// </summary>
    public enum EChargedDeliveryMode
    {
        // travels for a flight duration, then settles in place and periodically
        // bursts AoE damage around itself (e.g. a bomb that flies in, then keeps exploding)
        Projectile = 0,
        // never moves from the cast point (though it may spin in place cosmetically)
        // and periodically bursts AoE damage around itself for the whole execute duration
        Stationary,
    }

    /// <summary>
    /// Defines a type of buff or debuff effect that can be granted
    /// and be managed by the stat
    /// </summary>
    public enum EStatusEffectType
    {
        None = 0,
        // Buff
        AttackUp,
        DefenseUp,
        MoveSpeedUp,
        AttackSpeedUp,
        Shield,
        AntiPoisonFog,

        // Debuff
        AttackDown,
        DefenseDown,
        Slow,
        AttackSpeedDown,
        Poison,
        //Bleeding,

        // Crowd Control
        Stun,
        Freeze,
        Root,
        Silence,
        Knockback,
        Fear,
        Blind,

    }

    public enum EStackRule
    {
        RefreshDuration, // if the same effect, refresh the duration
        Stack,           // add the stacks
        Replace,         // remove the older one, and apply the new one
        Ignore           // ignore the newer one
    }

    /// <summary>
    /// Defines a category of buff / debuff / Crowd Control effect that can be granted
    /// </summary>
    public enum EStatusEffectCategory
    {
        Buff,
        Debuff,
        CrowdControl,
    }

    [Flags]
    public enum ECrowdControlType
    {
        None            = 0,
        Rooted          = 1 << 0,
        Stunned         = 1 << 1,
        Silenced        = 1 << 2,
        Blinded         = 1 << 3,
        Knockedback     = 1 << 4,
    }

    /// <summary>
    /// Defines an spell that can be granted by scroll
    /// </summary>
    public enum EAbilityType
    {
        None = 0,
        Flying,
        Blink,
        Dash,
        
    }


    public enum ELevelType
    {
        Intro = 0, // used for Title Scene (no practical use)
        MainGame, // used for MainScene (no practical use)
        Overworld, // Overworld, not playable level
        BogLevel, // 1st playable level: plant, poison, darkness, water
        FireCaveLevel, // 2nd playable level: fire, poison, darkness
        WinterMountainLevel, // 3rd playable level: ice, water, darkness 


        // Last for level amount
        Count,
    }

    /// <summary>
    /// Defines types of collectables that needs management by Game Manager
    /// </summary>
    public enum ECollectable
    {
        FrogCollectible = 0,
        // ========== Herb types for commissions ===========
        CommDigestHerb,
        CommColdHerb,
        CommFeverHerb,
        // ===========  Moss Patches for Bog Level ===========
        AntiFogMossPatch,
        // ===========  Love Potion Ingredients (placeholder names) ===========
        FruitA,
        FruitB,
        JorFlower, // can be only collected from Jormungandr
        FireCore, // arbitrary for 2nd level
        Winterberry, // arbitrary for 3rd level
    }

    /// <summary>
    /// Facial expression shown on a dialogue speaker's portrait.
    /// <see cref="Unspecified"/> means "hold whatever expression the speaker's
    /// previous line set" (Neutral if they have not spoken yet).
    /// </summary>
    public enum EEmotion
    {
        Unspecified = 0,
        Neutral,
        Happy,
        Sad,
        Angry,
        Surprised,
        Scared,
    }
}

/// <summary>
/// This is a global struct or class data namespace
/// </summary>
namespace Data
{
    // Save data : unlocked spell, inventory?
    [System.Serializable]
    public class SavePlayerData
    {
        // ============= LEVEL PLACEMENT related data ==================
        public ELevelType currentLevel; // the level the player was last playing in
        public List<Types.ELevelType> unlockedLevels;

        // Breaking the Transform into two parts; Transform is NOT Json-serializable:
        public Vector3 savedPosition;
        public Quaternion savedRotation;
        public Vector3 savedScale;
        public bool isInBackground; // added this field to determine whether to be placed in fg or bg

        // ============== PLAYER related data ==================
        public List<Types.EAbilityType> unlockedAbility; // Blink, Flying
        public List<Types.ESpawnType> spellList; // unlocked Projectile spells
        public List<SavedObjectiveData> objectives;
        public List<SavedObjectiveData> inventoryItems; // herb/ingredient slot contents shown in the InventoryHUD
        public List<string> defeatedBosses;
        public float currentHP;
        public float currentMaxHP;
        public float currentStamina;

        // ============== LOVE POTION PROGRESS (current level) ==================
        public List<SavedObjectiveData> loveIngredientObjectives;
        public float loveBenchmarkProgress;
        public float loveDamagePenalty;
        public bool lovePotionMade;
        public float loveProgressValue; // cached aggregate progress-bar value

        // ============== LOGISTICS =======================
        public DateTime currentTime;
    }

    [System.Serializable]
    public class SavedObjectiveData
    {
        public Types.ECollectable collectableType;
        public int collectedCount = 0;

        public SavedObjectiveData() {}

        public SavedObjectiveData(Types.ECollectable type, int amount)
        {
            collectableType = type;
            collectedCount = amount;
        }
    }
    public class ObjectiveData
    {
        public Types.ECollectable collectableType;
        public int targetCollectCount = 0;

        public ObjectiveData() {}

        public ObjectiveData(Types.ECollectable type, int amount)
        {
            collectableType = type;
            targetCollectCount = amount;
        }
    }

    [System.Serializable]
    public class CollectableData : IBinaryRecord
    {
        public ELevelType levelType;
        public ECollectable collectableType;
        public int collectedCount = 0;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write((uint)levelType);
            writer.Write((uint)collectableType);
            writer.Write(collectedCount);
        }

        public static CollectableData Deserialize(BinaryReader reader) => new CollectableData
        {
            levelType       = (ELevelType)reader.ReadUInt32(),
            collectableType = (ECollectable)reader.ReadUInt32(),
            collectedCount  = reader.ReadInt32(),
        };
    }

    /// <summary>
    /// One (level, ingredient type, required amount) row for the love potion
    /// ingredient objectives. Same shape as <see cref="CollectableData"/>, kept as its
    /// own record type so it can be registered as a separate <see cref="DataTableRegistry"/>
    /// table — each level only needs rows for the ingredient types it actually uses.
    /// </summary>
    [System.Serializable]
    public class LovePotionIngredientData : IBinaryRecord
    {
        public ELevelType levelType;
        public ECollectable collectableType;
        public int requiredCount = 0;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write((uint)levelType);
            writer.Write((uint)collectableType);
            writer.Write(requiredCount);
        }

        public static LovePotionIngredientData Deserialize(BinaryReader reader) => new LovePotionIngredientData
        {
            levelType       = (ELevelType)reader.ReadUInt32(),
            collectableType = (ECollectable)reader.ReadUInt32(),
            requiredCount   = reader.ReadInt32(),
        };
    }

    /// <summary>
    /// One line of dialogue. Rows are looked up by <see cref="currentridx"/>,
    /// so IDs only need to be unique - they can be grouped per conversation with
    /// gaps between blocks, and rows do not need to be sorted or contiguous.
    /// </summary>
    public struct DialogueRow : IBinaryRecord
    {
        /// <summary>Unique ID of this line. Used as the lookup key.</summary>
        public uint currentridx;
        /// <summary>Display name of the speaker; also the key into the speaker-to-sprite registry.</summary>
        public string speakerName;
        /// <summary>Expression for the speaker's portrait on this line. <see cref="Types.EEmotion.Unspecified"/> keeps the previous one.</summary>
        public Types.EEmotion emotion;
        public string dialogueText;
        /// <summary>ID (<see cref="currentridx"/>) of the line that follows this one. Ignored when <see cref="hasDialogueEnded"/> is true.</summary>
        public uint nextridx;
        /// <summary>True on the final line of a chain.</summary>
        public bool hasDialogueEnded;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(currentridx);
            writer.Write(speakerName);
            writer.Write((uint)emotion);
            writer.Write(dialogueText);
            writer.Write(nextridx);
            writer.Write(hasDialogueEnded);
        }

        public static DialogueRow Deserialize(BinaryReader reader) => new DialogueRow
        {
            currentridx      = reader.ReadUInt32(),
            speakerName      = reader.ReadString(),
            emotion          = (Types.EEmotion)reader.ReadUInt32(),
            dialogueText     = reader.ReadString(),
            nextridx         = reader.ReadUInt32(),
            hasDialogueEnded = reader.ReadBoolean(),
        };
    }

    /// <summary>
    /// System/UI text (e.g. message box content) keyed by a string ID.
    /// </summary>
    public struct SystemTextRow : IKeyedBinaryRecord
    {
        public string key;
        public string text;
        public string spriteKey; // Resources path to an optional accompanying sprite; empty if none

        public string Key => key;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(key);
            writer.Write(text);
            writer.Write(spriteKey ?? "");
        }

        public static SystemTextRow Deserialize(BinaryReader reader) => new SystemTextRow
        {
            key       = reader.ReadString(),
            text      = reader.ReadString(),
            spriteKey = reader.ReadString(),
        };
    }

    // Setting data : Master volume, graphics, input key?
    [System.Serializable]
    public class SettingData
    {
        // sound setting
        // master volume
        public float masterVolume;
        // bgm volume
        public float bgmVolume;
        // effect volume
        public float sfxVolume;
        // public int resolutionWidth;
        // public int resolutionHeight;
        // public bool isFullScreen;

        // Language setting
        public SystemLanguage language;
    }

    public struct BuffData
    {
        public StatManager owner;
        public float lifeTime;
        public Action onEnd;

        public BuffData(StatManager owner, float lifeTime, Action onEnd)
        {
            this.owner = owner;
            this.lifeTime = lifeTime;
            this.onEnd = onEnd;
        }
    }
}
    