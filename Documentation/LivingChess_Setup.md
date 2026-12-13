# THE LIVING CHESS — hướng dẫn bản đầu

## Chơi trong SampleScene

- Cửa phòng pha thuốc (level index **0** trong scene hiện tại) dẫn tới hai phòng cờ.
- Người được sắp đầu theo ownership ID là người điều khiển bàn nhỏ; người thứ hai là tốt Trắng E2.
- Cả hai nhấn E để sẵn sàng.
- Ở bàn nhỏ, nhấn E gần bàn. Camera chuyển sang góc nhìn toàn bàn, xuất hiện con trỏ.
- Click quân Trắng rồi click ô xanh để đề nghị nước đi. Outline dùng khi mesh hỗ trợ đọc dữ liệu; ô màu vẫn hoạt động nếu mesh không hỗ trợ.
- Ở bàn lớn, ô xuất phát xanh lam, ô đích vàng và có cột đánh dấu. **E xác nhận, Q từ chối**, không cần ngắm vào ô đích.
- Người bàn nhỏ nhấn Q để hủy đề nghị. Khi phong cấp: 1 = Hậu, 2 = Xe, 3 = Tượng, 4 = Mã; Q để hủy lựa chọn.
- Esc rời góc nhìn bàn cờ; đồng hồ vẫn chạy. Không có phím H về hub.
- HUD chỉ dùng text font DFVN-DarumadropOne: luật/trạng thái ở giữa phía trên, phím bấm ở góc phải dưới; không có panel, button hay đồng hồ đếm giờ trên màn hình. Chỉ xem giờ trên đồng hồ cát trong phòng.

## Chơi thử một mình

`GameManager > LivingChessPuzzleManager > Allow Solo Test` đang bật. Nếu chỉ có một người, người đó điều khiển bàn nhỏ và nhấn E/Q để tự xác nhận/từ chối. Mục tiêu bảo vệ tốt E2 vẫn áp dụng.

Tắt tùy chọn này khi muốn bắt buộc đủ hai người. Hai người phải cùng có mặt trước khi đi vào cửa; nếu một người vào sau lúc đã chia vai, trở về hub rồi vào lại.

Scene `ChessDemo` cũ vẫn dùng để thử UI đơn, độc lập với màn co-op.

## Thời gian, luật và kết thúc

- Mặc định 10 phút mỗi phe. `Minutes Per Side` có thể đổi thành 7.
- Phe Trắng bị trừ giờ trong lúc chọn nước và chờ đồng đội xác nhận; phe Đen bị trừ giờ trong lúc engine suy nghĩ.
- Dừng cả hai đồng hồ trong animation. Đồng hồ cát mẫu ở hai phòng hiển thị cùng số giờ; lượng cát minh họa thời gian còn lại của phe đang đến lượt.
- Thắng khi chiếu hết máy và quân đại diện còn sống. Máy hết giờ khi quân đại diện còn sống cũng được tính thắng.
- Thua khi quân đại diện bị bắt (kể cả bắt tốt qua đường hoặc sau phong cấp), bị chiếu hết hoặc hết giờ Trắng. Hòa không hoàn thành màn.
- Khi thắng, hoàn thành Puzzle 2, về hub và chặn cửa đã clear. Khi thua/hòa, người điều khiển nhấn R để chơi lại.
- Người làm quân cờ được nhìn quanh nhưng không WASD/nhảy; vị trí đi theo quân E2. Phong cấp giữ danh tính người chơi.

## Inspector và model đã nối

**GameManager > LivingChessPuzzleManager**

