using PurrNet;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class NoteView : View
{
    [SerializeField] private RawImage noteImage;
    private bool isOpen;
    private int openedFrame;
    private bool previousBlocked;

    void Awake()
    {
        InstanceHandler.RegisterInstance(this);
    }

    void OnDestroy()
    {
        InstanceHandler.UnregisterInstance<NoteView>();
    }

    void Update()
    {
        if (!isOpen || Time.frameCount <= openedFrame || Keyboard.current == null) return;
        if (Keyboard.current.eKey.wasPressedThisFrame)
        {
            Close();
        }
    }

    void Close()
    {
        var manager = InstanceHandler.GetInstance<GameViewManager>();
        manager.HideView<NoteView>();

        // Keep this E press from reopening the note in PlayerInteractor.LateUpdate.
        StartCoroutine(RestoreInputAfterClose());
    }

    private System.Collections.IEnumerator RestoreInputAfterClose()
    {
        PlayerInputBlocker.SetBlocked(true);
        yield return new WaitForEndOfFrame();
        if (!isOpen) PlayerInputBlocker.SetBlocked(previousBlocked);
    }

    public override void OnShow()
    {
        if (!isOpen) previousBlocked = PlayerInputBlocker.IsBlocked;
        isOpen = true;
        openedFrame = Time.frameCount;
        PlayerInputBlocker.SetBlocked(true);
        canvasGroup.alpha = 1f;
        canvasGroup.blocksRaycasts = true;
    }

    public override void OnHide()
    {
        if (isOpen) PlayerInputBlocker.SetBlocked(previousBlocked);
        isOpen = false;
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;
    }

    public void SetImage(Texture tex)
    {
        noteImage.texture = tex;
    }
}
