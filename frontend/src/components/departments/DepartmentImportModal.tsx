import { useRef, useState } from 'react';
import Alert from '../ui/Alert';
import Modal from '../ui/Modal';
import {
  departmentApi,
  type DepartmentImportConfirmResponse,
  type DepartmentImportPreviewResponse,
} from '../../services/departmentApi';

interface Props {
  onClose: () => void;
  onImported: (result: DepartmentImportConfirmResponse) => void;
}

export default function DepartmentImportModal({ onClose, onImported }: Props) {
  const fileInputRef = useRef<HTMLInputElement>(null);
  const [fileName, setFileName] = useState('');
  const [downloading, setDownloading] = useState(false);
  const [loadingPreview, setLoadingPreview] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState('');
  const [preview, setPreview] = useState<DepartmentImportPreviewResponse | null>(null);
  const [duplicateStrategy, setDuplicateStrategy] = useState<'skip' | 'overwrite'>('overwrite');
  const [activeNameConflictStrategy, setActiveNameConflictStrategy] = useState<
    'keep_old_code' | 'use_new_code'
  >('keep_old_code');
  const [autoCreateFacilities, setAutoCreateFacilities] = useState<boolean>(false);
  const [reactivateInactive, setReactivateInactive] = useState<boolean>(true);

  const importableCount = preview
    ? preview.rows.filter((r) => r.rowStatus !== 'error').length
    : 0;

  async function handleDownloadTemplate() {
    setDownloading(true);
    setError('');
    try {
      await departmentApi.downloadImportTemplate();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Không tải được file mẫu.');
    } finally {
      setDownloading(false);
    }
  }

  async function handleFileChange(e: React.ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (!file) return;
    setFileName(file.name);
    setError('');
    setPreview(null);
    setLoadingPreview(true);
    try {
      const res = await departmentApi.previewImport(file);
      setPreview(res);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không đọc được tệp Excel.');
    } finally {
      setLoadingPreview(false);
      if (fileInputRef.current) fileInputRef.current.value = '';
    }
  }

  async function handleConfirm() {
    if (!preview || importableCount === 0) return;
    setConfirming(true);
    setError('');
    try {
      const result = await departmentApi.confirmImport(
        duplicateStrategy,
        activeNameConflictStrategy,
        autoCreateFacilities,
        reactivateInactive,
        preview.rows
      );
      onImported(result);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Import khoa/phòng thất bại.');
    } finally {
      setConfirming(false);
    }
  }

  return (
    <Modal
      title="Import Khoa / Phòng từ Excel"
      maxWidth="920px"
      busy={confirming}
      onClose={onClose}
    >
      <div>
        <div className="space-y-4" style={{ padding: '20px 24px 16px' }}>
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-sky-200 bg-sky-50/70 p-3 text-sm">
          <div className="text-slate-700">
            <div className="font-medium text-sky-900">Bước 1: Tải file mẫu & điền danh sách Khoa</div>
            <div className="text-xs text-slate-600 mt-0.5">
              Cột <strong>CoSo</strong> điền tên Cơ sở hoạt động (VD: <em>Cơ sở 1; Cơ sở 2</em>). Tên phòng máy cụ thể sẽ khai báo ở Danh mục Máy thủ thuật.
            </div>
          </div>
          <button
            type="button"
            className="button"
            disabled={downloading || confirming}
            onClick={() => void handleDownloadTemplate()}
          >
            {downloading ? 'Đang tải…' : 'Tải file mẫu (.xlsx)'}
          </button>
        </div>

        <div className="rounded-lg border border-dashed border-slate-300 bg-slate-50/60 p-4">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <div className="text-sm font-medium text-slate-800">
                Bước 2: Chọn tệp Excel để kiểm tra dữ liệu
              </div>
              <div className="text-xs text-slate-500 mt-0.5">
                {fileName ? `Đã chọn: ${fileName}` : 'Chưa chọn tệp nào'}
              </div>
            </div>
            <div>
              <input
                ref={fileInputRef}
                type="file"
                accept=".xlsx,.xls"
                className="hidden"
                onChange={(e) => void handleFileChange(e)}
              />
              <button
                type="button"
                className="button primary"
                disabled={loadingPreview || confirming}
                onClick={() => fileInputRef.current?.click()}
              >
                {loadingPreview ? 'Đang phân tích…' : 'Chọn file Excel'}
              </button>
            </div>
          </div>
        </div>

        {error && <Alert>{error}</Alert>}

        {preview && (
          <div className="space-y-3">
            <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 text-center text-xs">
              <div className="rounded border border-slate-200 bg-white p-2">
                <div className="text-slate-500">Tổng dòng</div>
                <div className="text-base font-bold text-slate-800">{preview.totalRows}</div>
              </div>
              <div className="rounded border border-emerald-200 bg-emerald-50 p-2">
                <div className="text-emerald-700">Hợp lệ</div>
                <div className="text-base font-bold text-emerald-800">{preview.validCount}</div>
              </div>
              <div className="rounded border border-amber-200 bg-amber-50 p-2">
                <div className="text-amber-700">Cảnh báo / Phòng mới</div>
                <div className="text-base font-bold text-amber-800">{preview.warningCount}</div>
              </div>
              <div className="rounded border border-rose-200 bg-rose-50 p-2">
                <div className="text-rose-700">Lỗi (bỏ qua)</div>
                <div className="text-base font-bold text-rose-800">{preview.errorCount}</div>
              </div>
            </div>

            {preview.newFacilities.length > 0 && (
              <div className="rounded border border-amber-200 bg-amber-50/70 px-3 py-2 text-xs text-amber-900 space-y-1.5">
                <div>
                  <strong>Cơ sở chưa có trong hệ thống ({preview.newFacilities.length}):</strong>{' '}
                  {preview.newFacilities.join(', ')}
                </div>
                <div className="text-amber-800">
                  Lưu ý: Bảng Cơ sở dùng chung cho Lịch trực & Chấm công (VD: <em>Cơ sở 1, Cơ sở 2</em>), không nên tạo tên phòng máy lẻ tại đây.
                </div>
                <label className="inline-flex items-center gap-2 cursor-pointer font-medium">
                  <input
                    type="checkbox"
                    checked={autoCreateFacilities}
                    onChange={(e) => setAutoCreateFacilities(e.target.checked)}
                  />
                  Xác nhận mở thêm Cơ sở (chi nhánh) mới vào hệ thống
                </label>
              </div>
            )}

            {preview.inactiveItems && preview.inactiveItems.length > 0 && (
              <div className="rounded-lg border border-rose-300 bg-rose-50/70 px-3.5 py-3 text-xs text-rose-950 space-y-2">
                <div className="font-semibold text-rose-900">
                  Phát hiện {preview.inactiveItems.length} khoa/phòng đang NGỪNG HOẠT ĐỘNG trên hệ thống:
                </div>
                <ul className="max-h-28 overflow-auto space-y-1 pl-1">
                  {preview.inactiveItems.map((it) => {
                    const codeChanged =
                      it.existingCode.toUpperCase() !== it.importedCode.toUpperCase();
                    return (
                      <li key={`${it.existingCode}-${it.importedCode}`} className="flex flex-wrap items-center gap-1.5">
                        <span className="font-mono font-bold">
                          {codeChanged ? `${it.existingCode} → ${it.importedCode}` : it.existingCode}
                        </span>
                        <span>—</span>
                        <span className="font-medium">{it.existingName}</span>
                        {codeChanged && (
                          <span className="text-slate-600">(Tự đổi sang mã mới)</span>
                        )}
                      </li>
                    );
                  })}
                </ul>
                <div className="pt-1 border-t border-rose-200/80 flex flex-wrap items-center gap-4">
                  <span className="font-semibold">Bạn có muốn kích hoạt lại các khoa/phòng trên không?</span>
                  <label className="inline-flex items-center gap-1.5 cursor-pointer font-medium">
                    <input
                      type="radio"
                      name="dept-reactivate-inactive"
                      checked={reactivateInactive}
                      onChange={() => setReactivateInactive(true)}
                    />
                    Có, kích hoạt lại và cập nhật thông tin
                  </label>
                  <label className="inline-flex items-center gap-1.5 cursor-pointer font-medium">
                    <input
                      type="radio"
                      name="dept-reactivate-inactive"
                      checked={!reactivateInactive}
                      onChange={() => setReactivateInactive(false)}
                    />
                    Không, giữ nguyên Ngừng hoạt động
                  </label>
                </div>
              </div>
            )}

            {preview.activeNameConflictCount > 0 && (
              <div className="flex flex-wrap items-center gap-4 rounded border border-amber-300 bg-amber-50/80 px-3 py-2.5 text-xs text-amber-950">
                <span className="font-semibold">
                  Khi trùng tên với khoa ĐANG HOẠT ĐỘNG ({preview.activeNameConflictCount} dòng khác mã):
                </span>
                <label className="inline-flex items-center gap-1.5 cursor-pointer font-medium">
                  <input
                    type="radio"
                    name="dept-active-name-strategy"
                    checked={activeNameConflictStrategy === 'keep_old_code'}
                    onChange={() => setActiveNameConflictStrategy('keep_old_code')}
                  />
                  Giữ mã cũ hiện tại
                </label>
                <label className="inline-flex items-center gap-1.5 cursor-pointer font-medium">
                  <input
                    type="radio"
                    name="dept-active-name-strategy"
                    checked={activeNameConflictStrategy === 'use_new_code'}
                    onChange={() => setActiveNameConflictStrategy('use_new_code')}
                  />
                  Đổi sang mã mới từ Excel
                </label>
              </div>
            )}

            {preview.existingCount > 0 && (
              <div className="flex flex-wrap items-center gap-4 rounded border border-slate-200 bg-slate-50 px-3 py-2 text-xs">
                <span className="font-medium text-slate-700">
                  Khi trùng mã khoa ({preview.existingCount} dòng):
                </span>
                <label className="inline-flex items-center gap-1.5 cursor-pointer">
                  <input
                    type="radio"
                    name="dept-dup-strategy"
                    checked={duplicateStrategy === 'skip'}
                    onChange={() => setDuplicateStrategy('skip')}
                  />
                  Bỏ qua dòng trùng
                </label>
                <label className="inline-flex items-center gap-1.5 cursor-pointer">
                  <input
                    type="radio"
                    name="dept-dup-strategy"
                    checked={duplicateStrategy === 'overwrite'}
                    onChange={() => setDuplicateStrategy('overwrite')}
                  />
                  Cập nhật ghi đè
                </label>
              </div>
            )}

            <div className="max-h-72 overflow-auto rounded border border-slate-200">
              <table className="w-full text-left text-xs">
                <thead className="sticky top-0 bg-slate-100 text-slate-700">
                  <tr>
                    <th className="px-2.5 py-2">Dòng</th>
                    <th className="px-2.5 py-2">Mã khoa</th>
                    <th className="px-2.5 py-2">Tên khoa</th>
                    <th className="px-2.5 py-2">Cơ sở / Phòng</th>
                    <th className="px-2.5 py-2">Trưởng khoa</th>
                    <th className="px-2.5 py-2">Kết quả kiểm tra</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-100 bg-white">
                  {preview.rows.map((r) => (
                    <tr
                      key={r.rowNumber}
                      className={
                        r.rowStatus === 'error'
                          ? 'bg-rose-50/60'
                          : r.rowStatus === 'warning'
                            ? 'bg-amber-50/40'
                            : ''
                      }
                    >
                      <td className="px-2.5 py-2 font-mono text-slate-500">{r.rowNumber}</td>
                      <td className="px-2.5 py-2 font-mono font-semibold text-slate-800">{r.deptCode || '—'}</td>
                      <td className="px-2.5 py-2 text-slate-800">{r.deptName || '—'}</td>
                      <td className="px-2.5 py-2 text-slate-600">
                        {r.facilityNames.length > 0 ? r.facilityNames.join('; ') : '—'}
                      </td>
                      <td className="px-2.5 py-2 text-slate-600">
                        {r.managerCode ? `${r.managerCode}${r.managerName ? ` - ${r.managerName}` : ''}` : '—'}
                      </td>
                      <td className="px-2.5 py-2">
                        {r.errors.length > 0 ? (
                          <div className="text-rose-700 space-y-0.5">
                            {r.errors.map((m, idx) => (
                              <div key={idx}>• {m}</div>
                            ))}
                          </div>
                        ) : r.warnings.length > 0 ? (
                          <div className="text-amber-700 space-y-0.5">
                            {r.warnings.map((m, idx) => (
                              <div key={idx}>• {m}</div>
                            ))}
                          </div>
                        ) : (
                          <span className="text-emerald-700 font-medium">Hợp lệ</span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        )}
        </div>

        <div className="form-actions">
          <button type="button" className="button" disabled={confirming} onClick={onClose}>
            Đóng
          </button>
          <button
            type="button"
            className="button primary"
            disabled={!preview || importableCount === 0 || confirming}
            onClick={() => void handleConfirm()}
          >
            {confirming
              ? 'Đang import…'
              : `Xác nhận Import (${importableCount} dòng hợp lệ)`}
          </button>
        </div>
      </div>
    </Modal>
  );
}
