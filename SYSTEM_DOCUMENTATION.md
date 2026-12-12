# TÀI LIỆU KỸ THUẬT HỆ THỐNG QUẢN LÝ CHẤM CÔNG & ĐIỂM DANH KHUÔN MẶT (ZKFaceAPI & WebApp)

**Phiên bản tài liệu:** 2.0  
**Cập nhật lần cuối:** 12/12/2026  
**Hệ thống:** Backend `ZKFaceAPI` (ASP.NET Core 6.0 Windows Service) & Frontend `webapp-next` (Next.js 16 Static Export)  
**Máy chủ triển khai:** Windows Server (`10.10.100.41` — IIS Reverse Proxy + MySQL Port `3310`)

---

## 1. TỔNG QUAN HỆ THỐNG & KIẾN TRÚC

Hệ thống được xây dựng nhằm quản lý tập trung học sinh, cán bộ, đồng bộ khuôn mặt đa thiết bị (Visible Light) và ghi nhận điểm danh/chấm công thời gian thực trên nhiều máy chấm công **ZKTeco** khác thế hệ, đồng thời đẩy dữ liệu sang hệ thống **EMS** của nhà trường và **Notification Server**.

### 1.1. Sơ đồ Kiến trúc Tổng thể

```mermaid
flowchart LR
    subgraph Devices["Hệ thống 4 Máy Chấm Công ZKTeco"]
        D1["10.10.150.33\nSenseFace 7A (MajorVer=40)\nSN: 2145260600329"]
        D2["10.10.150.35\nSenseFace 7A (MajorVer=40)\nSN: 2145260600334"]
        D3["10.10.150.6\nFaceAI 7A (MajorVer=40)\nSN: 2145260900039"]
        D4["192.168.47.219 (Wi-Fi)\nMB80SL (MajorVer=39)\nSN: 2145251301666"]
    end

    subgraph Server["Windows Server (10.10.100.41)"]
        IIS["IIS Reverse Proxy\n(Port 80/443 -> Web tĩnh & /api)"]
        API["ZKFaceAPI (.NET 6 Service)\nPort 5005\n- REST API (/api/*)\n- ADMS Push (/iclock/*)\n- COM SDK (Port 4370)"]
        DB[("MySQL 8 (Port 3310)\nDatabase: zkface_db")]
    end

    subgraph External["Hệ thống Ngoài & Người dùng"]
        WEB["Trình duyệt Quản trị\n(webapp-next SPA)"]
        EMS["EMS Trường\n(Batch Push 30s)"]
        NOTI["Notification Server\n(Realtime Push)"]
    end

    WEB <-->|HTTPS / JSON| IIS
    IIS <-->|Reverse Proxy| API
    D1 <-->|ADMS HTTP Push + TCP 4370| API
    D2 <-->|ADMS HTTP Push + TCP 4370| API
    D3 <-->|ADMS HTTP Push + TCP 4370| API
    D4 <-->|ADMS HTTP Push + TCP 4370| API
    API <-->|EF Core / Pomelo| DB
    API -->|POST Batch Punches| EMS
    API -->|POST Realtime Alert| NOTI
```

### 1.2. Danh sách Thiết bị Phần cứng đang Vận hành

| STT | Địa chỉ IP | Model | Serial Number (SN) | CommKey | Face Algorithm (`MajorVer`) | Kết nối | Vai trò |
| :-: | :--- | :--- | :--- | :-: | :-: | :--- | :--- |
| 1 | `10.10.150.33` | SenseFace 7A | `2145260600329` | `0` | `40` (Visible Light) | LAN | Cổng chính — Máy đăng ký khuôn mặt chính |
| 2 | `10.10.150.35` | SenseFace 7A | `2145260600334` | `0` | `40` (Visible Light) | LAN | Cổng chính — Máy đăng ký / điểm danh |
| 3 | `10.10.150.6` | FaceAI 7A | `2145260900039` | `535484` | `40` (Visible Light) | LAN | Khu vực bổ sung |
| 4 | `192.168.47.219` | MB80SL | `2145251301666` | `0` | `39` (Visible Light cũ) | Wi-Fi | Khu vực riêng (giới hạn ~3.000 mặt / 10.000 user) |

