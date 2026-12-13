using UnityEngine;

public class LevelDoor : MonoBehaviour, IInteractable, IInteractableAvailability, IInteractablePrompt
{
    [SerializeField, Min(0)] private int levelIndex;
    [SerializeField] private LevelSelectionManager levelSelectionManager;
    [Header("Temporary playable replacement for Potion Room")]
    [SerializeField] private bool useChessDemoForPotionDoor = false;
    private bool OpensChessDemo => useChessDemoForPotionDoor && levelIndex == 1;
    public string InteractionPrompt => "Press E to step inside";

    public bool CanInteract => OpensChessDemo || (levelSelectionManager != null && !levelSelectionManager.IsLevelCompleted(levelIndex));

    public void Interact()
    {
        if (OpensChessDemo) { ChessDemoUI.Open(); return; }
        if (levelSelectionManager != null && !CanInteract) return;
        if (levelSelectionManager == null)
        {
            Debug.LogError($"Level door {name} has no LevelSelectionManager assigned.", this);
            return;
        }

        levelSelectionManager.RequestLevel(levelIndex);
    }

    public void Highlight(bool state)
    {
    }
}
