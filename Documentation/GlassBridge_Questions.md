# Câu hỏi cầu kính

SampleScene đã gắn sẵn bốn ngân hàng trong `Assets/Resources/GlassBridgeQuestions`:

| Asset | Chủ đề | Số câu |
| --- | --- | --- |
| History.asset | Lịch sử Việt Nam và thế giới | 200 |
| Literature.asset | Văn học | 200 |
| Mathematics.asset | Toán học | 200 |
| Science.asset | Khoa học | 200 |

## Chỉnh câu hỏi

Chọn asset trong Project, mở Questions trong Inspector. Mỗi câu gồm Id (mã câu), Question (nội dung), Correct Answer (đáp án đúng), Wrong Answer (đáp án sai). Không cần sửa script hoặc danh sách Questions cũ trên manager. Các bộ mới dùng Create → DIVIDED → Glass Bridge Question Set, rồi gắn vào Question Sets trên GlassBridgePuzzleManager.

Các URL trong Reference Urls là tài liệu tham khảo để tiếp tục rà nội dung, không phải chứng nhận từng câu đã được đối chiếu độc lập. Bộ toán được kiểm tra đáp án bằng phép tính tự động; độ khó các bộ hiện là kiến thức phổ thông cơ bản.

Bộ Toán hiện ở mức vừa: 200 câu chia đều 10 dạng (mỗi dạng 20 câu): phép tính hai bước, lấy một phần của một số, phương trình ax + b, phần trăm đơn giản, giảm giá một lần, chu vi, diện tích, dãy cách đều, trung bình cộng và tiền thừa. Đáp án đều là số nguyên không âm. Đã bỏ phân số phức tạp, xác suất, số dư và phần trăm liên tiếp. Kiểm tra tự động cả đáp án đúng và việc đáp án sai không tương đương. Thời gian màn giữ nguyên, chưa đánh giá cân bằng độ khó qua chơi thực tế.

## Luồng chơi

1. Vào phòng từ hub: hai người thấy bảng chọn, nhân vật tạm khóa di chuyển và mở chuột. Một người có quyền chọn (người đầu theo mã ownership); người còn lại thấy trạng thái chờ.
2. Nhấn một chủ đề: server kiểm tra người gửi và phiên chọn, lấy câu từ asset rồi đồng bộ nội dung/đáp án cho cả hai. Đáp án đúng ngẫu nhiên trái hoặc phải.
3. Đóng bảng: cùng lên cặp kính đầu tiên để bắt đầu tính giờ. Thời gian toàn cầu giữ nguyên thiết lập Round Seconds hiện có, mặc định 60 giây.
4. Chết/hết giờ: trở lại đầu cầu, giữ chủ đề và rút câu mới. Dùng hết 200 câu mới xáo vòng tiếp; một lượt không có câu trùng.
5. Rời phòng về hub rồi vào lại: chọn lại chủ đề, bắt đầu bộ rút mới. Esc khi đang chọn đưa hai người về hub.

## Nút Change Subject trong phòng

Gắn `GlassBridgeChangeSubjectButton` vào object nút 3D (root chứa model và Collider). Gán Puzzle là GlassBridgePuzzleManager; nếu bỏ trống script tự tìm manager. Script tự đặt layer Interactable và tạo outline vàng cho mesh con, bỏ qua chữ TMP. Nếu chưa có Collider sẽ thêm BoxCollider; chỉnh kích thước collider cho vừa nút trong Inspector.

Nhìn vào nút và nhấn E trong phạm vi tương tác hiện có. Khi đang chờ hoặc đang chơi, một người ở gần nút có thể yêu cầu đổi chủ đề; server kiểm tra người gửi, phiên và khoảng cách, reset lượt rồi đưa cả hai về đầu cầu để chọn lại. Không đổi khi đang rơi, đang chọn, ở hub hoặc màn đã hoàn thành. Người có quyền chọn vẫn là người điều khiển bảng chọn ban đầu.

Bộ Văn học hiện gồm khoảng 30 câu hỏi tác giả; 170 câu còn lại tập trung nhân vật, nội dung, hình ảnh, thể loại và đọc hiểu.

Daruma được gắn cho bảng chọn và chữ trong màn cầu kính. TMP tạo atlas động từ font nguồn để bổ sung dấu tiếng Việt khi chạy.

Nội dung gửi qua RPC dùng `PurrNet.StringUTF8`, bao gồm từng phần tử mảng đáp án. Bản PurrNet hiện tại ghi `string` thường bằng 8 bit/ký tự, làm hỏng tiếng Việt (ví dụ `Đ`/`đ` thành U+0010/U+0011). Khi đổi chữ ký RPC cần khởi động lại phiên và build lại cả host/client cùng phiên bản.

## Kiểm tra

`node Tests/GlassBridge/verify-banks.mjs`: kiểm tra số lượng, mã/nội dung trùng, đáp án rỗng/giống nhau, ký tự lỗi và toàn bộ phép tính toán.

`dotnet run --project Tests/GlassBridge/GlassBridgeTests.csproj`: kiểm tra rút câu qua ranh giới vòng, không trùng trước khi hết bộ và kết quả lặp được theo seed.

Cần kiểm tra Play Mode/host–client thực tế: vào phòng, chọn chủ đề, chết chơi lại, Esc về hub, vào lại và hiển thị dấu/font trên hai máy. Những kiểm tra này chưa được chạy tự động trong Unity.