### 1.3. Cơ chế Đồng bộ Khuôn mặt Đa Thế hệ (Đăng ký 1 lần → Quét được cả 4 máy)

Do ZKTeco Standalone COM SDK (`zkemkeeper.dll` cổng 4370) không hỗ trợ nạp template khuôn mặt Visible Light thế hệ mới (`SetUserFaceStr` trả lỗi `-103`), đồng thời máy đời mới (`MajorVer=40`) và máy đời cũ (`MajorVer=39`) **không tương thích nhị phân `BIODATA`** (đẩy chéo gây lỗi `Return=-30`), hệ thống áp dụng cơ chế cầu nối **ADMS Push Protocol**:

1. **Handshake ADMS (`GET /iclock/cdata`):** Server cấp cờ `TransFlag=110111101111` cùng `BioPhotoFun=1`, `BioDataFun=1` để máy `.33`, `.35`, `.6` tự động đẩy lên cả **vector `BIODATA` (`v40`)** lẫn **ảnh chân dung `BIOPHOTO` (JPG)** ngay khi đăng ký khuôn mặt.
2. **Phân luồng tự động (`POST /iclock/cdata`):**
   - **Với 3 máy `MajorVer=40` (`.33`, `.35`, `.6`):** Tự động lưu cache (`biodata_cache.txt` tách khóa theo `_v40`) và phát tán `DATA UPDATE BIODATA` siêu nhẹ (~849 byte) sang 2 máy `v40` còn lại trong 1–2 giây.
   - **Với máy cũ `MajorVer=39` (`.219`):** Chặn tuyệt đối không đẩy `BIODATA v40` sang `.219` (và chặn `.219` phát tán ngược `v39`/`USER` lên 3 máy mới). Thay vào đó, Server tự động bắt ảnh JPG `BIOPHOTO` từ `.33`/`.35`/`.6` và xếp hàng lệnh `DATA UPDATE biophoto` sang `2145251301666` để `.219` tự trích xuất vector `MajorVer=39` cục bộ.
3. **Hàng đợi 1 lệnh / lần poll (`GET /iclock/getrequest`):** Trả lần lượt **1 lệnh/lượt** với ID số nguyên 8 chữ số tăng dần (`NextCommandId()`) giúp tránh mất lệnh trên firmware `SenseFace 7A`.

---

## 2. TÀI LIỆU BACKEND (`ZKFaceAPI`)

### 2.1. Công nghệ & Môi trường

| Thành phần | Phiên bản / Chi tiết |
| :--- | :--- |
| **Framework** | ASP.NET Core 6.0 (`net6.0-windows`, `PlatformTarget: x64`) |
| **Hosting** | Windows Service (`Microsoft.Extensions.Hosting.WindowsServices 6.0.0`) chạy Kestrel tại `http://0.0.0.0:5005` |
| **ORM & Database** | Entity Framework Core 6 + `Pomelo.EntityFrameworkCore.MySql 6.0.3` (MySQL 8.0) |
| **Biometric SDK** | `Interop.zkemkeeper.dll` (COM SDK giao tiếp TCP cổng 4370) + Giao thức HTTP ADMS Push (`/iclock/*`) |
| **Tối ưu HTTP** | `ResponseCompression`, CORS `AllowAll`, `MaxRequestBodySize = 30 MB` (nhận ảnh Base64), `IMemoryCache` |

### 2.2. Cấu trúc Thư mục Backend

