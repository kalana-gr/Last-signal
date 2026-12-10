using UnityEngine;

namespace LastSignal.Interaction
{
    /// <summary>
    /// Contract for any door, locker, panel, vent, or inspectable object triggered by PlayerInteractor.
    /// </summary>
    public interface IInteractable
    {
        string GetPromptText(GameObject interactor);
        bool CanInteract(GameObject interactor);
        void Interact(GameObject interactor);
    }
}