- `Small Board`, `Large Board`: đã gán hai bộ Lewis trong scene, scale 3 và 100.
- `Operator Spawn`: điểm đứng ở phòng nhỏ, đã gán.
- `Target Elo`: yêu cầu gửi cho Stockfish; engine có thể giới hạn mức thấp nhất (bản hiện tại báo 1320).
- `Think Milliseconds`: ngân sách suy nghĩ mỗi nước. Stockfish chỉ chạy trên host, một luồng CPU, Hash 16 MB. Giữ một tiến trình suốt ván, không suy nghĩ ngầm giữa lượt; đóng khi reset, thoát phòng hoặc dừng game.
- `Slide / Lift / Attack Travel / Slam / Settle Seconds`: thời lượng chung của hai bàn.
- `Shake Strength`: giảm về 0 để tắt rung camera.
- `Low Time Warning`: âm cảnh báo còn một phút.

**LivingChessBoard trên mỗi object replica_lewis_chess_pieces_on_chessboard**

- `Grid`: đã gán GLTF_SceneRootNode. A1=(0.21,0,0.21), File Step=(-0.06,0,0), Rank Step=(0,0,-0.06), theo tọa độ model gốc.
- Có 32 quân tách riêng. Không gộp mesh hoặc đổi vị trí từng quân trước khi chạy; có thể di chuyển/scale cả bàn.
- `Giant`: chỉ bật ở bàn lớn.
- `Capture Lift Height`, `Knight Lift Height`: độ cao nhấc quân theo số ô; nhân với kích thước từng bàn.
- `Stone Drag`: tiếng đá kéo lê, dùng clip lặp được.
- `Stone Creak`: tiếng đá rạn/lấy đà.
- `Attack Whoosh`: tiếng vật nặng lao qua không khí.
- `Stone Impact`: tiếng đá đập trầm, nặng.
- `Stone Shatter`: tiếng đá vỡ, vụn đá rơi.
- `Impact Prefab`: particle tùy chọn. Để trống sẽ có burst đất đá mẫu; mảnh không có collider.

Các ô âm thanh được để trống để tự gán clip. Hai đồng hồ cát mẫu sinh lúc Play, có thể thay model về sau. Model nhỏ của đồng đội được tạo từ mesh nhân vật; nếu không có SkinnedMeshRenderer hợp lệ, giữ model tốt làm dự phòng.

## Đồng bộ và kiểm tra

Host giữ luật, lịch sử nước đi, giờ, danh tính quân đại diện và Stockfish. Client gửi đề nghị/xác nhận có session, revision và proposal ID; host kiểm tra người gửi đúng vai và nước hợp lệ. Snapshot có lịch sử để dựng lại bàn; các chuyển động là hiển thị cục bộ theo cùng dữ liệu. Mất người chơi kết thúc ván để người còn lại có thể về hub.

Đã kiểm tra tự động luật, E2 bị bắt thường/bắt tốt qua đường, bảo toàn danh tính sau phong cấp, thắng/thua/hòa, đồng hồ, replay và gọi Stockfish thật. Chưa xác nhận trực tiếp Play Mode, camera/model/particle hoặc phiên UDP hai máy trong môi trường này.

Chạy lại kiểm tra từ thư mục project:

```powershell
dotnet run --project Tests/LivingChess/LivingChessTests.csproj
```

Cần .NET 10 SDK. Nếu có Stockfish ở đường dẫn cấu hình sẵn, bài kiểm tra sẽ kiểm tra cả engine thật. Binary và nguồn Stockfish của bạn được giữ nguyên.
# Đồng hồ cát tùy chỉnh

## Bụi kéo lê và vết nứt

Material glow trên hai board: **Legal Move Glow** xanh ngọc cho ô hợp lệ, **Enemy Move Glow** đỏ cho nước địch, **Destination Glow** vàng cho đích cần xác nhận. Các asset nằm trong Assets/Resources/ChessLegalMoveGlow.mat, ChessEnemyMoveGlow.mat và ChessDestinationGlow.mat; dùng URP Lit emission. Chỉnh **Marker Glow Intensity** trên LivingChessBoard để tăng/giảm phát sáng. Bloom cường độ 0,4 được tạo cục bộ và chỉ bật khi người chơi đang tham gia màn cờ; không thay đổi Volume Profile chung.

