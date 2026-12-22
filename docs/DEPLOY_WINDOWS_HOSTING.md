# Hướng dẫn Deploy VNC HRMS lên Windows Shared Hosting (MonsterASP / SmarterASP) cho tên miền `vnchrms.site`

Kiến trúc deploy này gộp **React SPA (`frontend/dist`)** vào thư mục `wwwroot/` của **ASP.NET Core 8** để chạy **chung 1 tên miền `https://vnchrms.site`**. Nhờ đó:
- Tránh hoàn toàn lỗi CORS và Cookie (`SameSite=Strict` trong `AuthController`).
- SignalR (`/hubs/procedure-sessions`) và toàn bộ API (`/api/*`) chạy trực tiếp không cần cấu hình thêm Reverse Proxy.
- Chỉ cần upload **1 gói duy nhất** lên hosting.

---

## Bước 1: Tạo Website & SQL Server trên MonsterASP (hoặc SmarterASP)

1. Đăng ký/đăng nhập **MonsterASP.NET** (có gói Free hỗ trợ .NET 8 + SQL Server) hoặc **SmarterASP.NET**.
2. Tạo một **Website** mới:
   - Chọn runtime: **.NET 8.0** (In-Process).
   - Bật **WebSockets** (nếu control panel có mục bật/tắt WebSocket).
3. Tạo một **MS SQL Server Database** mới trong control panel.
4. Ghi lại các thông tin Database:
   - `Server` (ví dụ: `db12345.public.databaseasp.net`)
   - `Database` (ví dụ: `db12345`)
   - `User Id` và `Password`

---

## Bước 2: Trỏ tên miền `vnchrms.site` & Bật HTTPS (Bắt buộc)

1. Trong Control Panel của MonsterASP/SmarterASP → mục **Domains / Domain Pointers** → thêm tên miền `vnchrms.site` (và `www.vnchrms.site`), lấy **địa chỉ IP** của hosting.
2. Vào trang quản trị DNS nơi bạn mua tên miền `vnchrms.site`, tạo 2 bản ghi:
   - `A` record: Host `@` → Value `<IP hosting>`
   - `CNAME` record: Host `www` → Value `vnchrms.site`
3. Đợi DNS cập nhật (thường 5–15 phút).
4. Quay lại Control Panel của hosting → mục **SSL / Let's Encrypt** → cài chứng chỉ **SSL miễn phí** cho `vnchrms.site` và bật **Force HTTPS**.
   > **Quan trọng:** Trong môi trường Production, Refresh Token Cookie được đặt `Secure = true` nên **bắt buộc truy cập bằng `https://vnchrms.site`** thì đăng nhập mới giữ được phiên.

---

## Bước 3: Tạo file cấu hình Production (không commit lên Git)

1. Copy file mẫu [appsettings.Production.example.json](../backend/appsettings.Production.example.json) thành `backend/appsettings.Production.json` (file này đã được đưa vào `.gitignore`).
2. Điền đầy đủ thông tin thật vào `backend/appsettings.Production.json`:
   - `ConnectionStrings:DefaultConnection`: Chuỗi kết nối SQL Server từ Bước 1.
   - `Jwt:SigningKey`: Một chuỗi ngẫu nhiên dài **tối thiểu 32 ký tự**.
   - `Smtp`: Tài khoản Gmail + App Password (nếu dùng tính năng gửi OTP quên mật khẩu).
   - `Cloudinary`: CloudName / ApiKey / ApiSecret (khuyên dùng nếu có tính năng upload tệp/hồ sơ).

---

## Bước 4: Khởi tạo Database & Tài khoản Admin ban đầu

Chạy lệnh sau từ thư mục gốc repository trên máy của bạn (PowerShell):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File deploy/Initialize-RemoteDatabase.ps1 -AdminUsername admin -AdminEmail "admin@vnchrms.site"
```

Script sẽ tự động:
1. Chạy toàn bộ EF Core Migrations lên SQL Server của hosting.
2. Hỏi mật khẩu và tạo tài khoản `admin` ban đầu (yêu cầu mật khẩu có chữ hoa, chữ số và ký tự đặc biệt).

*(Trường hợp hosting chặn kết nối SQL từ xa trên port 1433, bạn có thể dùng file `deploy/vnc-hrms-migration.sql` sinh ra ở Bước 5 để chạy trực tiếp trong SQL Web Manager của hosting.)*

---

## Bước 5: Build & Đóng gói toàn bộ FE + BE

Chạy lệnh sau từ thư mục gốc repository:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File deploy/Publish-WindowsHosting.ps1
```

Sau khi chạy xong, bạn sẽ có:
- `deploy/vnchrms-publish.zip` (gói đã gộp sẵn backend .NET 8 + frontend React trong `wwwroot/` + `appsettings.Production.json` + `web.config`).
- `deploy/publish/` (thư mục giải nén tương ứng, dùng nếu upload bằng FTP/FileZilla).

---

## Bước 6: Upload lên Hosting & Kiểm tra

1. Trong Control Panel của MonsterASP/SmarterASP → mở **File Manager** (vào thư mục gốc `wwwroot` của site) hoặc kết nối bằng **FileZilla (FTP)**.
2. Nếu trên hosting đang có file mặc định (`index.html`, `default.htm`...), hãy xóa đi.
3. Upload `deploy/vnchrms-publish.zip` lên và nhấn **Extract / Unzip** ngay tại thư mục gốc của website (đảm bảo `Backend.dll`, `web.config`, `appsettings.Production.json` và thư mục `wwwroot/` nằm đúng ở thư mục gốc của site).
4. **Restart** Website trong Control Panel.
5. Mở trình duyệt kiểm tra:
   - `https://vnchrms.site/health` → trả về `200 OK`
   - `https://vnchrms.site` → hiện giao diện đăng nhập VNC HRMS
   - Đăng nhập bằng tài khoản `admin` vừa tạo ở Bước 4.

---

## Xử lý sự cố thường gặp

- **Lỗi HTTP 500.30 (ANCM In-Process Start Failure):**
  - Kiểm tra `Jwt:SigningKey` trong `appsettings.Production.json` đã đủ >= 32 ký tự chưa.
  - Kiểm tra chuỗi kết nối SQL Server (`Server`, `Database`, `User Id`, `Password`).
  - Bật `stdoutLogEnabled="true"` trong `web.config` và tạo thư mục `logs/` để xem chi tiết lỗi khởi động.
- **Đăng nhập xong reload trang bị văng ra màn hình Login:**
  - Kiểm tra bạn đang truy cập bằng **`https://vnchrms.site`** (không phải `http://`).
- **Tải lại trang ở đường dẫn con (ví dụ `/employees`) bị 404:**
  - Đảm bảo thư mục `wwwroot/index.html` đã nằm bên trong thư mục publish trên hosting.
