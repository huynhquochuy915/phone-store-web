CHAT "LIÊN HỆ" GỘP: TRỢ LÝ TƯ VẤN + CHAT VỚI NHÂN VIÊN
======================================================
Một nút "Liên hệ" ở góc phải dưới -> một khung chat có 2 tab:
  - Trợ lý tư vấn (mặc định): bot trả lời ngay, hiện thẻ sản phẩm.   [code của bạn: ChatTuVanService]
  - Nhân viên: chat với người thật, admin trả lời ở menu "Tin nhắn".  [ChatService + bảng ChatPhien/ChatTinNhan]
Bot không hiểu / lỗi thì hiện nút "Chat với nhân viên".

----------------------------------------------------------------
BƯỚC 1. XOÁ phần chat tư vấn cũ (vì đã gộp vào khung mới)
----------------------------------------------------------------
  Xoá 3 file (Solution Explorer -> chuột phải -> Delete):
     Views/Shared/_ChatBox.cshtml
     Content/chatbox.css
     Scripts/chatbox.js
  Trong Views/Shared/_Layout.cshtml, nếu bạn đã dán các dòng sau thì XOÁ đi:
     <link href="~/Content/chatbox.css?v=1" rel="stylesheet" />
     @Html.Partial("_ChatBox")
     <script src="~/Scripts/chatbox.js?v=1"></script>
  (file _Layout.cshtml trong gói này đã đúng sẵn, chép đè là được)

----------------------------------------------------------------
BƯỚC 2. GIỮ NGUYÊN file Services/ChatTuVanService.cs của bạn (không cần sửa gì)
----------------------------------------------------------------

----------------------------------------------------------------
BƯỚC 3. CHÉP ĐÈ các file trong gói này (giữ nguyên thư mục)
----------------------------------------------------------------
  MỚI
    Controllers/TuVanController.cs               <- chính là ChatController CŨ CỦA BẠN, đã đổi tên class
    Controllers/ChatController.cs                <- chat với nhân viên (phía khách)
    Services/ChatService.cs
    Areas/Admin/Controllers/ChatController.cs
    Areas/Admin/Views/Chat/Index.cshtml
    Views/Shared/_ChatWidget.cshtml              <- khung chat gộp 2 tab
    Content/chat.css
    Chat.sql
  SỬA
    Views/Shared/_Layout.cshtml                  (+ chat.css, + @Html.Partial("_ChatWidget"))
    Views/Shared/_AdminLayout.cshtml             (+ chat.css, + menu "Tin nhắn" có số chưa đọc)

  LƯU Ý QUAN TRỌNG: file Controllers/ChatController.cs của bạn và của mình trùng tên.
  Nếu bạn đã lưu code bot vào Controllers/ChatController.cs thì file đó sẽ bị chép đè bằng bản
  "chat với nhân viên" -> không sao, vì code bot nay nằm ở Controllers/TuVanController.cs.

----------------------------------------------------------------
BƯỚC 4. KHAI BÁO VÀO .csproj (project cũ bắt buộc khai báo từng file)
----------------------------------------------------------------
  Cách dễ: Solution Explorer -> bật "Show All Files" -> chuột phải từng file mới -> "Include In Project".
  Hoặc dán vào WebsiteQuanLiDienThoaiDiDong.csproj:

   Trong <ItemGroup> có các dòng <Compile Include=...>:
     <Compile Include="Areas\Admin\Controllers\ChatController.cs" />
     <Compile Include="Controllers\ChatController.cs" />
     <Compile Include="Controllers\TuVanController.cs" />
     <Compile Include="Services\ChatService.cs" />
     <Compile Include="Services\ChatTuVanService.cs" />      (nếu bạn chưa có)

   Trong <ItemGroup> có các dòng <Content Include=...>:
     <Content Include="Areas\Admin\Views\Chat\Index.cshtml" />
     <Content Include="Views\Shared\_ChatWidget.cshtml" />
     <Content Include="Content\chat.css" />

   XOÁ khỏi .csproj các dòng của file đã xoá ở bước 1:
     <Content Include="Content\chatbox.css" />
     <Content Include="Scripts\chatbox.js" />
     <Content Include="Views\Shared\_ChatBox.cshtml" />

----------------------------------------------------------------
BƯỚC 5. TẠO BẢNG: chạy Chat.sql trong SSMS (database QL_DienThoai)
        (quên cũng không sao, lần chat nhân viên đầu tiên web tự tạo bảng)
----------------------------------------------------------------
BƯỚC 6. Build (Ctrl+Shift+B) và chạy.

----------------------------------------------------------------
CÁCH THỬ
----------------------------------------------------------------
  - Trình duyệt A (khách): bấm "Liên hệ" -> hỏi bot "iPhone dưới 30 triệu" -> thấy thẻ sản phẩm.
    Bấm tab "Nhân viên" (hoặc nút "Chat với nhân viên") -> nhập tên -> nhắn tin.
  - Trình duyệt B / cửa sổ ẩn danh: đăng nhập Admin hoặc NhanVien -> menu "Tin nhắn" (/Admin/Chat) -> trả lời.
  - Tài khoản Admin/NhanVien không thấy khung chat khi duyệt web (họ trả lời ở trang Tin nhắn).

GHI CHÚ
  - Chat nhân viên cập nhật bằng polling (2,5 giây/lần khi đang mở tab Nhân viên, 12 giây/lần khi không).
  - Bot không lưu gì trên server; lịch sử bot chỉ nằm trong trình duyệt (sessionStorage) tới khi đóng tab.
  - Khách chưa đăng nhập được nhận ra bằng cookie "chat_tk" (HttpOnly, 90 ngày).
