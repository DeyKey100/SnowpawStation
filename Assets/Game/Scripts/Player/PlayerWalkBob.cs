using UnityEngine;

/// <summary>
/// Процедурное подпрыгивание модели игрока при ходьбе (без скелета).
/// Вешается на CharacterModel; двигает дочерний визуал (char-v1) по локальной Y
/// и слегка сплющивает его в момент «приземления».
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerWalkBob : MonoBehaviour
{
    [SerializeField] private Transform visual;
    [SerializeField] private CharacterController characterController;
    [SerializeField, Min(0f)] private float minSpeed = 0.3f;
    [SerializeField, Min(0.01f)] private float referenceSpeed = 4f;
    [SerializeField, Min(0f)] private float hopsPerMeter = 1.1f;
    [SerializeField, Min(0f)] private float hopHeight = 0.09f;
    [SerializeField, Range(0f, 0.3f)] private float squash = 0.06f;
    [SerializeField, Min(0.01f)] private float blendSpeed = 8f;

    private Vector3 baseLocalPosition;
    private Vector3 baseLocalScale;
    private float phase;
    private float weight;
    private bool initialized;

    private void Awake()
    {
        if (visual == null && transform.childCount > 0)
        {
            visual = transform.GetChild(0);
        }

        if (characterController == null)
        {
            characterController = GetComponentInParent<CharacterController>();
        }

        if (visual != null)
        {
            baseLocalPosition = visual.localPosition;
            baseLocalScale = visual.localScale;
            initialized = true;
        }
    }

    private void OnDisable()
    {
        if (initialized && visual != null)
        {
            visual.localPosition = baseLocalPosition;
            visual.localScale = baseLocalScale;
        }

        weight = 0f;
    }

    private void LateUpdate()
    {
        if (!initialized || visual == null)
        {
            return;
        }

        float speed = 0f;
        bool grounded = true;
        if (characterController != null)
        {
            Vector3 velocity = characterController.velocity;
            velocity.y = 0f;
            speed = velocity.magnitude;
            grounded = characterController.isGrounded;
        }

        bool walking = grounded && speed > minSpeed;
        float targetWeight = walking ? Mathf.Clamp01(speed / referenceSpeed) : 0f;
        weight = Mathf.MoveTowards(weight, targetWeight, blendSpeed * Time.deltaTime);

        if (walking)
        {
            // Один «прыжок» на половину шага: фаза растёт с пройденным расстоянием.
            phase = Mathf.Repeat(phase + speed * hopsPerMeter * Time.deltaTime, 1f);
        }
        else if (weight <= 0.001f)
        {
            phase = 0f;
        }

        float hop = Mathf.Abs(Mathf.Sin(phase * Mathf.PI)); // 0 на земле, 1 в верхней точке
        float height = hop * hopHeight * weight;
        float squashAmount = (1f - hop) * squash * weight;  // сплющивание у земли

        visual.localPosition = baseLocalPosition + Vector3.up * height;
        visual.localScale = new Vector3(
            baseLocalScale.x * (1f + squashAmount * 0.5f),
            baseLocalScale.y * (1f - squashAmount),
            baseLocalScale.z * (1f + squashAmount * 0.5f));
    }
}
