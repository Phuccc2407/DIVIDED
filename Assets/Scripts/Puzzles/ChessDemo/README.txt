DIVIDED - CHESS DEMO
====================

PLAY
1. Open Assets/Scenes/ChessDemo.unity and press Play. No networking required.
2. Alternatively, enter the normal gameplay scene and interact with the Potion
   Room door (LevelDoor levelIndex = 1). It opens a local chess UI in the hub.
3. Click your piece, then a highlighted destination. Promotion offers Q/R/B/N.
4. Play as White/Black starts a fresh game. Undo turn returns to your previous
   decision, including cancellation of a pending AI search. Esc closes the UI.

ENGINE
The bundled C# search uses iterative deepening, alpha-beta, capture search,
material and positional evaluation. It is UNRATED; no 1500 Elo claim is made.
It runs on a worker thread with a time budget and cancellation.

Optional Stockfish on Windows:
- Obtain a compatible Windows executable from https://stockfishchess.org/download/
- Place it at Assets/StreamingAssets/Stockfish/stockfish.exe.
- Preserve any external evaluation files required by that distribution.
- Start a new game. The UI automatically detects the executable.
- The adapter reads supported UCI options and clamps targetElo to the engine's
  advertised range. Displayed Elo is an approximate target, not a measured rating.
- If the process fails, the demo falls back to the C# AI and displays the reason.
- If redistributing Stockfish, include its license and corresponding source
  according to the exact release's distribution instructions.

SCOPE
This is a single-player UI prototype. No shared co-op chess state is sent via
PurrNet, and wins do not mark Puzzle 2 complete. Existing Potion Room objects
remain in the project. To restore the old door, disable Use Chess Demo For
Potion Door on its LevelDoor component.

The standalone scene's ChessDemoUI Inspector exposes Search Depth,
Think Milliseconds and Target Elo (the last applies only to Stockfish).
The Use letters button provides a fallback if the OS chess font is unavailable.

VERIFICATION
29 automated checks passed: initial FEN; initial perft 1-4 (197281 at depth 4);
Kiwipete 1-3 (97862 at depth 3); rook/pawn endgame 1-4; promotion/castling
position 1-3; mate; stalemate; en passant and pinned en passant; castling and
attacked transit squares; four promotions; underpromotion; material draws;
repetition keys; legal AI reply; queen capture; cancellation.
Assembly-CSharp sources compiled against the project's Unity references.
Live Unity Play Mode and real Stockfish execution have not been verified here.
