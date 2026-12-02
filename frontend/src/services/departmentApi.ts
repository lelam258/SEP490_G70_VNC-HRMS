import { axiosClient } from './axiosClient';

export type FacilityOption = { id: string; name: string; status: string };
export type DepartmentManagerOption = {
  staffId: string;
  staffCode: string;
  fullName: string;
  departmentId?: string | null;
  departmentName?: string | null;
  accountRole?: string | null;
};
export type Department = {
  id: string;
  code: string;
  name: string;
  status: string;
  facilityIds?: string[];
  facilityLabel?: string;
  managerId?: string | null;
  managerName?: string | null;
  managerCode?: string | null;
};

export type DepartmentInactiveMatch = {
  existingCode: string;
  importedCode: string;
  existingName: string;
};

export type DepartmentImportPreviewRow = {
  rowNumber: number;
  deptCode: string;
  deptName: string;
  facilityNames: string[];
  newFacilityNames: string[];
  managerCode?: string | null;
  managerName?: string | null;
  status: string;
  rowStatus: 'valid' | 'warning' | 'error';
  existsInDb: boolean;
  existingIsInactive: boolean;
  existingCodeForSameName?: string | null;
  existingStatusForSameName?: 'active' | 'inactive' | string | null;
  errors: string[];
  warnings: string[];
};

export type DepartmentImportPreviewResponse = {
  totalRows: number;
  validCount: number;
  warningCount: number;
  errorCount: number;
  existingCount: number;
  inactiveNameMatchCount: number;
  activeNameConflictCount: number;
  inactiveItems: DepartmentInactiveMatch[];
  newFacilities: string[];
  rows: DepartmentImportPreviewRow[];
};

export type DepartmentImportConfirmResponse = {
  createdCount: number;
  updatedCount: number;
  skippedCount: number;
  createdFacilitiesCount: number;
  createdFacilities: string[];
  reactivatedCount?: number;
};

const LOCAL_DEPT_FACILITIES_KEY = 'vnc_dept_facilities_map_v1';

const FALLBACK_FACILITIES: FacilityOption[] = [
  { id: '11111111-1111-1111-1111-111111111101', name: 'Cơ sở 1', status: 'active' },
  { id: '11111111-1111-1111-1111-111111111102', name: 'Cơ sở 2', status: 'active' },
];

export function readLocalDeptFacilitiesMap(): Record<string, string[]> {
  try {
    const raw = localStorage.getItem(LOCAL_DEPT_FACILITIES_KEY);
    if (!raw) return {};
    const parsed = JSON.parse(raw) as Record<string, string[]>;
    return parsed && typeof parsed === 'object' ? parsed : {};
  } catch {
    return {};
  }
}

export async function readSharedDeptFacilitiesMap(): Promise<Record<string, string[]>> {
  const local = readLocalDeptFacilitiesMap();
  try {
    const res = await fetch('/api/department-facilities-map', { cache: 'no-store' });
    if (res.ok) {
      const serverMap = (await res.json()) as Record<string, string[]>;
      if (serverMap && typeof serverMap === 'object') {
        const merged = { ...local, ...serverMap };
        localStorage.setItem(LOCAL_DEPT_FACILITIES_KEY, JSON.stringify(merged));
        return merged;
      }
    }
  } catch {
    // ignore fetch error
  }
  return local;
}

export async function writeSharedDeptFacilityIds(departmentId: string, facilityIds: string[]) {
  try {
    const map = readLocalDeptFacilitiesMap();
    map[departmentId] = facilityIds;
    localStorage.setItem(LOCAL_DEPT_FACILITIES_KEY, JSON.stringify(map));
  } catch {
    // ignore storage errors
  }

  try {
    await fetch('/api/department-facilities-map', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ departmentId, facilityIds }),
    });
  } catch {
    // ignore network error
  }
}

export function formatDepartmentFacilityLabel(
  assignedIds: string[] | undefined,
  facilities: FacilityOption[]
): string {
  if (!facilities.length) return 'Cả hai (Cơ sở 1 & Cơ sở 2)';
  const validNames = facilities
    .filter((f) => !assignedIds || assignedIds.length === 0 || assignedIds.includes(f.id))
    .map((f) => f.name);
  if (validNames.length === 0 || validNames.length >= facilities.length) {
    return `Cả hai (${facilities.map((f) => f.name).join(' & ')})`;
  }
  return `Chỉ thuộc ${validNames.join(', ')}`;
}

async function fetchActiveFacilities(): Promise<FacilityOption[]> {
  try {
    const res = await axiosClient.get<FacilityOption[]>('/departments/facilities');
    if (Array.isArray(res.data) && res.data.length > 0) {
      return res.data;
    }
  } catch {
    // Fallback to /schedules/options if /departments/facilities is not available yet
  }

  try {
    const res = await axiosClient.get<{
      facilities?: Array<{ id: string; name: string; status?: string }>;
    }>('/schedules/options');
    const list = (res.data?.facilities ?? [])
      .filter((f) => !f.status || f.status === 'active')
      .map((f) => ({
        id: f.id,
        name: f.name,
        status: f.status || 'active',
      }));
    if (list.length > 0) {
      return list;
    }
  } catch {
    // Fallback to default Cơ sở 1 & Cơ sở 2
  }

  return FALLBACK_FACILITIES;
}

