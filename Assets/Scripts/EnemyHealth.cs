using UnityEngine;

public class EnemyHealth : MonoBehaviour
{
    [System.Serializable]
    public class WeaponDeath
    {
        [Tooltip("Weapon slot of the killing shot: 1 = weapon 1, 2 = weapon 2, ...")]
        [Min(1)] public int weaponSlot = 1;
        [Tooltip("Sprite shown when this weapon defeats the enemy (used when Dead Animation is empty)")]
        public Sprite deadSprite;
        [Tooltip("Frames played once when this weapon defeats the enemy; it then stays on the last one")]
        public Sprite[] deadAnimation;
    }

    [Tooltip("Health points of this enemy")]
    [SerializeField, Min(1)] int maxHealth = 3;
    [Tooltip("Default sprite shown when the enemy is defeated (used when Dead Animation is empty and no Death By Weapon entry matches the weapon)")]
    [SerializeField] Sprite deadSprite;

    [Header("Animation")]
    [Tooltip("Frames played in a loop while the enemy is alive (e.g. the slices of a sprite sheet, in order). Empty = the current sprite or Animator is kept")]
    [SerializeField] Sprite[] aliveAnimation;
    [Tooltip("Default frames played once when the enemy is defeated; it then stays on the last one. Empty = Dead Sprite")]
    [SerializeField] Sprite[] deadAnimation;
    [Tooltip("Animation speed in frames per second")]
    [SerializeField, Min(0.1f)] float frameRate = 8f;

    [Header("Death By Weapon")]
    [Tooltip("A different defeat sprite or animation for each weapon. Weapons without an entry use the default Dead Sprite / Dead Animation")]
    [SerializeField] WeaponDeath[] deathByWeapon;

    [HideInInspector] public bool isDamaged;

    int health;
    SpriteRenderer spriteRenderer;
    Sprite[] frames;
    bool loopFrames;
    int frameIndex;
    float frameTimer;

    public bool IsDead { get; private set; }

    void Awake()
    {
        health = maxHealth;
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        if (HasFrames(aliveAnimation))
        {
            Animator animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.enabled = false;
            Play(aliveAnimation, true);
        }
    }

    void Update()
    {
        if (frames == null || frames.Length < 2 || spriteRenderer == null) return;

        frameTimer += Time.deltaTime;
        float frameDuration = 1f / frameRate;
        if (frameTimer < frameDuration) return;
        frameTimer -= frameDuration;

        frameIndex = (frameIndex + 1) % frames.Length;
        if (frames[frameIndex] != null) spriteRenderer.sprite = frames[frameIndex];
        if (!loopFrames && frameIndex == frames.Length - 1) frames = null;
    }

    void Play(Sprite[] animation, bool loop)
    {
        frames = animation;
        loopFrames = loop;
        frameIndex = 0;
        frameTimer = 0f;
        if (spriteRenderer != null) spriteRenderer.sprite = animation[0];
    }

    static bool HasFrames(Sprite[] animation) => animation != null && animation.Length > 0 && animation[0] != null;

    public void TakeDamage(int damage, int weaponSlot = 0)
    {
        if (IsDead) return;
        health -= damage;
        isDamaged = true;
        if (health <= 0) Die(weaponSlot);
    }

    void Die(int weaponSlot)
    {
        IsDead = true;

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.CompareTag("Enemy")) t.tag = "Untagged";

        foreach (MonoBehaviour script in GetComponentsInChildren<MonoBehaviour>())
            if (script != this) script.enabled = false;

        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.enabled = false;

        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        ShowDeath(weaponSlot);
    }

    void ShowDeath(int weaponSlot)
    {
        WeaponDeath death = deathByWeapon != null ? System.Array.Find(deathByWeapon, d => d != null && d.weaponSlot == weaponSlot) : null;

        Sprite[] animation = death != null && HasFrames(death.deadAnimation) ? death.deadAnimation : null;
        Sprite sprite = death != null ? death.deadSprite : null;
        if (animation == null && sprite == null)
        {
            animation = HasFrames(deadAnimation) ? deadAnimation : null;
            sprite = deadSprite;
        }

        if (animation != null)
        {
            Play(animation, false);
            return;
        }

        frames = null;
        if (spriteRenderer != null && sprite != null) spriteRenderer.sprite = sprite;
    }
}