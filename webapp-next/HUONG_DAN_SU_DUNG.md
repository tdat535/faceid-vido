# 📋 Hướng dẫn Sử dụng Webapp Quản lý Điểm danh ZKTeco

> Webapp này dùng để quản lý danh sách sinh viên, đồng bộ dữ liệu xuống máy quét khuôn mặt ZKTeco và tra cứu nhật ký điểm danh.

---

## 🗂️ Mục lục

1. [Đăng nhập](#1-đăng-nhập)
2. [Tổng quan Dashboard](#2-tổng-quan-dashboard)
3. [Thêm người dùng mới](#3-thêm-người-dùng-mới)
4. [Tìm kiếm và Lọc danh sách](#4-tìm-kiếm-và-lọc-danh-sách)
5. [Đồng bộ dữ liệu xuống máy ZKTeco](#5-đồng-bộ-dữ-liệu-xuống-máy-zkteco)
6. [Xuất danh sách ra Excel](#6-xuất-danh-sách-ra-excel)
7. [Nhật ký điểm danh — Lọc theo ngày](#7-nhật-ký-điểm-danh--lọc-theo-ngày)

---

## 1. Đăng nhập

1. Mở trình duyệt, truy cập địa chỉ webapp (ví dụ: `http://192.168.1.100` hoặc `http://localhost:3000`).
2. Nhập **Tên đăng nhập** và **Mật khẩu** do quản trị viên cấp.
3. Nhấn **Đăng nhập**.

> ⚠️ Nếu quên mật khẩu, liên hệ quản trị viên hệ thống.

---

## 2. Tổng quan Dashboard

Sau khi đăng nhập, màn hình **Dashboard** hiển thị 4 thẻ thống kê nhanh:

| Thẻ | Ý nghĩa |
|-----|---------|
| 👥 Tổng người dùng | Tổng số sinh viên/nhân viên trong database |
| 📷 Đã có ảnh khuôn mặt | Số người đã đăng ký ảnh khuôn mặt |
| 🖥️ Trạng thái thiết bị | Online / Offline — kết nối máy ZKTeco |
| 🔄 Chờ đồng bộ | Số người chưa được nạp xuống máy quét |

**Thao tác nhanh** ở phía dưới cho phép chuyển sang các chức năng phổ biến chỉ với một cú nhấp.

---

## 3. Thêm người dùng mới

### 3a. Thêm thủ công (từng người)

1. Vào menu **Quản lý Người dùng** (sidebar bên trái).
2. Nhấn nút **➕ Thêm thủ công** ở góc trên bên phải.
3. Điền thông tin vào form:
   - **Mã PIN** — tự động gợi ý, có thể chỉnh sửa.
   - **Họ và Tên** *(bắt buộc)*
   - **MSSV** — mã số sinh viên
   - **Lớp** — tên lớp học
   - **Ngày sinh** — định dạng `YYYY-MM-DD`
4. Nhấn **Lưu**.

> 💡 Mã PIN phải là số duy nhất, không trùng với người dùng khác.

### 3b. Import hàng loạt từ file Excel

1. Vào menu **Quản lý Người dùng**.
2. Nhấn **📊 Import Excel**.
3. Chọn file `.xlsx` từ máy tính.
   File cần có các cột: `Họ và Tên`, `MSSV`, `Lớp`, `Ngày sinh`.
4. Webapp hiển thị **preview** danh sách — kiểm tra dữ liệu.
5. Nhấn **✅ Xác nhận Import** để lưu vào database.

> ⚠️ Webapp sẽ tự động sinh Mã PIN theo quy tắc bỏ đuôi 6 số. Kiểm tra kỹ trước khi xác nhận.

---

## 4. Tìm kiếm và Lọc danh sách

Ở trang **Quản lý Người dùng**, phía trên bảng danh sách có thanh công cụ:

### Tìm kiếm

- Gõ tên, MSSV hoặc Mã PIN vào **ô tìm kiếm** 🔍.
- Kết quả lọc theo thời gian thực (không cần nhấn Enter).

### Lọc theo trạng thái

Dùng bộ lọc thả xuống để lọc:

| Tùy chọn | Hiển thị |
|----------|---------|
| Tất cả | Toàn bộ danh sách |
| Đã đồng bộ | Chỉ người dùng đã sync thành công xuống máy |
| Chưa đồng bộ | Người dùng đang chờ hoặc sync thất bại |
| Đã có khuôn mặt | Người dùng đã đăng ký ảnh |

### Lọc theo lớp

Chọn tên lớp từ bộ lọc **Lớp** để chỉ xem sinh viên của lớp đó.

---

## 5. Đồng bộ dữ liệu xuống máy ZKTeco

> Bước này nạp danh sách sinh viên từ database xuống máy quét khuôn mặt ZKTeco để máy nhận diện được.

### Bước 1 — Kết nối thiết bị

1. Vào menu **Cấu hình Thiết bị ZKTeco**.
2. Kiểm tra thông tin:
   - **IP**: địa chỉ IP của máy ZKTeco (ví dụ: `192.168.1.201`)
   - **Port**: mặc định `4370`
3. Nhấn **🔌 Kết nối** — chờ trạng thái chuyển sang **Online** ✅.

### Bước 2 — Thực hiện đồng bộ

1. Vào menu **Đồng bộ Dữ liệu**.
2. Chọn chế độ đồng bộ:

| Nút | Chức năng |
|-----|-----------|
| 🔄 Sync User Mới | Chỉ nạp những người chưa được đồng bộ |
| 🔄 Sync Toàn bộ | Nạp lại toàn bộ danh sách |
| ♻️ Reset & Sync | Xóa toàn bộ user trên máy rồi nạp lại từ đầu |

3. Theo dõi tiến trình — mỗi người dùng sẽ hiển thị trạng thái **Success** hoặc **Failed**.
4. Khi hoàn tất, cột **Trạng thái Sync** ở trang Quản lý Người dùng sẽ cập nhật.

> ⚠️ Không tắt trang web trong quá trình đồng bộ.

---

## 6. Xuất danh sách ra Excel

### Xuất danh sách người dùng

1. Vào menu **Quản lý Người dùng**.
2. *(Tùy chọn)* Dùng tìm kiếm/bộ lọc để lọc danh sách muốn xuất.
3. Nhấn **⬇️ Xuất Excel** ở góc trên bên phải.
4. File `.xlsx` tải về tự động với tên: `Danh_Sach_Nguoi_Dung_YYYY-MM-DD.xlsx`

File Excel bao gồm các cột: STT | Mã PIN | Họ và Tên | MSSV | Lớp | Ngành | Chức vụ | Khuôn mặt | Trạng thái Sync

### Xuất nhật ký điểm danh

1. Vào menu **Nhật ký Điểm danh**.
2. *(Tùy chọn)* Lọc theo ngày (xem mục 7 bên dưới).
3. Nhấn **⬇️ Xuất File Excel**.
4. File tải về: `Nhat_Ky_Diem_Danh_YYYY-MM-DD.xlsx` (nếu lọc theo ngày) hoặc `Nhat_Ky_Diem_Danh.xlsx` (toàn bộ).

File bao gồm: Mã PIN | MSSV | Họ Tên | Lớp | Ngày sinh | Ngày | Giờ | Phương thức | Trạng thái

---

## 7. Nhật ký Điểm danh — Lọc theo ngày

1. Vào menu **Nhật ký Điểm danh** trên sidebar.
2. Nhấn **🔄 Tải dữ liệu từ ZKTeco** để lấy bản ghi mới nhất.
   *(Yêu cầu máy ZKTeco đang kết nối)*
3. Bảng hiển thị toàn bộ lịch sử với các cột:
   - **Thời gian** — giờ và ngày quét
   - **Mã PIN** — mã định danh trên máy
   - **MSSV** — mã số sinh viên
   - **Tên người dùng**
   - **Lớp**
   - **Ngày sinh**
   - **Phương thức** — Khuôn mặt / Vân tay / Thẻ từ
   - **Trạng thái** — Vào / Ra

### Lọc theo ngày cụ thể

1. Nhấn vào ô **Lọc ngày** 📅 ở góc trên bên phải bảng.
2. Chọn ngày muốn xem.
3. Bảng tự động chỉ hiển thị bản ghi của ngày đó.
4. Nhấn **✕** bên cạnh ô ngày để xóa bộ lọc, quay về xem toàn bộ.

> 💡 Lọc ngày xong nhấn **Xuất File Excel** để xuất riêng nhật ký của ngày đó.

---

## ❓ Câu hỏi thường gặp

**Q: Đồng bộ xong nhưng máy ZKTeco không nhận diện được sinh viên?**
A: Kiểm tra cột **Khuôn mặt** — nếu hiển thị *Chưa có*, cần đăng ký ảnh khuôn mặt tại menu **Khuôn mặt** trước khi đồng bộ.

**Q: Bản ghi điểm danh hiển thị "Không xác định" ở cột Tên?**
A: Mã PIN trong log không khớp với ai trong database. Kiểm tra lại dữ liệu hoặc liên hệ quản trị viên.

**Q: Import Excel bị lỗi?**
A: Đảm bảo file Excel có header đúng tên cột và không để ô trống ở cột **Họ và Tên**.

---

*Cập nhật lần cuối: 2026-09-04*
