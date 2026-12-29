# Xuất bảng lương AMIS Kế toán

Trong chi tiết kỳ lương, chọn **Xuất Excel MISA (có thu nhập)** sau khi chốt và khóa sổ.
API `GET /api/payroll/periods/{YYYY-MM}/export-misa.xlsx` chỉ dành cho Accountant.
File chỉ chứa phiếu lương có tổng thu nhập (`GrossPay`) lớn hơn 0 trong kỳ, không áp dụng bộ lọc trên màn hình. Nhân viên không phát sinh thu nhập không được xuất. Nhân viên có thu nhập nhưng thực lĩnh bằng 0 vẫn được giữ lại; các ô thuế hoặc tạm ứng bằng 0 trong dòng đó vẫn giữ nguyên.
Xuất file không đổi trạng thái kỳ thành `exported` và không xác nhận MISA đã nhận dữ liệu.
Lịch sử audit ghi `export_misa`, người xuất, thời điểm, tổng tiền, số nhân viên,
phiên bản mẫu và SHA-256 của file được tạo; không xác nhận trình duyệt đã lưu file.

## Nhập và đối soát

1. Khai báo nhân viên bên MISA với mã giống HRMS.
2. Mở bảng lương cố định đúng tháng, chọn Nhập từ Excel, chọn file và dòng tiêu đề **3**.
3. Kiểm tra ghép đủ 23 cột, kiểm tra lỗi, nhập dữ liệu.
4. Đối soát số nhân viên, tổng thu nhập, từng khoản bảo hiểm, thuế, khấu trừ, thực lĩnh.
5. Cất bảng lương. Không tính lại lương trên MISA nếu cần giữ kết quả HRMS.

## Ánh xạ và giới hạn

- Lương cơ bản: `BasePay` đã tính theo công, không phải lương hợp đồng dùng để tính lại.
- Phụ cấp thuộc quỹ lương: 0. Phụ cấp khác: `GrossPay - BasePay`, gộp phụ cấp, trực, tăng ca, hoa hồng, trợ cấp nếu có. Phân loại này phục vụ chuyển kết quả; kế toán phải duyệt trước khi hạch toán.
- Tổng số: `GrossPay`; tạm ứng: 0 (chưa quản lý tạm ứng riêng).
- BHXH/BHYT/BHTN: lấy từng dòng khấu trừ employee đã lưu, tổng phải khớp `InsuranceDeduction`. Không dùng tỷ lệ hiện tại để chia dữ liệu cũ.
- KPCĐ nhân viên: dòng `union_fee`, phải khớp `OtherDeduction`.
- Thuế TNCN, giảm trừ gia cảnh và thu nhập tính thuế: kết quả lưu trên phiếu lương.
- Tổng thu nhập chịu thuế: tổng thu nhập trừ trợ cấp thai sản lưu ở chi tiết phụ cấp, theo cách tính hiện tại của HRMS.
- Tổng khấu trừ: bảo hiểm + công đoàn + thuế; thực lĩnh giữ số đã chốt. Chấp nhận sai khác tối đa 500 đồng theo quy tắc làm tròn thực lĩnh 1.000 đồng; vượt giới hạn thì chặn.
- Hệ số lương/chức danh không có dữ liệu để trống. Chức danh lấy danh mục hiện tại.
- **Bốn cột công ty đóng để trống**, không biểu thị nghĩa vụ bằng 0. HRMS chưa lưu số đã chốt cho các khoản này; kế toán phải bổ sung và kiểm tra MISA trước khi hạch toán.
- Chặn xuất khi thiếu dữ liệu, trùng mã, bảo hiểm gộp/chưa khớp hoặc khấu trừ khác chưa ánh xạ. Với kỳ đã chốt, xử lý qua quy trình điều chỉnh được phép; không sửa trực tiếp database để vượt kiểm tra.

Mẫu nguồn: `bang_luong_co_dinh.xls` tải từ AMIS Kế toán, 23 cột, dòng tiêu đề 8.
File HRMS đã bỏ các dòng hướng dẫn, giữ tên 23 cột ở dòng 3 và bắt đầu dữ liệu ở dòng 4.
Người dùng đã nhập thành công mẫu điền tay cho 1 nhân viên với thực lĩnh 10 triệu.
File sinh tự động cần được nhập và đối soát trên tài khoản MISA thực tế trước khi xác nhận tích hợp hoàn chỉnh.

## Kiểm tra

`dotnet run --project tests/PayrollMisa/PayrollMisa.csproj`

Kiểm tra ánh xạ, bảo hiểm gộp/thiếu chi tiết, khấu trừ chưa ánh xạ, sai lệch thực lĩnh,
thai sản, làm tròn và đọc lại XLSX bằng ExcelDataReader (mã có số 0 đầu, Unicode, số tiền, chuỗi giống công thức).