```text
ZKFaceAPI/
├── Program.cs                        # Khởi tạo DI, Windows Service, MySQL, Middleware log, Kestrel :5005
├── appsettings.json                  # Cấu hình MySQL, EMS URL/Key, danh sách ZKDevices
├── ZKFaceAPI.csproj                  # Cấu hình biên dịch x64 self-contained
├── libs/
│   └── Interop.zkemkeeper.dll        # Wrapper COM SDK ZKTeco
├── Data/
│   └── AppDbContext.cs               # EF Core DbContext & cấu hình Index các bảng MySQL
├── Models/
│   ├── UserEntity.cs                 # Bảng `users` (Học sinh & tài khoản chung)
│   ├── EmployeeEntity.cs             # Bảng `employees` (Cán bộ / Giảng viên / Bảo vệ / Tạp vụ)
│   ├── AttendanceRecordEntity.cs     # Bảng `attendance_records` (Lịch sử điểm danh)
│   ├── EmployeeTimesheetEntity.cs    # Bảng `employee_timesheets` (Bảng chấm công tổng hợp ngày)
│   ├── SyncHistoryEntity.cs          # Bảng `sync_history` (Nhật ký đồng bộ xuống thiết bị)
│   ├── DeviceStatusDto.cs            # DTO trạng thái thiết bị
│   └── ZKDeviceConfig.cs             # Model cấu hình IP/Port/CommKey thiết bị
├── Services/
│   ├── ZKService.cs                  # Trình quản lý đa thiết bị (Singleton, lock không chặn I/O)
│   ├── ZKConnection.cs               # Kết nối đơn thiết bị COM SDK (TCP 4370, Batch/Verify tối ưu)
│   ├── ADMSQueueService.cs           # Hàng đợi lệnh ADMS theo SN, bộ đếm ID 8 số, cache BIODATA theo MajorVer
│   ├── AttendancePollingService.cs   # BackgroundService tự động kết nối lại TCP 4370 mỗi 30 giây khi mất kết nối
│   ├── AttendanceNotificationService.cs # Xử lý điểm danh realtime -> tính công cán bộ + đẩy Noti + đưa vào hàng đợi EMS
│   ├── EmsPunchQueueService.cs       # BackgroundService gom batch (tối đa 5.000 dòng / 30s) đẩy sang EMS
│   └── FaceSyncBackgroundService.cs  # (Đã tắt trong Program.cs để tránh COM SDK cũ làm treo thiết bị)
└── Controllers/
    ├── AuthController.cs             # Đăng nhập quản trị (/api/auth)
    ├── DeviceController.cs           # Trạng thái, kết nối, chẩn đoán, mở khóa thiết bị (/api/device)
    ├── StudentsController.cs         # CRUD Học sinh, batch import, upload ảnh mặt (/api/students)
    ├── EmployeesController.cs        # CRUD Cán bộ, phòng ban, đồng bộ cán bộ (/api/employees)
    ├── UsersController.cs            # Đồng bộ user xuống máy (sync-batch), lịch sử sync (/api/users)
    ├── FaceController.cs             # Quản lý khuôn mặt, ADMS push-photo, resync-pin, adms-status (/api/face)
    ├── LogsController.cs             # Truy vấn lịch sử điểm danh theo ngày / tháng (/api/logs)
    ├── TimesheetController.cs        # Bảng chấm công cán bộ ngày/tháng, tính lại công (/api/timesheet)
    └── IclockController.cs           # Giao thức ZKTeco Push ADMS (/iclock/cdata, getrequest, devicecmd, querydata)
```

### 2.3. Kiến trúc các Service Cốt lõi

1. **`ZKService` & `ZKConnection` (Quản lý COM SDK An toàn & Chống Treo):**
   - `ZKService._lock` **chỉ giữ trong < 1ms** để sao chép danh sách `_connections` (không bao giờ ôm lock trong khi gọi mạng/COM), giúp `/api/device/all-status` luôn phản hồi tức thì.
   - `SetUsersBatchWithResult` tối ưu tốc độ:
     - Ưu tiên máy LAN (`10.10.150.*`) làm máy chính với **timeout cứng 20 giây** (tránh lỗi IIS `502 Bad Gateway` đứng ở 10%); các máy phụ (như Wi-Fi `.219`) được đẩy song song chạy ngầm + hàng đợi ADMS.
     - Với lô `<= 10` user: bỏ qua `BeginBatchUpdate`, ghi trực tiếp `SSR_SetUserInfo` (~0,3 giây).
     - Với lô `<= 50` user: xác minh từng PIN bằng `SSR_GetUserInfo` thay vì gọi `ReadAllUserID` đọc lại toàn bộ 7.500 user.
   - Hỗ trợ đầy đủ phân quyền ZKTeco: `0` (User thường), `6` (Quản lý — 4 mục menu), `14` (Super Admin — toàn quyền menu).
