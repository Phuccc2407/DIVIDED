using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using Divided.Chess;

// Local prototype: deliberately does not modify network puzzle progress.
public sealed class ChessDemoUI : MonoBehaviour
{
    [SerializeField] private bool openOnStart;
    [SerializeField, Range(1, 6)] private int searchDepth = 4;
    [SerializeField, Range(200, 3000)] private int thinkMilliseconds = 1000;
    [SerializeField, Range(500, 3000)] private int targetElo = 1500;
    private static ChessDemoUI instance;
    private static int closedFrame = -1;
    public static bool IsOpen => instance != null && instance.open;
    public static bool ConsumesInput => IsOpen || closedFrame == Time.frameCount;
    private bool open, humanWhite = true, flipped, letters, thinking, gameOver;
    private bool previousBlock, previousVisible;
    private CursorLockMode previousLock;
    private ChessPosition position;
    private List<ChessMove> legal = new List<ChessMove>();
    private readonly List<ChessPosition> history = new List<ChessPosition>();
    private readonly List<ChessMove> moveHistory = new List<ChessMove>();
    private int selected = -1, promotionTarget = -1, generation;
    private string status, engineLabel, engineError;
    private CancellationTokenSource search;
    private Vector2 moveScroll;
    private GUIStyle titleStyle, textStyle, pieceStyle, buttonStyle, smallStyle;
    private Font symbolFont;
    private string EnginePath => Path.Combine(Application.streamingAssetsPath, "Stockfish", "stockfish.exe");

