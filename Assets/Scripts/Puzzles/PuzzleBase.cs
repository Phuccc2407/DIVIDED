using PurrNet;
using UnityEngine;

public abstract class PuzzleBase : NetworkBehaviour
{
    public bool solved = false;

    public virtual void ActivatePuzzle()
    {
        Debug.Log(name + " activated");
    }

    protected void SolvePuzzle(bool returnToHub = false)
    {
        if (!isServer)
            return;

        if (solved)
            return;

        solved = true;

        var levels = LevelSelectionManager.Instance;
        if (levels != null && levels.NotifyPuzzleCompleted(this))
        {
            if (returnToHub) levels.ReturnPlayersToHub();
            return;
        }
        if (AllPuzzleManager.Instance != null) AllPuzzleManager.Instance.PuzzleSolved(this);
    }
}