2. **`ADMSQueueService` (Hàng đợi Lệnh & Cache Đa Phiên bản):**
   - Quản lý `ConcurrentQueue<string>` riêng cho từng Serial Number (SN).
   - Lưu đĩa `biodata_cache.txt` với khóa `{pin}_{type}_{no}_{index}_v{majorVer}`.
   - Khóa cứng `_deviceMajorVer["2145251301666"] = "39"` để bảo vệ tuyệt đối máy `.219` không nhận nhầm gói `v40`.
   - `NextCommandId()` sinh mã lệnh dương 32-bit (8 chữ số) tăng dần an toàn đa luồng.
3. **`AttendanceNotificationService` & `EmsPunchQueueService`:**
   - Khi có bản ghi chấm công mới (từ ADMS `ATTLOG` hoặc sự kiện realtime COM SDK), tự động lưu vào `attendance_records`, cập nhật bảng công `employee_timesheets` nếu là cán bộ (hỗ trợ ca `Standard`, `BaoVe`, `TapVu`), gửi thông báo đẩy sang Notification Server, và đưa vào hàng đợi `EmsPunchQueueService` (tự động flush theo batch tối đa 5.000 bản ghi mỗi 30 giây, tự retry nếu lỗi mạng).

### 2.4. Thiết kế Cơ sở dữ liệu MySQL (`zkface_db`)

| Tên bảng | Khóa chính & Chỉ mục (Index) | Các cột chính | Mục đích |
| :--- | :--- | :--- | :--- |
| **`users`** | PK: `id` (`VARCHAR(50)`), Unique Index: `pin` | `pin`, `name`, `role`, `mssv`, `class_name`, `dob`, `privilege`, `password`, `card_number`, `enabled`, `face_photo` (`LONGTEXT`), `has_face`, `synced`, `sync_status`, `sync_error`, `device_id`, `last_sync_time`, `created_at`, `updated_at` | Lưu danh sách học sinh & trạng thái đồng bộ/khuôn mặt |
| **`employees`** | PK: `id` (`INT AI`), Index: `pin`, `department` | `pin`, `name`, `department`, `title`, `schedule_type`, `privilege`, `card_number`, `enabled`, `created_at` | Danh sách cán bộ, giảng viên, bảo vệ, tạp vụ |
| **`attendance_records`** | PK: `id` (`BIGINT AI`), Unique: `(pin, timestamp, device_ip)`, Index: `pin`, `timestamp` | `pin`, `timestamp`, `in_out_mode`, `verify_mode`, `device_ip` | Toàn bộ lịch sử quét khuôn mặt/thẻ của học sinh & cán bộ |
| **`employee_timesheets`** | PK: `id` (`INT AI`), Unique: `(employee_id, work_date)`, Index: `work_date`, `pin` | `employee_id`, `pin`, `name`, `department`, `work_date`, `punches` (JSON), `check_in`, `check_out`, `work_units`, `late_minutes`, `early_minutes`, `status`, `note` | Bảng tổng hợp chấm công theo ngày của cán bộ |
| **`sync_history`** | PK: `id` (`BIGINT AI`), Index: `pin`, `device_id`, `created_at` | `pin`, `user_name`, `device_id`, `status`, `error_code`, `sdk_message`, `created_at` | Lịch sử các lần đồng bộ dữ liệu xuống thiết bị |

### 2.5. Danh mục API Endpoints (REST & ADMS)