    public static void Open()
    {
        if (instance == null)
            instance = new GameObject("Chess Demo UI").AddComponent<ChessDemoUI>();
        if (instance.open) return;
        instance.previousBlock = PlayerInputBlocker.IsBlocked;
        instance.previousLock = Cursor.lockState;
        instance.previousVisible = Cursor.visible;
        instance.open = true;
        PlayerInputBlocker.SetBlocked(true);
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        instance.NewGame();
    }
    private void Start()
    {
        if (!openOnStart) return;
        if (Camera.main == null)
        {
            var cameraObject = new GameObject("Chess Demo Camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.045f, .055f, .08f);
            camera.cullingMask = 0;
        }
        instance = this; Open();
    }
    private void Update()
    {
        if (open && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
    }
    private void LateUpdate()
    {
        if (!open) return;
        PlayerInputBlocker.SetBlocked(true);
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
    private void CancelSearch()
    {
        generation++;
        if (search != null) { search.Cancel(); search.Dispose(); search = null; }
        thinking = false;
    }
    private void Close()
    {
        if (!open) return;
        CancelSearch(); open = false; closedFrame = Time.frameCount;
        PlayerInputBlocker.SetBlocked(previousBlock);
        Cursor.lockState = previousLock; Cursor.visible = previousVisible;
    }
    private void OnDisable() { Close(); }
    private void OnDestroy()
    {
        Close();
        if (symbolFont != null) Destroy(symbolFont);
        if (instance == this) instance = null;
    }
    private void NewGame()
    {
        CancelSearch(); position = ChessPosition.Initial(); history.Clear(); moveHistory.Clear();
        selected = promotionTarget = -1; gameOver = false; engineError = null; moveScroll = Vector2.zero;
        engineLabel = File.Exists(EnginePath) ? "Stockfish | target Elo " + targetElo + " (approx.)" : "Built-in C# AI | unrated";
        RefreshState(); BeginComputerTurn();
    }
    private void RefreshState()
    {
        legal = position.LegalMoves(); selected = promotionTarget = -1; gameOver = false;
        bool check = position.InCheck(position.WhiteToMove);
        if (legal.Count == 0)
        {
            gameOver = true;
            status = check ? (position.WhiteToMove == humanWhite ? "CHECKMATE - Computer wins." : "CHECKMATE - You win!") : "DRAW - Stalemate.";
        }
        else
        {
            int repeats = 1; string key = position.RepetitionKey();
            foreach (var old in history) if (old.RepetitionKey() == key) repeats++;
            // Demo automatically claims available repetition/50-move draws.
            if (repeats >= 3 || position.Halfmove >= 100 || position.InsufficientMaterial())
            {
                gameOver = true;
                status = repeats >= 3 ? "DRAW - Threefold repetition." : position.Halfmove >= 100 ? "DRAW - 50-move rule." : "DRAW - Insufficient material.";
            }
            else status = (position.WhiteToMove == humanWhite ? "Your turn" : "Computer's turn") + (check ? " - CHECK!" : "");
        }
    }
    private void Play(ChessMove move)
    {
        history.Add(position.Copy()); moveHistory.Add(move); position.Apply(move);
        moveScroll.y = float.MaxValue; RefreshState();
    }
    private async void BeginComputerTurn()
    {
        if (!open || gameOver || position.WhiteToMove == humanWhite || thinking) return;
        thinking = true; status = "Computer is thinking...";
        int request = generation;
        var tokenSource = new CancellationTokenSource(); search = tokenSource;
        var snapshot = position.Copy();
        string command = "position startpos";
        if (moveHistory.Count > 0)
        {
            command += " moves";
            foreach (var move in moveHistory) command += " " + move.Uci;
        }
        try
        {
            var reply = await ChessComputer.ChooseAsync(snapshot, EnginePath, command, targetElo,
                thinkMilliseconds, searchDepth, tokenSource.Token);
            if (this == null || !open || request != generation) return;
            bool valid = legal.Exists(m => m.Uci == reply.Move.Uci);
            if (!valid) throw new InvalidOperationException("Computer move failed validation.");
            engineLabel = reply.Engine; thinking = false;
            search = null; tokenSource.Dispose(); Play(reply.Move);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (this == null || !open || request != generation) return;
            thinking = false; engineError = ex.Message; search = null; tokenSource.Dispose();
            status = "Computer error. Undo or start a new game.";
            Debug.LogWarning("Chess demo: " + ex.Message);
        }
    }
    private void Undo()
    {
        if (history.Count == 0) return;
        CancelSearch(); engineError = null;
        do
        {
            int last = history.Count - 1; position = history[last]; history.RemoveAt(last); moveHistory.RemoveAt(last);
        } while (history.Count > 0 && position.WhiteToMove != humanWhite);
        RefreshState(); BeginComputerTurn();
    }
    private void ClickSquare(int square)
    {
        if (thinking || gameOver || promotionTarget >= 0 || position.WhiteToMove != humanWhite || engineError != null) return;
        if (selected >= 0)
        {
            var candidates = legal.FindAll(m => m.From == selected && m.To == square);
            if (candidates.Count > 1) { promotionTarget = square; return; }
            if (candidates.Count == 1) { Play(candidates[0]); BeginComputerTurn(); return; }
        }
        char piece = position.Board[square];
        selected = square == selected ? -1 : piece != '\0' && ChessPosition.IsWhite(piece) == humanWhite ? square : -1;
    }
    private void Styles()
    {
        if (titleStyle != null) return;
        symbolFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Symbol", "DejaVu Sans", "Arial Unicode MS" }, 56);
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, wordWrap = true };
        textStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
        smallStyle = new GUIStyle(textStyle) { fontSize = 14 };
        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 17 };
        pieceStyle = new GUIStyle(GUI.skin.label) { font = symbolFont, fontSize = 57, alignment = TextAnchor.MiddleCenter };
        titleStyle.normal.textColor = textStyle.normal.textColor = smallStyle.normal.textColor = new Color(.91f, .92f, .95f);
    }
    private static void Fill(Rect rect, Color color)
    {
        Color old = GUI.color; GUI.color = color; GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = old;
    }
    private static string Glyph(char p)
    {
        const string types = "KQRBNPkqrbnp", glyphs = "♔♕♖♗♘♙♚♛♜♝♞♟";
        int index = types.IndexOf(p); return index < 0 ? "" : glyphs[index].ToString();
    }
    private void OnGUI()
    {
        if (!open && openOnStart)
        {
            if (GUI.Button(new Rect(Screen.width / 2f - 120, Screen.height / 2f - 25, 240, 50), "Open Chess Demo")) Open();
            return;
        }
        if (!open || position == null) return;
        Styles();
        Matrix4x4 oldMatrix = GUI.matrix; Color oldColor = GUI.color; int oldDepth = GUI.depth;
        GUI.depth = -1000;
        float scale = Mathf.Min(Screen.width / 1200f, Screen.height / 800f);
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1200 * scale) / 2, (Screen.height - 800 * scale) / 2, 0), Quaternion.identity, Vector3.one * scale);
        Fill(new Rect(-Screen.width / scale, -Screen.height / scale, Screen.width * 3 / scale, Screen.height * 3 / scale), new Color(.045f, .055f, .08f));
        GUI.Label(new Rect(48, 20, 700, 45), "DIVIDED / THE LIVING CHESS", titleStyle);
        GUI.Label(new Rect(48, 65, 700, 28), "Single-player prototype - You vs Computer", textStyle);
        const float bx = 66, by = 124, cell = 73;
        Fill(new Rect(bx - 5, by - 5, cell * 8 + 10, cell * 8 + 10), new Color(.19f, .23f, .29f));
        for (int row = 0; row < 8; row++)
            for (int col = 0; col < 8; col++)
            {
                int x = flipped ? 7 - col : col, y = flipped ? row : 7 - row, square = y * 8 + x;
                var rect = new Rect(bx + col * cell, by + row * cell, cell, cell);
                Color color = (x + y) % 2 == 0 ? new Color(.30f, .40f, .43f) : new Color(.77f, .81f, .76f);
                if (moveHistory.Count > 0 && (moveHistory[moveHistory.Count - 1].From == square || moveHistory[moveHistory.Count - 1].To == square))
                    color = Color.Lerp(color, new Color(.95f, .77f, .22f), .48f);
                if (selected == square) color = new Color(.88f, .65f, .22f);
                char piece = position.Board[square];
                if (char.ToLowerInvariant(piece) == 'k' && ChessPosition.IsWhite(piece) == position.WhiteToMove && position.InCheck(position.WhiteToMove))
                    color = new Color(.80f, .23f, .26f);
                Fill(rect, color);
                if (selected >= 0 && legal.Exists(m => m.From == selected && m.To == square))
                    Fill(new Rect(rect.x + 27, rect.y + 27, 19, 19), new Color(.16f, .73f, .48f));
                if (piece != '\0')
                {
                    string display = letters || symbolFont == null ? char.ToUpperInvariant(piece).ToString() : Glyph(piece);
                    pieceStyle.fontSize = letters ? 38 : 57;
                    pieceStyle.normal.textColor = ChessPosition.IsWhite(piece) ? new Color(.99f, .98f, .90f) : new Color(.05f, .07f, .10f);
                    var shadow = rect; shadow.x += 1; shadow.y += 1;
                    Color main = pieceStyle.normal.textColor;
                    pieceStyle.normal.textColor = ChessPosition.IsWhite(piece) ? Color.black : new Color(.7f, .75f, .72f);
                    GUI.Label(shadow, display, pieceStyle); pieceStyle.normal.textColor = main; GUI.Label(rect, display, pieceStyle);
                }
                if (GUI.Button(rect, GUIContent.none, GUIStyle.none)) ClickSquare(square);
            }
        for (int i = 0; i < 8; i++)
        {
            GUI.Label(new Rect(bx + i * cell + 29, by + 8 * cell + 7, 30, 28), "abcdefgh"[flipped ? 7 - i : i].ToString(), textStyle);
            GUI.Label(new Rect(bx - 26, by + i * cell + 24, 25, 28), (flipped ? i + 1 : 8 - i).ToString(), textStyle);
        }
        const float panel = 700;
        GUI.Label(new Rect(panel, 120, 450, 54), status, titleStyle);
        GUI.Label(new Rect(panel, 183, 440, 58), engineLabel, smallStyle);
        GUI.Label(new Rect(panel, 247, 440, 28), humanWhite ? "You: WHITE   |   Computer: BLACK" : "You: BLACK   |   Computer: WHITE", textStyle);
        GUI.enabled = !thinking;
        if (GUI.Button(new Rect(panel, 292, 210, 40), "Play as White", buttonStyle)) { humanWhite = true; flipped = false; NewGame(); }
        if (GUI.Button(new Rect(panel + 225, 292, 210, 40), "Play as Black", buttonStyle)) { humanWhite = false; flipped = true; NewGame(); }
        GUI.enabled = true;
        if (GUI.Button(new Rect(panel, 344, 210, 40), "New game", buttonStyle)) NewGame();
        GUI.enabled = history.Count > 0;
        if (GUI.Button(new Rect(panel + 225, 344, 210, 40), "Undo turn", buttonStyle)) Undo();
        GUI.enabled = true;
        if (GUI.Button(new Rect(panel, 396, 210, 36), "Flip board", buttonStyle)) flipped = !flipped;
        if (GUI.Button(new Rect(panel + 225, 396, 210, 36), letters ? "Use symbols" : "Use letters", buttonStyle)) letters = !letters;
        GUI.Label(new Rect(panel, 449, 440, 47), "Click a piece, then a highlighted square.\nCastling: click the king, then its destination.", smallStyle);
        if (promotionTarget >= 0)
        {
            GUI.Label(new Rect(panel, 504, 440, 26), "Promote pawn to:", textStyle);
            string[] names = { "Queen", "Rook", "Bishop", "Knight" };
            for (int i = 0; i < 4; i++)
                if (GUI.Button(new Rect(panel + i * 111, 536, 104, 36), names[i], buttonStyle))
                {
                    char promotion = "qrbn"[i];
                    var chosen = legal.Find(m => m.From == selected && m.To == promotionTarget && m.Promotion == promotion);
                    Play(chosen); BeginComputerTurn();
                }
        }
        else
        {
            GUI.Label(new Rect(panel, 504, 440, 25), "MOVE HISTORY", smallStyle);
            moveScroll = GUI.BeginScrollView(new Rect(panel, 534, 440, 120), moveScroll,
                new Rect(0, 0, 410, Mathf.Max(116, ((moveHistory.Count + 1) / 2) * 25)));
            for (int i = 0; i < moveHistory.Count; i += 2)
                GUI.Label(new Rect(4, (i / 2) * 25, 400, 25), (i / 2 + 1) + ".   " + moveHistory[i].Uci + (i + 1 < moveHistory.Count ? "       " + moveHistory[i + 1].Uci : ""), smallStyle);
            GUI.EndScrollView();
        }
        if (GUI.Button(new Rect(panel, 682, 435, 42), "Close / Return to game [Esc]", buttonStyle)) Close();
        GUI.Label(new Rect(48, 754, 1100, 30), "K King  /  Q Queen  /  R Rook  /  B Bishop  /  N Knight  /  P Pawn     |     Demo does not complete Puzzle 2.", smallStyle);
        GUI.matrix = oldMatrix; GUI.color = oldColor; GUI.depth = oldDepth; GUI.enabled = true;
    }
}
