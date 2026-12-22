# Hướng dẫn Deploy VNC HRMS lên Render.com (Miễn phí 0đ) + Tên miền `https://vnchrms.site`

## Bước 1: Push code mới (có `Dockerfile`) lên GitHub
```powershell
git add Dockerfile .dockerignore backend/Program.cs docs/DEPLOY_RENDER.md
git commit -m "Add Docker deployment config for Render"
git push
```

## Bước 2: Tạo Web Service trên Render.com (0đ, không cần thẻ)
1. Vào **https://render.com** → đăng nhập bằng tài khoản **GitHub**.
2. Bấm **New + → Web Service** → chọn repository `SEP490_G70_VNC-HRMS`.
3. Điền cấu hình:
   - **Name:** `vnc-hrms`
   - **Region:** `Singapore (Southeast Asia)` *(nhanh nhất từ Việt Nam)*
   - **Language / Runtime:** `Docker` *(Render tự nhận `Dockerfile` ở thư mục gốc)*
   - **Instance Type:** **`Free`** (0đ/tháng)
4. Kéo xuống mục **Environment Variables** → bấm **Add Environment Variable** và thêm các biến sau:

| Key | Value |
| :--- | :--- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `AutoMigrateOnStartup` | `true` |
| `OpenBrowser` | `false` |
| `AllowedHosts` | `*` |
| `ConnectionStrings__DefaultConnection` | `Server=sql5110.site4now.net;Database=db_ad27dc_vnchrms;User Id=db_ad27dc_vnchrms_admin;Password=MAT_KHAU_DB_CUA_BAN;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True;` |
| `Jwt__SigningKey` | *(chuỗi bí mật >= 32 ký tự, ví dụ lấy từ `backend/appsettings.Production.json`)* |
| `Cors__Origins__0` | `https://vnchrms.site` |
| `Cors__Origins__1` | `https://www.vnchrms.site` |
| `Bootstrap__Username` | `admin` |
| `Bootstrap__Password` | `Admin@VncHrms2026` *(đổi sau khi đăng nhập)* |
| `Bootstrap__Email` | `admin@vnchrms.site` |

*(Nếu dùng OTP email / Cloudinary, thêm thêm `Smtp__Username`, `Smtp__Password`, `Smtp__FromEmail`, `Cloudinary__CloudName`, `Cloudinary__ApiKey`, `Cloudinary__ApiSecret`.)*

5. Bấm **Deploy Web Service** → đợi ~3–5 phút để Render build Docker image và khởi chạy.
6. Khi thấy chữ **Live** màu xanh, bấm vào link `https://vnc-hrms.onrender.com` để kiểm tra (đăng nhập `admin` / `Admin@VncHrms2026`).

---

## Bước 3: Gắn tên miền `https://vnchrms.site` + SSL miễn phí (Nhân Hòa → Render)
1. Trên Render → vào service `vnc-hrms` → mục **Settings → Custom Domains** → bấm **Add Custom Domain**.
2. Nhập **`vnchrms.site`** (Render sẽ tự thêm cả `www.vnchrms.site` và hiện ra 2 giá trị DNS cần trỏ):
   - 1 địa chỉ **IP (`A` record)** cho `@` *(thường là `216.24.57.1`)*
   - 1 địa chỉ **`CNAME` record** cho `www` *(dạng `vnc-hrms.onrender.com`)*
3. Qua trang **Nhân Hòa → Quản lý DNS Records của `vnchrms.site`**:
   - Sửa bản ghi `A` của **`@`** từ `208.98.36.35` sang **IP mà Render hiển thị** (`216.24.57.1`).
   - Sửa bản ghi của **`www`** sang **`CNAME`** trỏ về `vnc-hrms.onrender.com` (xóa bản ghi `A` cũ của `www`).
4. Quay lại Render bấm **Verify** → sau 2–5 phút Render sẽ **tự động cấp chứng chỉ SSL Let's Encrypt miễn phí** cho **`https://vnchrms.site`**!

---

## Lưu ý nhỏ
- **Database lâu dài (sau 60 ngày hết hạn SmarterASP):** Bạn có thể tạo 1 SQL Server Database **miễn phí vĩnh viễn** trên **MonsterASP.NET**, rồi chỉ cần đổi lại duy nhất biến `ConnectionStrings__DefaultConnection` trên Render là chạy tiếp không gián đoạn!
- **Cold start gói Free:** Nếu 15 phút không có ai truy cập, Render tạm ngủ container; khi có người mở lại sẽ chờ ~30 giây để khởi động lại.