#### A. Xác thực & Thiết bị (`/api/auth`, `/api/device`)
| Method | Endpoint | Mô tả |
| :---: | :--- | :--- |
| `POST` | `/api/auth/login` | Đăng nhập quản trị hệ thống |
| `GET` | `/api/device/status` | Kiểm tra có ít nhất 1 thiết bị kết nối (TCP hoặc ADMS) |
| `GET` | `/api/device/all-status` | Danh sách trạng thái 4 thiết bị (tự báo Online nếu máy kết nối ADMS dù rớt TCP 4370) |
| `POST` | `/api/device/connect` | Kết nối thủ công TCP/IP tới 1 máy ZKTeco |
| `POST` | `/api/device/disconnect` | Ngắt toàn bộ kết nối TCP |
| `GET` | `/api/device/info` | Thông tin chi tiết firmware, serial, dung lượng thiết bị |
| `GET` | `/api/device/diagnose-face` | Chẩn đoán phiên bản thuật toán khuôn mặt trên từng máy |
| `GET` / `POST` | `/api/device/time`, `/api/device/sync-time` | Đọc và đồng bộ giờ hệ thống xuống các máy chấm công |
| `POST` | `/api/device/restart` | Khởi động lại thiết bị |
| `POST` | `/api/device/unlock` | Mở khóa cửa / điều khiển relay |

#### B. Quản lý Học sinh, Cán bộ & Đồng bộ (`/api/students`, `/api/employees`, `/api/users`)
| Method | Endpoint | Mô tả |
| :---: | :--- | :--- |
| `GET` | `/api/students` | Lấy danh sách toàn bộ học sinh (cache RAM 60s, không trả `facePhoto` Base64 để tối ưu băng thông) |
| `GET` | `/api/students/sync` | Bản rút gọn (`pin`, `mssv`, `name`) cho ứng dụng di động/Flutter |
| `POST` | `/api/students` | Tạo mới / cập nhật 1 học sinh |
| `POST` | `/api/students/batch` | Import hàng loạt học sinh từ Excel |
| `POST` | `/api/students/batch-update` | Cập nhật hàng loạt thông tin học sinh |
| `DELETE` | `/api/students/{id}` | Xóa học sinh khỏi MySQL và các máy chấm công |
| `POST` | `/api/students/face`, `/api/students/batch-face` | Nạp ảnh khuôn mặt JPG qua ADMS `biophoto` |
| `POST` | `/api/students/import-from-device` | Kéo danh sách user từ thiết bị về MySQL |
| `GET`/`POST`/`PUT`/`DELETE` | `/api/employees`, `/api/employees/{id}` | Quản lý Cán bộ & danh sách phòng ban (`/departments`) |
| `POST` | `/api/employees/sync-devices` | Đẩy toàn bộ danh sách cán bộ xuống thiết bị |
| `POST` | `/api/users/sync-batch` | **Đồng bộ lô user** (từ Web xuống máy LAN + đẩy ngầm máy phụ + xếp hàng ADMS `userinfo`/`biophoto` + lưu `sync_history`) |
| `GET` | `/api/users/sync-history` | Xem lịch sử các lượt đồng bộ |

#### C. Quản lý Khuôn mặt & ADMS (`/api/face`, `/iclock`)
| Method | Endpoint | Mô tả |
| :---: | :--- | :--- |
| `GET` | `/api/face/adms-status` | Theo dõi trạng thái online, `MajorVer`, số lệnh `pendingCommands` và `cachedBiodata` của từng máy |
| `POST` | `/api/face/push-photo?sn=...&deleteFirst=true` | Đẩy ảnh JPG (`DATA UPDATE biophoto`) xuống **đúng 1 máy theo SN** (tùy chọn xóa mặt lỗi trước bằng `DATA DELETE biodata`) |
| `POST` | `/api/face/sync-all` | Đồng bộ chéo khuôn mặt qua ADMS `DATA QUERY` |
| `POST` | `/api/face/push-cached-faces` | Đẩy lại toàn bộ khuôn mặt từ cache xuống 1 máy theo đúng `MajorVer` |
| `POST` | `/api/face/resync-pin` | Đồng bộ lại đích danh danh sách PIN (hỗ trợ `deleteFirst=true` và `majorVer=39/40`) |
| `POST` | `/api/face/remote-enroll` | Gửi lệnh kích hoạt camera đăng ký mặt từ xa (`ENROLL_BIO`) |
| `GET` / `POST` | `/iclock/cdata` | Handshake cấu hình (`GET`) & tiếp nhận `ATTLOG`, `OPERLOG`, `BIODATA`, `BIOPHOTO`, `USER` (`POST`) |
| `GET` | `/iclock/getrequest` | Thiết bị poll lấy lệnh từ hàng đợi ADMS (1 lệnh/lượt) |
| `POST` | `/iclock/devicecmd` | Thiết bị trả về kết quả thực thi lệnh (`ID=...&Return=...`) |
| `POST` | `/iclock/querydata` | Thiết bị trả về kết quả truy vấn `DATA QUERY` |

