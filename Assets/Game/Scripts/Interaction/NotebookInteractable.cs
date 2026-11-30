using UnityEngine;

/// <summary>Opens Ryzhikov's notebook when the world journal is interacted with.</summary>
[DisallowMultipleComponent]
public sealed class NotebookInteractable : MonoBehaviour, IInteractable
{
    [SerializeField] private string prompt = "[E] Открыть дневник";

    public string GetInteractPrompt() => prompt;

    public void Interact()
    {
        NotebookUI.TryOpen();
    }
}
