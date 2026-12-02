using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Platform : MonoBehaviour
{
    const float ExtendGap = 0.01f;
    const float CastSlice = 0.02f;

    [Tooltip("The solid collider. If empty, the BoxCollider2D without 'Is Trigger' is used")]
    [SerializeField] BoxCollider2D solidCollider;
    [Tooltip("If enabled, the platform starts solid (useful for platforms that only move, extend or get destroyed)")]
    [SerializeField] bool startSolid = false;

    [Header("Reacts To")]
    [SerializeField] bool canBeActivated = true;
    [SerializeField] bool canBeDestroyed = true;
    [Tooltip("Extend and Move can't both happen: the first one that hits the platform wins")]
    [SerializeField] bool canBeExtended = true;
    [Tooltip("Extend and Move can't both happen: the first one that hits the platform wins")]
    [SerializeField] bool canBeMoved = true;

    [Header("Activate")]
    [Tooltip("Sprite shown after the Activate effect (empty = keep the current sprite)")]
    [SerializeField] Sprite activeSprite;

    [Header("Extend (toward the platform's own left)")]
    [Tooltip("Sprite shown after the Extend effect (empty = keep the current sprite)")]
    [SerializeField] Sprite extendedSprite;
    [Tooltip("Length multiplier (2 = twice as long). The platform grows along its own length toward its left end, also when rotated; the right end stays still. It stops earlier if another platform is in the way")]
    [SerializeField, Min(1f)] float extendMultiplier = 2f;
    [Tooltip("Seconds the extension takes (0 = instant)")]
    [SerializeField, Min(0f)] float extendDuration = 0.3f;
    [Tooltip("Besides other platforms, the extension also stops at solid colliders on these layers (e.g. level ground or walls). Nothing = only other platforms")]
    [SerializeField] LayerMask extraBlockingLayers;

    [Header("Move")]
    [Tooltip("Sprite shown after the Move effect (empty = keep the current sprite)")]
    [SerializeField] Sprite movingSprite;
    [Tooltip("How far the platform travels from its starting point, e.g. X 4 = 4 units to the right, Y 3 = 3 units up")]
    [SerializeField] Vector2 moveOffset = new Vector2(3f, 0f);
    [Tooltip("Seconds to go from the start point to the end point (then it comes back)")]
    [SerializeField, Min(0.1f)] float moveDuration = 2f;

    SpriteRenderer spriteRenderer;
    bool isActive, isExtended;

    BoxCollider2D[] boxes;
    Vector2[] baseBoxSizes, baseBoxOffsets;
    Vector3 baseScale;
    Vector2 baseSpriteSize;
    readonly List<RaycastHit2D> castHits = new List<RaycastHit2D>();

    Rigidbody2D body;
    Vector2 moveOrigin, lastPosition;
    float moveTimer;

    public bool IsMoving { get; private set; }
    public Vector2 Velocity { get; private set; }

    void Awake()
    {
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        boxes = GetComponents<BoxCollider2D>();
        baseBoxSizes = System.Array.ConvertAll(boxes, box => box.size);
        baseBoxOffsets = System.Array.ConvertAll(boxes, box => box.offset);
        baseScale = transform.localScale;
        if (spriteRenderer != null) baseSpriteSize = spriteRenderer.size;

        if (solidCollider == null) solidCollider = System.Array.Find(boxes, box => !box.isTrigger);
        if (solidCollider != null && !startSolid) solidCollider.enabled = false;
        isActive = startSolid;
    }

    public void OnHit(PlatformEffect effect)
    {
        switch (effect)
        {
            case PlatformEffect.Activate:
                if (canBeActivated && !isActive && solidCollider != null)
                {
                    isActive = true;
                    solidCollider.enabled = true;
                    SetSprite(activeSprite);
                }
                break;

            case PlatformEffect.Destroy:
                if (canBeDestroyed) Destroy(gameObject);
                break;

            case PlatformEffect.ExtendHorizontal:
                if (canBeExtended && !isExtended && !IsMoving) TryExtend();
                break;

            case PlatformEffect.Move:
                if (canBeMoved && !IsMoving && !isExtended)
                {
                    SetSprite(movingSprite);
                    StartMoving();
                }
                break;
        }
    }

    void SetSprite(Sprite sprite)
    {
        if (sprite != null && spriteRenderer != null) spriteRenderer.sprite = sprite;
    }

    float WantedGrowth(float length) => length * (extendMultiplier - 1f);

    static float AxisAngle(Vector2 leftDir) => Mathf.Atan2(-leftDir.y, -leftDir.x) * Mathf.Rad2Deg;

    static Vector3 RightEdge(SpriteRenderer sr)
    {
        Bounds lb = sr.localBounds;
        return sr.transform.TransformPoint(new Vector3(lb.max.x, lb.center.y, lb.center.z));
    }

    static void Measure(SpriteRenderer sr, out Vector3 rightEdge, out Vector2 leftDir, out float length, out float thickness)
    {
        Bounds lb = sr.localBounds;
        rightEdge = RightEdge(sr);
        Vector2 span = sr.transform.TransformPoint(new Vector3(lb.min.x, lb.center.y, lb.center.z)) - rightEdge;
        length = span.magnitude;
        leftDir = length > 0f ? span / length : Vector2.left;
        thickness = sr.transform.TransformVector(new Vector3(0f, lb.size.y, 0f)).magnitude;
    }

    void TryExtend()
    {
        if (spriteRenderer == null) return;

        Measure(spriteRenderer, out Vector3 rightEdge, out Vector2 leftDir, out float length, out float thickness);
        if (length <= 0f) return;

        float growth = FreeSpace(rightEdge, leftDir, length, thickness, WantedGrowth(length));
        if (growth < ExtendGap) return;

        isExtended = true;
        SetSprite(extendedSprite);
        StartCoroutine(Extend(rightEdge, length, growth));
    }

    float FreeSpace(Vector3 rightEdge, Vector2 leftDir, float length, float thickness, float wanted)
    {
        if (wanted <= 0f) return 0f;

        float slice = Mathf.Min(CastSlice, length);
        Vector2 origin = (Vector2)rightEdge + leftDir * (length - slice * 0.5f);
        Vector2 size = new Vector2(slice, thickness * 0.9f);
        Physics2D.BoxCast(origin, size, AxisAngle(leftDir), leftDir, new ContactFilter2D().NoFilter(), castHits, wanted);

        float free = wanted;
        foreach (RaycastHit2D hit in castHits)
            if (IsBlocking(hit.collider)) free = Mathf.Min(free, Mathf.Max(0f, hit.distance - ExtendGap));
        return free;
    }

    bool IsBlocking(Collider2D other)
    {
        Platform platform = other.GetComponentInParent<Platform>();
        if (platform != null) return platform != this;

        return !other.isTrigger && (extraBlockingLayers.value & (1 << other.gameObject.layer)) != 0;
    }

    IEnumerator Extend(Vector3 rightEdge, float length, float growth)
    {
        float t = 0f;
        while (t < extendDuration)
        {
            t += Time.deltaTime;
            ApplyExtension(rightEdge, length, growth, Mathf.Clamp01(t / extendDuration));
            yield return null;
        }
        ApplyExtension(rightEdge, length, growth, 1f);
    }

    void ApplyExtension(Vector3 rightEdge, float length, float growth, float progress)
    {
        float factor = (length + growth * progress) / length;

        if (spriteRenderer.drawMode != SpriteDrawMode.Simple)
        {
            spriteRenderer.size = new Vector2(baseSpriteSize.x * factor, baseSpriteSize.y);
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i].autoTiling) continue;
                boxes[i].size = new Vector2(baseBoxSizes[i].x * factor, baseBoxSizes[i].y);
                boxes[i].offset = new Vector2(baseBoxOffsets[i].x * factor, baseBoxOffsets[i].y);
            }
        }
        else
        {
            transform.localScale = new Vector3(baseScale.x * factor, baseScale.y, baseScale.z);
        }

        Vector3 shift = rightEdge - RightEdge(spriteRenderer);
        shift.z = 0f;
        transform.position += shift;
    }

    void StartMoving()
    {
        if (!TryGetComponent(out body)) body = gameObject.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;

        moveOrigin = lastPosition = body.position;
        moveTimer = 0f;
        IsMoving = true;
    }

    void FixedUpdate()
    {
        if (!IsMoving) return;

        moveTimer += Time.fixedDeltaTime;
        float t = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(moveTimer / moveDuration, 1f));
        Vector2 target = moveOrigin + moveOffset * t;

        body.MovePosition(target);
        Velocity = (target - lastPosition) / Time.fixedDeltaTime;
        lastPosition = target;
    }

    void OnDrawGizmosSelected()
    {
        SpriteRenderer sr = spriteRenderer != null ? spriteRenderer : GetComponentInChildren<SpriteRenderer>();
        if (canBeExtended && !isExtended && sr != null && extendMultiplier > 1f)
        {
            Measure(sr, out Vector3 rightEdge, out Vector2 leftDir, out float length, out float thickness);
            float total = length + WantedGrowth(length);
            Gizmos.color = Color.cyan;
            Gizmos.matrix = Matrix4x4.TRS(rightEdge + (Vector3)(leftDir * total * 0.5f), Quaternion.Euler(0f, 0f, AxisAngle(leftDir)), Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(total, thickness, 0f));
            Gizmos.matrix = Matrix4x4.identity;
        }

        if (canBeMoved && moveOffset != Vector2.zero)
        {
            Vector3 start = IsMoving ? (Vector3)moveOrigin : transform.position;
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(start, start + (Vector3)moveOffset);
            Gizmos.DrawWireSphere(start + (Vector3)moveOffset, 0.2f);
        }
    }
}