#### D. Nhật ký Điểm danh & Bảng công (`/api/logs`, `/api/timesheet`)
| Method | Endpoint | Mô tả |
| :---: | :--- | :--- |
| `GET` | `/api/logs?date=YYYY-MM-DD` | Lấy toàn bộ lịch sử điểm danh của **1 ngày cụ thể** từ MySQL (lọc trùng cùng giây) |
| `GET` | `/api/logs?month=YYYY-MM` | Lấy toàn bộ lịch sử điểm danh của **cả tháng** từ MySQL (không giới hạn 5.000 dòng) |
| `GET` | `/api/logs?date=all` | Lấy 5.000 bản ghi mới nhất (truyền thêm `&limit=all` để lấy toàn bộ) |
| `GET` | `/api/timesheet/daily` | Bảng chấm công cán bộ theo ngày |
| `GET` | `/api/timesheet/monthly` | Bảng chấm công tổng hợp cán bộ theo tháng |
| `POST` | `/api/timesheet/recalculate` | Tính toán lại công cán bộ theo quy tắc ca (`Standard`, `BaoVe`, `TapVu`) |

### 2.6. Cấu hình `appsettings.json`

```json
{
  "ConnectionStrings": {
    "MySql": "Server=127.0.0.1;Port=3310;Database=zkface_db;User Id=zkface_user;Password=<MAT_KHAU>;CharSet=utf8mb4;"
  },
  "EMS": {
    "PunchesUrl": "https://ems.viendong.edu.vn/api/attendance-device/punches",
    "DeviceKey": "<EMS_DEVICE_KEY>",
    "DeviceName": "cong-chinh"
  },
  "ZKDevices": [
    { "IP": "10.10.150.33",   "Port": 4370, "CommKey": 0,      "MachineNumber": 1 },
    { "IP": "10.10.150.35",   "Port": 4370, "CommKey": 0,      "MachineNumber": 1 },
    { "IP": "10.10.150.6",    "Port": 4370, "CommKey": 535484, "MachineNumber": 1 },
    { "IP": "192.168.47.219", "Port": 4370, "CommKey": 0,      "MachineNumber": 1 }
  ]
}
```

---

## 3. TÀI LIỆU FRONTEND (`webapp-next`)

### 3.1. Công nghệ & Thư viện

| Thành phần | Phiên bản / Chi tiết |
| :--- | :--- |
| **Framework** | Next.js `16.2.12` (App Router, Turbopack, Static Export ra thư mục `out/`) |
| **UI Library** | React `19.2.4` + CSS Variables (Giao diện tối/sáng hiện đại) |
| **Biểu tượng** | `lucide-react ^1.28.0` |
| **Xử lý Excel** | `xlsx ^0.18.5` (SheetJS — Import & Export `.xlsx` trực tiếp trên trình duyệt) |

### 3.2. Cấu trúc Thư mục Frontend

