using UnityEngine;

namespace Match3.Core
{
    [RequireComponent(typeof(SpriteRenderer))]
    public class PieceView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Transform visualRoot;

        [Header("Animation Settings")]
        [SerializeField] private float bounceScale = 1.15f;
        [SerializeField] private float selectedScale = 1.1f;
        [SerializeField] private float bounceTime = 0.15f;
        [SerializeField] private float destroyTime = 0.12f;

        private Vector2Int gridPosition;
        private int pieceType;
        private bool isAnimating;
        private bool isSelected;
        private Vector3 originalScale;

        private AnimationType currentAnimation;
        private Vector3 animStartPos;
        private Vector3 animTargetPos;
        private float animDuration;
        private float animTime;

        private enum AnimationType { None, Fall, Move, Bounce, Destroy }

        public Vector2Int GridPosition { get => gridPosition; set => gridPosition = value; }
        public int PieceType => pieceType;
        public bool IsAnimating => isAnimating;

        private void Awake()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (visualRoot == null) visualRoot = transform;
            originalScale = visualRoot.localScale;
        }

        public void Initialize(int x, int y, int type)
        {
            gridPosition = new Vector2Int(x, y);
            pieceType = type;
            isAnimating = false;
            isSelected = false;
            currentAnimation = AnimationType.None;
            visualRoot.localScale = originalScale;
            transform.rotation = Quaternion.identity; // ROTATION SIFIRLA
            if (spriteRenderer != null) { var c = spriteRenderer.color; c.a = 1f; spriteRenderer.color = c; }
        }

        public void SetPieceType(PieceData data)
        {
            pieceType = data.TypeIndex;
            if (spriteRenderer != null && data.Sprite != null)
            {
                spriteRenderer.sprite = data.Sprite;
                spriteRenderer.color = Color.white;
            }
        }

        public void SetSprite(Sprite sprite)
        {
            if (spriteRenderer != null && sprite != null)
                spriteRenderer.sprite = sprite;
        }

        public void SetColor(Color color)
        {
            if (spriteRenderer != null) spriteRenderer.color = color;
        }

        public void SetSelected(bool selected)
        {
            isSelected = selected;
            if (!isAnimating)
                visualRoot.localScale = originalScale * (selected ? selectedScale : 1f);
        }

        private void Update()
        {
            if (!isAnimating) return;

            animTime += Time.deltaTime;
            float t = Mathf.Clamp01(animTime / animDuration);

            switch (currentAnimation)
            {
                case AnimationType.Fall:
                case AnimationType.Move:
                    // BASİT LERP - overshoot yok!
                    float eased = EaseOutQuad(t);
                    transform.position = Vector3.Lerp(animStartPos, animTargetPos, eased);
                    break;

                case AnimationType.Bounce:
                    float scale = 1f + Mathf.Sin(t * Mathf.PI) * (bounceScale - 1f);
                    visualRoot.localScale = originalScale * scale;
                    break;

                case AnimationType.Destroy:
                    float shrink = 1f - t;
                    visualRoot.localScale = originalScale * shrink;
                    if (spriteRenderer != null)
                    {
                        var c = spriteRenderer.color;
                        c.a = 1f - t;
                        spriteRenderer.color = c;
                    }
                    break;
            }

            if (t >= 1f) CompleteAnimation();
        }

        // Basit ease-out fonksiyonu
        private float EaseOutQuad(float t) => 1f - (1f - t) * (1f - t);

        private void CompleteAnimation()
        {
            // KRITIK: Animasyon bittiğinde MUTLAKA hedef pozisyona git!
            if (currentAnimation == AnimationType.Fall || currentAnimation == AnimationType.Move)
            {
                transform.position = animTargetPos;
            }

            isAnimating = false;
            currentAnimation = AnimationType.None;

            if (!isSelected) visualRoot.localScale = originalScale;
            if (spriteRenderer != null) { var c = spriteRenderer.color; c.a = 1f; spriteRenderer.color = c; }
        }

        public void AnimateFall(Vector3 targetPos, float duration)
        {
            currentAnimation = AnimationType.Fall;
            animStartPos = transform.position;
            animTargetPos = targetPos;
            animDuration = Mathf.Max(0.05f, duration);
            animTime = 0f;
            isAnimating = true;
        }

        public void AnimateMove(Vector3 targetPos, float duration)
        {
            currentAnimation = AnimationType.Move;
            animStartPos = transform.position;
            animTargetPos = targetPos;
            animDuration = Mathf.Max(0.05f, duration);
            animTime = 0f;
            isAnimating = true;
        }

        public void PlayCreateEffect()
        {
            currentAnimation = AnimationType.Bounce;
            animDuration = bounceTime;
            animTime = 0f;
            isAnimating = true;
        }

        public void PlayDestroyEffect()
        {
            currentAnimation = AnimationType.Destroy;
            animDuration = destroyTime;
            animTime = 0f;
            isAnimating = true;
        }

        public void PlayMatchEffect()
        {
            currentAnimation = AnimationType.Bounce;
            animDuration = bounceTime * 0.7f;
            animTime = 0f;
            isAnimating = true;
        }

        public void AnimateBounce()
        {
            currentAnimation = AnimationType.Bounce;
            animDuration = bounceTime;
            animTime = 0f;
            isAnimating = true;
        }

        public void AnimateScalePulse(float targetScale, float duration, System.Action onComplete = null)
        {
            // Basit implementasyon
            PlayCreateEffect();
        }

        public void StopAnimation()
        {
            // KRITIK: Durdurulduğunda hedef pozisyona git!
            if (currentAnimation == AnimationType.Fall || currentAnimation == AnimationType.Move)
            {
                transform.position = animTargetPos;
            }
            
            isAnimating = false;
            currentAnimation = AnimationType.None;
            if (!isSelected) visualRoot.localScale = originalScale;
            if (spriteRenderer != null) { var c = spriteRenderer.color; c.a = 1f; spriteRenderer.color = c; }
        }

        public void OnSpawn()
        {
            gameObject.SetActive(true);
            isAnimating = false;
            isSelected = false;
            currentAnimation = AnimationType.None;
            visualRoot.localScale = originalScale;
            transform.rotation = Quaternion.identity; // ROTATION SIFIRLA
            if (spriteRenderer != null) { var c = spriteRenderer.color; c.a = 1f; spriteRenderer.color = c; }
        }

        public void OnDespawn()
        {
            StopAnimation();
            transform.rotation = Quaternion.identity; // ROTATION SIFIRLA
            gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
        }
#endif
    }
}