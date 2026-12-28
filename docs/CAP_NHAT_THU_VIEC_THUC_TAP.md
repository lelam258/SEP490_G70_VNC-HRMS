# Cập nhật lương thử việc và thực tập sinh

**28/12/2026**

Đã kiểm thử trên dữ liệu mẫu cục bộ. Khi triển khai, cần áp dụng migration cho cơ sở dữ liệu đích.

## Quy tắc đã áp dụng tại phòng khám

| Nội dung | Hợp đồng thử việc | Nhóm thực tập sinh |
|---|---|---|
| Nhập lương | HR nhập mức lương gốc 100% theo ngày hoặc tháng. Tỷ lệ mặc định 85%, cho phép chọn từ 85% đến 100%. | Ẩn ô nhập lương, lưu mức 0 đồng. Không cho chọn đồng thời hợp đồng thử việc. |
| Tính thu nhập | Gross thử việc = (tiền công + tiền trực + thủ thuật + làm thêm + phụ cấp đã gán) × tỷ lệ thử việc. | Không tính lương, trực, thủ thuật, làm thêm hay phụ cấp trong thời gian thực tập. |
| Lịch làm việc và nghỉ phép | Giữ quy trình hiện hành. | Vẫn xếp lịch, chấm công và gửi đơn nghỉ. Biểu mẫu báo rõ các ngày thuộc thời gian thực tập không tính lương. |
| Phiếu lương | Hiển thị tỷ lệ thử việc trên màn hình kế toán, phiếu nhân viên và PDF khi hợp đồng có tỷ lệ. | Nếu cả kỳ chỉ thực tập thì không tạo phiếu và không đưa vào bảng thanh toán. |

Khi chuyển sang chính thức, HR kết thúc hợp đồng cũ và tạo hợp đồng tiếp theo đúng ngày hiệu lực. Nếu chuyển giữa tháng, tính tiền công theo từng giai đoạn. Tiền công, trực, làm thêm và thủ thuật áp dụng tỷ lệ theo ngày phát sinh. Phụ cấp chung phân bổ theo công hưởng lương trong thời hạn phụ cấp. Nếu không có công, dùng số ngày lịch của từng giai đoạn. Các khoản trên phiếu và ô sửa trực tiếp là số tiền sau khi áp dụng tỷ lệ. Giữ nguyên số ca và giờ thực tế.

Theo xác nhận nghiệp vụ cho hai mẫu hợp đồng bác sĩ, khoản ghi làm thêm 200.000 đồng/giờ được hiểu là tiền trực tối 200.000 đồng/ca. Bác sĩ thử việc hưởng 85% tương ứng 170.000 đồng/ca. OT vẫn tính riêng theo hệ số 150% đơn giá giờ. Mẫu thử việc ghi phép năm được dùng từ khi có hợp đồng chính thức và có câu về nghỉ không phép. Chưa thay đổi quy trình nghỉ hoặc cách xác định đơn giá làm thêm.

## Cách demo trên máy

Nếu demo đang tắt, nhấp đúp `.local\PayrollGroupDemo\OpenDemo.cmd` trong thư mục dự án. Các liên kết bên dưới dùng tài khoản mẫu trên máy đã cài demo. Có thể xem ảnh ngoại tuyến trong `.local\PayrollGroupDemo\Huong-dan-demo-bang-luong.html`.

1. [Tạo hợp đồng](http://127.0.0.1:5187/demo/trial) — Chọn **Hợp đồng thử việc**, nhập lương tháng 10.000.000 đồng. Kiểm tra mức xem trước 8.500.000 đồng ở tỷ lệ 85%. Chuyển sang **Thực tập sinh** để thấy ô lương được ẩn. Bấm **Hủy** để giữ nguyên dữ liệu mẫu.
2. [Đãi ngộ hợp đồng](http://127.0.0.1:5187/demo/pay) — So sánh **D04 – Hà** có tỷ lệ thử việc với **D03 – An** có nhãn **Không hưởng lương**.
3. [Bảng lương tháng 12/2026](http://127.0.0.1:5187/demo) — Mở **Chi tiết** của D04. Với 26/26 công, Gross bằng 11.200.000 × 85% = **9.520.000 đồng**, gồm 8.500.000 tiền công, 170.000 tiền trực, 595.000 tiền thủ thuật và 255.000 phụ cấp. D03 có 20 ngày chấm công và không có dòng thanh toán.
4. [Đơn nghỉ của D03](http://127.0.0.1:5187/demo/intern) — Chọn ngày trong thời gian thực tập. Kiểm tra số ngày nghỉ và thông báo không tính lương. Quy trình duyệt đơn giữ nguyên.

## Lưu ý khi cập nhật dữ liệu

- Migration [ContractProbationPercent](../backend/Persistence/Migrations/20261228030821_ContractProbationPercent.cs) thêm cột `dbo.contracts.probation_percent`. Hợp đồng thử việc cũ chưa có tỷ lệ tiếp tục dùng mức đã lưu để tránh giảm lương hai lần.
- Trước khi tính lại kỳ mở, rà soát hợp đồng đã xếp nhóm thực tập sinh, nhất là trường hợp trước đây có lương. Hệ thống chỉ loại phiếu nháp chưa khóa, chưa thanh toán và không có thắc mắc. Phiếu đã phát hành hoặc có thắc mắc cần được rà soát.
- Đã kiểm tra build frontend và backend, quy tắc hợp đồng và nghỉ phép, tính lương trên SQL tạm, giao diện hợp đồng trên Chrome và đối chiếu mô hình EF với migration. Đã kiểm tra màn hình tạo đơn và số ngày nghỉ của D03, chưa gửi đơn qua toàn bộ quy trình duyệt.

Xem thêm [quy tắc tính lương](BUSINESS_RULES.md) và [hướng dẫn migration](MIGRATION.md).