function enrichDepartmentWithFacilities(
  dept: Department,
  facilities: FacilityOption[],
  sharedMap: Record<string, string[]>
): Department {
  const allFacilityIds = facilities.map((f) => f.id);
  const validFacilitySet = new Set(allFacilityIds);

  const fromShared = sharedMap[dept.id]?.filter((id) => validFacilitySet.has(id));
  const fromServer = dept.facilityIds?.filter((id) => validFacilitySet.has(id));

  const resolvedIds =
    fromServer !== undefined
      ? fromServer
      : fromShared && fromShared.length > 0
      ? fromShared
      : allFacilityIds;

  return {
    ...dept,
    facilityIds: resolvedIds,
    facilityLabel: formatDepartmentFacilityLabel(resolvedIds, facilities),
  };
}

export const departmentApi = {
  async setStatus(id: string, status: 'active' | 'inactive') {
    const res = await axiosClient.patch<Department>(`/departments/${id}/status`, { status });
    const [facilities, sharedMap] = await Promise.all([
      fetchActiveFacilities(),
      readSharedDeptFacilitiesMap(),
    ]);
    return enrichDepartmentWithFacilities(res.data, facilities, sharedMap);
  },

  async list() {
    const [rawDepts, facilities, sharedMap] = await Promise.all([
      axiosClient.get<Department[]>('/departments').then((r) => r.data),
      fetchActiveFacilities(),
      readSharedDeptFacilitiesMap(),
    ]);
    return rawDepts.map((d) => enrichDepartmentWithFacilities(d, facilities, sharedMap));
  },

  async listFacilities() {
    return fetchActiveFacilities();
  },

  async listManagerOptions(): Promise<DepartmentManagerOption[]> {
    const res = await axiosClient.get<DepartmentManagerOption[]>('/departments/manager-options');
    return Array.isArray(res.data) ? res.data : [];
  },

  async assignManager(id: string, managerId: string | null) {
    const res = await axiosClient.put<Department>(`/departments/${id}/manager`, { managerId });
    const [facilities, sharedMap] = await Promise.all([
      fetchActiveFacilities(),
      readSharedDeptFacilitiesMap(),
    ]);
    return enrichDepartmentWithFacilities(res.data, facilities, sharedMap);
  },

  async assignFacilities(id: string, facilityIds: string[]) {
    const res = await axiosClient.put<Department>(`/departments/${id}/facilities`, {
      facilityIds,
    });
    await writeSharedDeptFacilityIds(id, res.data.facilityIds ?? facilityIds);
    const [facilities, sharedMap] = await Promise.all([
      fetchActiveFacilities(),
      readSharedDeptFacilitiesMap(),
    ]);
    return enrichDepartmentWithFacilities(res.data, facilities, sharedMap);
  },

  async create(input: {
    code: string;
    name: string;
    facilityIds?: string[];
    activeNameConflictResolution?: 'keep_old_code' | 'use_new_code';
  }) {
    const res = await axiosClient.post<Department>('/departments', input);
    if (input.facilityIds && input.facilityIds.length > 0) {
      await writeSharedDeptFacilityIds(res.data.id, input.facilityIds);
    }
    const [facilities, sharedMap] = await Promise.all([
      fetchActiveFacilities(),
      readSharedDeptFacilitiesMap(),
    ]);
    return enrichDepartmentWithFacilities(res.data, facilities, sharedMap);
  },

  async update(
    id: string,
    input: { code: string; name: string; status: string; facilityIds?: string[] }
  ) {
    const res = await axiosClient.put<Department>(`/departments/${id}`, input);
    if (input.facilityIds && input.facilityIds.length > 0) {
      await writeSharedDeptFacilityIds(id, res.data.facilityIds ?? input.facilityIds);
    }
    const [facilities, sharedMap] = await Promise.all([
      fetchActiveFacilities(),
      readSharedDeptFacilitiesMap(),
    ]);
    return enrichDepartmentWithFacilities(res.data, facilities, sharedMap);
  },

  async downloadImportTemplate(): Promise<void> {
    const res = await axiosClient.get<Blob>('/departments/import/template', {
      responseType: 'blob',
    });
    const url = URL.createObjectURL(res.data);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'Template_Import_KhoaPhong.xlsx';
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
  },

  async previewImport(file: File): Promise<DepartmentImportPreviewResponse> {
    const form = new FormData();
    form.append('file', file);
    const res = await axiosClient.post<DepartmentImportPreviewResponse>(
      '/departments/import/preview',
      form,
      { headers: { 'Content-Type': 'multipart/form-data' } }
    );
    return res.data;
  },

  async confirmImport(
    duplicateStrategy: 'skip' | 'overwrite',
    activeNameConflictStrategy: 'keep_old_code' | 'use_new_code',
    autoCreateFacilities: boolean,
    reactivateInactive: boolean,
    rows: DepartmentImportPreviewRow[]
  ): Promise<DepartmentImportConfirmResponse> {
    const payload = {
      duplicateStrategy,
      activeNameConflictStrategy,
      autoCreateFacilities,
      reactivateInactive,
      rows: rows
        .filter((r) => r.rowStatus !== 'error')
        .map((r) => ({
          rowNumber: r.rowNumber,
          deptCode: r.deptCode,
          deptName: r.deptName,
          facilityNames: r.facilityNames,
          managerCode: r.managerCode ?? null,
          status: r.status,
        })),
    };
    const res = await axiosClient.post<DepartmentImportConfirmResponse>(
      '/departments/import/confirm',
      payload
    );
    return res.data;
  },
};
