using System;
using UnityEngine;

public sealed class RollCallInteractable : MonoBehaviour, IInteractable, IInteractableAvailability, IInteractablePrompt
{
    public Action action;
    public Func<bool> available;
    public string InteractionPrompt { get; set; }
    public bool CanInteract => available == null || available();
    public void Interact() { if (CanInteract) action?.Invoke(); }
    public void Highlight(bool state) { }
}