```text
webapp-next/
├── package.json
├── next.config.mjs                 # Cấu hình `output: 'export'` xuất HTML/JS/CSS tĩnh cho IIS
├── lib/
│   └── api.js                      # Smart API Client + Session Manager (localStorage)
├── app/
│   ├── layout.js                   # Root layout & font tiếng Việt
│   ├── globals.css                 # Hệ thống style toàn cục, biến màu, bảng, modal, badge
│   ├── login/
│   │   └── page.js                 # Trang đăng nhập quản trị
│   └── page.js                     # Ứng dụng chính (SPA đa tab: Học sinh, Cán bộ, Điểm danh, Thiết bị, Ảnh mặt)
└── components/
    ├── Sidebar.jsx                 # Thanh điều hướng trái + hiển thị trạng thái Online/Ngoại tuyến & đăng xuất
    ├── Topbar.jsx                  # Thanh tiêu đề trên cùng
    ├── EmployeesView.jsx           # Giao diện quản lý Cán bộ & Bảng chấm công theo ngày/tháng
    ├── ModalUser.jsx               # Modal thêm/sửa Học sinh (có phân quyền 0 / 6 / 14)
    ├── ModalQuickAddUser.jsx       # Modal thêm nhanh người dùng
    ├── ModalExcelPreview.jsx       # Modal xem trước & xác nhận dữ liệu Import từ Excel
    ├── ModalSyncHistory.jsx        # Modal xem lịch sử đồng bộ thiết bị
    └── ToastContainer.jsx          # Hệ thống thông báo nổi (Toast)
```

### 3.3. Cơ chế Kết nối API Thông minh (`lib/api.js`)

- **Môi trường phát triển (`npm run dev`, cổng `3000`):** Tự động trỏ về `http://localhost:5005/api`.
- **Môi trường triển khai (IIS trên mọi cổng `80`, `443`, `810`...):** Tự động sử dụng `${window.location.origin}/api`, không cần cấu hình cứng IP hay tên miền khi đổi domain (`faceid.manhdung.dev` hoặc `10.10.100.41`).
- Tự động đính kèm `Authorization: Bearer <token>` từ `localStorage` (`zk_token`, `zk_user`) cho mọi request `GET`, `POST`, `PUT`, `DELETE`.

### 3.4. Các Phân hệ Chức năng Chính trên Giao diện

1. **Quản lý Học sinh (`users`):**
   - Tìm kiếm tức thì theo Mã PIN, Họ tên, MSSV, Lớp; lọc theo trạng thái đồng bộ (`Pending` / `Success` / `Failed`) và trạng thái khuôn mặt (`Đã có` / `Chưa có`).
   - Thêm / Sửa thông tin học sinh với dropdown phân quyền chuẩn thiết bị (`Người dùng thường - 0`, `Quản lý - 6`, `Super Admin - 14`).
   - **Nhập/Xuất Excel:** Hỗ trợ xem trước dữ liệu (`ModalExcelPreview`) trước khi lưu vào MySQL.
   - **Đồng bộ xuống thiết bị (`Sync Batch`):** Chia nhỏ theo lô `CHUNK_SIZE = 10` user/request gọi `POST /api/users/sync-batch`, hiển thị thanh tiến trình từ `10% → 100%`.
2. **Quản lý Cán bộ & Bảng công (`EmployeesView.jsx`):**
   - Quản lý nhân sự theo phòng ban, phân loại ca làm việc (`Standard`, `BaoVe`, `TapVu`), đồng bộ xuống máy chấm công.
   - Xem & xuất bảng công ngày / tháng, hỗ trợ bấm tính lại công (`/api/timesheet/recalculate`).
3. **Nhật ký Chấm công & Điểm danh (`logs`):**
   - **Lọc theo ngày tự động:** Chọn ngày trong ô `Lọc ngày` lập tức gọi `GET /api/logs?date=YYYY-MM-DD` từ MySQL (< 50ms), hỗ trợ lọc theo ca (**Tất cả**, **Ca Sáng ≤ 11h00**, **Ca Chiều ≥ 11h45**).
   - **Xuất Excel Ngày:** Tự động tải dữ liệu ngày từ MySQL nếu bảng đang trống, xuất file chuẩn Việt Nam `Nhat_Ky_Diem_Danh_DD-MM-YYYY.xlsx`.
   - **Xuất Excel Tháng:** Bộ chọn 100% tiếng Việt (**`Tháng 1` → `Tháng 12` / `Năm 2025` → `Năm 2028`**), gọi `GET /api/logs?month=YYYY-MM`, dùng `Map` tra cứu $O(1)$ giúp xuất 50.000–60.000 dòng mượt mà không treo trình duyệt, lưu file `Nhat_Ky_Diem_Danh_Thang_MM-YYYY.xlsx`.
