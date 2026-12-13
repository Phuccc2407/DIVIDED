using System.Collections;
using PurrNet.StateMachine;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Serialization;

public enum DividedPlayerMode { SoloTest = 1, TwoPlayers = 2 }

public class WaitForPlayersState : StateNode
{
    [Header("Shared player setting (waiting, glass bridge and living chess)")]
    [Tooltip("Choose before starting the session. Solo Test enables one-player testing in all three systems.")]
    [FormerlySerializedAs("minPlayers")]
    [SerializeField] private DividedPlayerMode playerMode = DividedPlayerMode.TwoPlayers;

    public static int PlayerCountOr(int fallback)
    {
        var state = FindFirstObjectByType<WaitForPlayersState>(FindObjectsInactive.Include);
        return state != null ? Mathf.Clamp((int)state.playerMode, 1, 2) : fallback;
    }

    public override void Enter(bool asServer)
    {
        base.Enter(asServer);

        if (!asServer)
            return;

        StartCoroutine(WaitForPlayers());
    }

    private IEnumerator WaitForPlayers()
    {
        while (networkManager.players.Count < Mathf.Clamp((int)playerMode, 1, 2))
        {
            yield return null;
        }

        machine.Next();
    }
}
