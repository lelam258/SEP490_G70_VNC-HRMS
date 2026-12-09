import { axiosClient } from './axiosClient';
import type {
  ProcedureServiceDetail,
  ProcedureServiceFilter,
  ProcedureServiceImportConfirmResponse,
  ProcedureServiceImportPreviewResponse,
  ProcedureServiceImportPreviewRow,
  ProcedureServiceItem,
  SaveProcedureServiceInput,
} from '../types/procedureService';

export const procedureServiceApi = {
  list: async (filter: ProcedureServiceFilter = {}): Promise<ProcedureServiceItem[]> => {
    const params: Record<string, string> = {};
    if (filter.q?.trim()) params.q = filter.q.trim();
    if (filter.category?.trim()) params.category = filter.category.trim();
    if (filter.status?.trim()) params.status = filter.status.trim();
    if (filter.executionMode?.trim()) params.executionMode = filter.executionMode.trim();

    const res = await axiosClient.get<ProcedureServiceItem[]>('/procedure-services', { params });
    return res.data;
  },

  listCategories: async (): Promise<string[]> => {
    const res = await axiosClient.get<string[]>('/procedure-services/categories');
    return res.data;
  },

  createCategory: async (name: string): Promise<string[]> => {
    const res = await axiosClient.post<string[]>('/procedure-services/categories', { name });
    return res.data;
  },

  getDetail: async (id: string): Promise<ProcedureServiceDetail> => {
    const res = await axiosClient.get<ProcedureServiceDetail>(`/procedure-services/${id}`);
    return res.data;
  },

  create: async (input: SaveProcedureServiceInput): Promise<ProcedureServiceItem> => {
    const res = await axiosClient.post<ProcedureServiceItem>('/procedure-services', input);
    return res.data;
  },

  update: async (id: string, input: SaveProcedureServiceInput): Promise<ProcedureServiceItem> => {
    const res = await axiosClient.put<ProcedureServiceItem>(`/procedure-services/${id}`, input);
    return res.data;
  },

  setStatus: async (id: string, status: 'active' | 'inactive'): Promise<ProcedureServiceItem> => {
    const res = await axiosClient.patch<ProcedureServiceItem>(`/procedure-services/${id}/status`, {
      status,
    });
    return res.data;
  },

  downloadImportTemplate: async (): Promise<void> => {
    const res = await axiosClient.get<Blob>('/procedure-services/import/template', {
      responseType: 'blob',
    });
    const url = URL.createObjectURL(res.data);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'Template_Import_DichVuThuThuat.xlsx';
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
  },

  previewImport: async (file: File): Promise<ProcedureServiceImportPreviewResponse> => {
    const form = new FormData();
    form.append('file', file);
    const res = await axiosClient.post<ProcedureServiceImportPreviewResponse>(
      '/procedure-services/import/preview',
      form,
      { headers: { 'Content-Type': 'multipart/form-data' } }
    );
    return res.data;
  },

  confirmImport: async (
    duplicateStrategy: 'skip' | 'overwrite',
    reactivateInactive: boolean,
    rows: ProcedureServiceImportPreviewRow[]
  ): Promise<ProcedureServiceImportConfirmResponse> => {
    const payload = {
      duplicateStrategy,
      reactivateInactive,
      rows: rows
        .filter((r) => r.rowStatus !== 'error')
        .map((r) => ({
          rowNumber: r.rowNumber,
          serviceCode: r.serviceCode,
          serviceName: r.serviceName,
          category: r.category ?? null,
          basePrice: r.basePrice ?? null,
          executionMode: r.executionMode,
          status: r.status,
        })),
    };
    const res = await axiosClient.post<ProcedureServiceImportConfirmResponse>(
      '/procedure-services/import/confirm',
      payload
    );
    return res.data;
  },
};