Khi quân đại diện sắp bị ăn, camera người ở bàn lớn chuyển sang toàn cảnh từ lúc quân địch bắt đầu nhấc lên; model nhân vật hiện trong góc nhìn này. Khi đập xuống có splash đỏ hoạt hình, nhân vật bị ẩn và camera giữ toàn cảnh đến khi người điều khiển chơi lại (R). Trạng thái Ready của session mới khôi phục camera và hiển thị nhân vật. Không còn màn đen che cú đập. Có thể gán một Empty Transform vào **Pawn Capture Camera Anchor** trên manager để đặt chính xác vị trí/góc quay trong căn phòng; khi bỏ trống camera tự tính theo bàn và tránh collider tường/trần. Hiệu ứng đỏ chỉ xuất hiện khi quân đại diện bị ăn, không phải mọi nước ăn quân.

Hai LivingChessBoard tự tạo hiệu ứng, không cần tìm hoặc gắn particle. **Drag Dust Enabled** bật bụi mềm bám theo chân quân khi trượt trên mặt bàn; quân bay/mã nhảy không tạo bụi kéo lê. **Temporary Cracks Enabled** bật vết nứt ở ô đích khi ăn quân. **Crack Lifetime** mặc định 8 giây, mờ trong 2 giây cuối, tối đa 4 vết trên mỗi bàn. Tất cả tự scale theo ô cờ. ResetBoard dọn cả bụi và vết nứt. Đây là hiệu ứng hiển thị, không tạo collider hoặc thay đổi luật/mesh của bàn cờ.

Material `Assets/Resources/ChessSurfaceEffects.mat` giữ shader URP particle unlit trong build. Texture bụi và mesh vết nứt được tạo lúc chạy, rồi dọn khi hủy board.

SampleScene hiện gắn **Small Hourglass Model / Large Hourglass Model** vào hai instance `Hr_glass_chasing` đã đặt sẵn. Hai trường này được ưu tiên: không instantiate prefab và không sửa vị trí, rotation, scale của model. Muốn chỉnh kích thước thì chỉnh trực tiếp hai model trong scene. Chữ tạo riêng trong world space, tự lấy vị trí phía trên và cỡ chữ theo bounds thân model, không nhân thêm scale của anchor.

Controller `hourglass` đã tham chiếu `Take 001` (0,9167 giây, loop). Các đường dẫn 11 bone được kiểm tra khớp hierarchy prefab. Script bật Animator, tắt root motion và cho clip chạy khi Playing/Animating, dừng lúc chờ/kết thúc/ở hub. Clip hiện là chuyển động thân/cánh, không mô phỏng lượng cát giảm theo thời gian.

Trên LivingChessPuzzleManager, gán prefab model vào **Hourglass Model Prefab** để thay model dựng bằng hình khối ở cả hai phòng. Chỉnh **Hourglass Model Offset / Rotation / Scale** để vừa kích thước. Prefab này chỉ cung cấp hình ảnh; cát bên trong model tùy chỉnh chưa được script tự động animate.

Có thể gán hai Empty Transform trong scene vào **Small Hourglass Anchor** và **Large Hourglass Anchor** để tự đặt vị trí, góc và kích thước từng đồng hồ. Khi gán anchor, đồng hồ dùng transform của anchor; khi bỏ trống, nó nằm cạnh bàn và tự scale theo ô cờ. **Hourglass Text Offset** đặt vị trí chữ tương đối với gốc đồng hồ.

Chữ chỉ hiện ở đồng hồ cùng phòng với vai trò của người chơi và chỉ ghi thời gian của phe người chơi dạng `5:00`. Ở hub hoặc phòng còn lại chữ bị ẩn. Thời gian đối thủ vẫn chạy theo luật cờ nhưng không được hiển thị. Chữ dùng TMP world-space có depth test.