4. **Quản lý Thiết bị (`device`):**
   - Hiển thị trạng thái Online/Offline của cả 4 máy chấm công (hợp nhất trạng thái TCP 4370 và Cloud ADMS), cho phép kết nối thủ công, đồng bộ giờ, đồng bộ chéo khuôn mặt và kiểm tra cấu hình.

---

## 4. HƯỚNG DẪN BUILD, TRIỂN KHAI (DEPLOY) & VẬN HÀNH

### 4.1. Biên dịch (Build) trên Máy Phát triển

**1. Build Backend (`ZKFaceAPI.dll`):**
```powershell
cd "d:\Workspace\Standalone SDK\ZKFaceAPI"
D:\dotnet\dotnet.exe publish -c Release -r win-x64 --self-contained true -o "bin\Release\net6.0-windows\win-x64"
```
*File đầu ra cần copy lên Server:* `bin\Release\net6.0-windows\win-x64\ZKFaceAPI.dll` (hoặc toàn bộ thư mục publish khi triển khai mới).

**2. Build Frontend (`webapp-next/out`):**
```powershell
cd "d:\Workspace\Standalone SDK\ZKFaceAPI\webapp-next"
npm run build
```
*Thư mục đầu ra cần copy lên IIS Server:* `webapp-next\out\`

### 4.2. Cập nhật lên Server (`10.10.100.41`)

**1. Cập nhật Backend (`C:\inetpub\zkfaceapi`):**
```powershell
Stop-Service ZKFaceAPI -Force -ErrorAction SilentlyContinue
taskkill /F /IM ZKFaceAPI.exe /T 2>$null
# Copy đè ZKFaceAPI.dll vào C:\inetpub\zkfaceapi\ZKFaceAPI.dll
Start-Service ZKFaceAPI
```

**2. Cập nhật Frontend (IIS Web tĩnh):**
- Copy toàn bộ nội dung trong thư mục `webapp-next\out\` đè vào thư mục gốc của trang web trên IIS.
- Nhấn `Ctrl + F5` trên trình duyệt để xóa cache cũ.

### 4.3. Giám sát & Xử lý Sự cố Thường gặp

| Tình huống | Nguyên nhân / Cách kiểm tra | Cách xử lý nhanh |
| :--- | :--- | :--- |
| **Kiểm tra hàng đợi đồng bộ ADMS** | Mở `http://10.10.100.41:5005/api/face/adms-status` | Xem `online`, `majorVer` và `pendingCommands` của từng máy |
| **Máy `.219` có icon mặt nhưng quét báo chưa đăng ký** | Template `v39` bị rỗng do dữ liệu cũ | Dùng `push_missing_to_219.ps1` gọi `/api/face/push-photo?sn=2145251301666&deleteFirst=true` để xóa mặt lỗi & nạp lại ảnh JPG |
| **Tên học sinh trên máy bị `???`** | Tên đưa xuống máy có dấu tiếng Việt/Unicode hoặc ký tự lạ | Luôn lưu tên không dấu ASCII khi đẩy xuống máy (hàm `RemoveDiacritics` trong `ZKConnection.cs` đã xử lý tự động) |
| **Không Remote Desktop (RDP) được vào Server `10.10.100.41` dù ping vẫn thông** | Dịch vụ `TermService` bị treo | Chạy từ xa trên máy trạm:<br>`net use \\10.10.100.41\IPC$ /user:10.10.100.41\Administrator *`<br>`sc.exe \\10.10.100.41 stop UmRdpService` → `stop TermService` → `start TermService` → `start UmRdpService` |
| **Xem nhật ký hoạt động API & ADMS** | File log `C:\inetpub\zkfaceapi\api_requests.log` | Dùng `Get-Content C:\inetpub\zkfaceapi\api_requests.log -Tail 50 -Wait` trên PowerShell Server |

---
*Tài liệu này phản ánh chính xác cấu trúc mã nguồn và hạ tầng vận hành hiện tại của hệ thống ZKFaceAPI & WebApp.*
