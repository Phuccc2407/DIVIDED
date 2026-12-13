using UnityEngine;
using UnityEngine.InputSystem;

public sealed class GlassBridgeSubjectPicker : MonoBehaviour
{
    private static GlassBridgeSubjectPicker current;
    private static int closedFrame = -1;
    public static bool ConsumesInput => (current != null && current.open) || closedFrame == Time.frameCount;
    public GlassBridgePuzzleManager manager;
    private bool open, previousBlock, previousVisible;
    private CursorLockMode previousCursor;
    private GUIStyle heading, body, button;
    private Vector2 scroll;
    private bool ShouldOpen => manager != null && manager.SelectionOpen && manager.LocalIsParticipant;
    private void Update()
    {
        if (ShouldOpen && !open)
        {
            current = this; open = true; scroll = Vector2.zero;
            previousBlock = PlayerInputBlocker.IsBlocked; previousCursor = Cursor.lockState; previousVisible = Cursor.visible;
        }
        if (!ShouldOpen && open) Release();
        if (!open) return;
        PlayerInputBlocker.SetBlocked(true); Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) manager.RequestPickerReturn(manager.SelectionSession);
    }
    private void LateUpdate()
    { if (open) { PlayerInputBlocker.SetBlocked(true); Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } }
    private void OnGUI()
    {
        if (!open || !ShouldOpen) return;
        if (heading == null)
        {
            heading = new GUIStyle(GUI.skin.label) { font = manager.PickerFont, fontSize = 34, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            body = new GUIStyle(heading) { fontSize = 22 };
            button = new GUIStyle(GUI.skin.button) { font = manager.PickerFont, fontSize = 26, wordWrap = true };
            heading.normal.textColor = body.normal.textColor = new Color(1, .97f, .87f);
        }
        Matrix4x4 matrix = GUI.matrix; int depth = GUI.depth; GUI.depth = -800;
        float scale = Mathf.Min(Screen.width / 1100f, Screen.height / 760f);
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1100 * scale) / 2, (Screen.height - 760 * scale) / 2), Quaternion.identity, Vector3.one * scale);
        Color color = GUI.color; GUI.color = new Color(.035f, .055f, .08f, .96f);
        GUI.DrawTexture(new Rect(120, 55, 860, 650), Texture2D.whiteTexture); GUI.color = color;
        GUI.Label(new Rect(145, 75, 810, 65), "CHỌN CHỦ ĐỀ CẦU KÍNH", heading);
        GUI.Label(new Rect(155, 150, 790, 70), manager.LocalCanChoose ? "Chọn một bộ câu hỏi. Hai người sẽ chơi cùng chủ đề."
            : "Đang chờ người điều khiển chọn chủ đề...", body);
        int count = manager.QuestionSets == null ? 0 : manager.QuestionSets.Length;
        scroll = GUI.BeginScrollView(new Rect(160, 235, 780, 365), scroll, new Rect(0, 0, 750, Mathf.Max(360, count * 86)));
        GUI.enabled = manager.LocalCanChoose;
        for (int i = 0; i < count; i++)
        {
            var set = manager.QuestionSets[i]; if (set == null) continue;
            if (GUI.Button(new Rect(10, i * 86, 720, 74), set.title + "  -  " + set.questions.Length + " câu\n" + set.description, button))
                manager.RequestSubject(i, manager.SelectionSession);
        }
        GUI.enabled = true; GUI.EndScrollView();
        GUI.Label(new Rect(155, 620, 790, 55), "Chọn xong, cùng lên cặp kính đầu để bắt đầu.\nEsc - Trở về sảnh", body);
        GUI.matrix = matrix; GUI.depth = depth; GUI.color = color;
    }
    public void Release()
    {
        if (!open) return;
        open = false; closedFrame = Time.frameCount;
        PlayerInputBlocker.SetBlocked(previousBlock); Cursor.lockState = previousCursor; Cursor.visible = previousVisible;
    }
    private void OnDisable() { Release(); }
    private void OnDestroy() { Release(); if (current == this) current = null; }
}
