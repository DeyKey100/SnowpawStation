using UnityEngine;

[DisallowMultipleComponent]
public sealed class KotovInteractable : MonoBehaviour, IInteractable
{
    private KotovVisit visit;
    private Vector3 restPosition;
    private Quaternion restRotation;

    internal Renderer Model { get; private set; }

    internal void Setup(KotovVisit owner)
    {
        visit = owner;
        Model = GetComponentInChildren<Renderer>(true);
        restPosition = Model.transform.localPosition;
        restRotation = Model.transform.localRotation;
    }

    public string GetInteractPrompt()
    {
        Camera camera = Camera.main;
        if (visit == null || !visit.CanTalkTo(this) || camera == null)
        {
            return string.Empty;
        }

        Vector3 point = camera.WorldToViewportPoint(Model.bounds.center);
        return point.z > 0f && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f
            ? "[E] Котов" : string.Empty;
    }

    public void Interact() => visit.StartDialogue(this);

    internal void SetWalkPose(float distance)
    {
        float phase = distance * (2f * Mathf.PI / 1.25f);
        Model.transform.SetLocalPositionAndRotation(
            restPosition + Vector3.up * (0.035f * Mathf.Abs(Mathf.Sin(phase))),
            Quaternion.Euler(0f, 0f, 2f * Mathf.Sin(phase)) * restRotation);
    }

    internal void ResetWalkPose() => Model.transform.SetLocalPositionAndRotation(restPosition, restRotation);
}
