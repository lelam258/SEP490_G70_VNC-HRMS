import type { ProcedureLookupDepartment, ProcedureLookupFacility } from './procedureSlip';

export type MachineType =
  | 'laser'
  | 'ultrasound'
  | 'endoscopy'
  | 'xray'
  | 'physiotherapy'
  | 'other';

export const MACHINE_TYPE_LABELS: Record<MachineType, string> = {
  laser: 'Máy Laser / Da liễu',
  ultrasound: 'Máy Siêu âm',
  endoscopy: 'Máy Nội soi',
  xray: 'Máy X-Quang / CĐHA',
  physiotherapy: 'Máy Vật lý trị liệu',
  other: 'Thiết bị thủ thuật khác',
};

export type MachineStatus = 'active' | 'maintenance' | 'retired';

export const MACHINE_STATUS_LABELS: Record<MachineStatus, string> = {
  active: 'Hoạt động',
  maintenance: 'Đang bảo trì',
  retired: 'Ngừng sử dụng',
};

export type SessionStatus =
  | 'ready'
  | 'running'
  | 'paused'
  | 'machine_completed'
  | 'aborted';

export const SESSION_STATUS_LABELS: Record<SessionStatus, string> = {
  ready: 'Đã nạp lên máy',
  running: 'Đang chạy trên máy',
  paused: 'Đang tạm dừng',
  machine_completed: 'Máy đã xong — Chờ BS chốt',
  aborted: 'Đã dừng khẩn cấp',
};

export interface MachineTelemetryField {
  key: string;
  label: string;
  unit: string;
  min?: number | null;
  max?: number | null;
}

export interface ProcedureExecutionSessionSync {
  sessionId: string;
  slipId: string;
  slipNumber: string;
  serviceId: string;
  serviceName: string;
  machineId: string;
  machineCode: string;
  machineName: string;
  roomName?: string | null;
  operatorStaffId?: string | null;
  operatorStaffCode?: string | null;
  operatorStaffName?: string | null;
  slipStatus: string;
  sessionStatus: SessionStatus | string;
  startedAt?: string | null;
  segmentStartedAtUtc?: string | null;
  pausedAt?: string | null;
  endedAt?: string | null;
  serverNowUtc: string;
  accumulatedSimulatedSeconds: number;
  currentElapsedSimulatedSeconds: number;
  actualDurationMinutes?: number | null;
  actualStartTimeText?: string | null;
  actualEndTimeText?: string | null;
  plannedDurationMinutes?: number | null;
  isSimulated: boolean;
  timeScale: number;
  telemetrySummaryJson?: string | null;
  abortReason?: string | null;
  lastHeartbeatAt?: string | null;
  eventType: string;
  eventMessage?: string | null;
}

export interface ProcedureMachineItem {
  machineId: string;
  machineCode: string;
  machineName: string;
  machineType: MachineType | string;
  model?: string | null;
  serialNumber?: string | null;
  facilityId?: string | null;
  facilityName?: string | null;
  departmentId?: string | null;
  departmentName?: string | null;
  roomName?: string | null;
  calibrationExpiryDate?: string | null;
  isCalibrationExpired: boolean;
  status: MachineStatus | string;
  runtimeState: string;
  isOnline: boolean;
  lastHeartbeatAt?: string | null;
  supportedServiceIds: string[];
  supportedServiceNames: string[];
  telemetryFields: MachineTelemetryField[];
  activeSession?: ProcedureExecutionSessionSync | null;
  machineApiKey?: string | null;
}

export interface SaveProcedureMachineInput {
  code: string;
  name: string;
  machineType?: string;
  model?: string | null;
  serialNumber?: string | null;
  facilityId?: string | null;
  departmentId?: string | null;
  roomName?: string | null;
  calibrationExpiryDate?: string | null;
  status?: string;
  supportedServiceIds?: string[];
  telemetryFields?: MachineTelemetryField[];
}

export interface MachineBookingSlot {
  slipId: string;
  slipNumber: string;
  serviceName: string;
  startTime: string;
  endTime: string;
  status: string;
}

export interface ProcedureMachineAvailability {
  machineId: string;
  machineCode: string;
  machineName: string;
  machineType: string;
  roomName?: string | null;
  facilityId?: string | null;
  facilityName?: string | null;
  departmentId?: string | null;
  departmentName?: string | null;
  status: string;
  isCalibrationExpired: boolean;
  supportsService: boolean;
  isBusyInRequestedTime: boolean;
  busyReason?: string | null;
  bookingsToday: MachineBookingSlot[];
}

export interface MachinePreCheckItem {
  code: string;
  label: string;
  passed: boolean;
  detail: string;
}

export interface MachinePreCheckResult {
  machineId: string;
  machineCode: string;
  machineName: string;
  allPassed: boolean;
  checks: MachinePreCheckItem[];
}

export interface SimulatorSlipStaff {
  staffId: string;
  staffCode: string;
  fullName: string;
  role: string;
}

export interface SimulatorQueuedSlip {
  slipId: string;
  slipNumber: string;
  procedureDate: string;
  patientCode?: string | null;
  serviceId: string;
  serviceCode: string;
  serviceName: string;
  executionMode: string;
  departmentId?: string | null;
  departmentName?: string | null;
  facilityId?: string | null;
  facilityName?: string | null;
  assignedMachineId?: string | null;
  startTime?: string | null;
  endTime?: string | null;
  durationHours?: number | null;
  indicatingStaffName?: string | null;
  performingStaffCode?: string | null;
  performingStaffName?: string | null;
  crew: SimulatorSlipStaff[];
  status: string;
}

export interface SimulatorDashboardResponse {
  serverNowUtc: string;
  facilities: ProcedureLookupFacility[];
  departments: ProcedureLookupDepartment[];
  machines: ProcedureMachineItem[];
  verifiedQueue: SimulatorQueuedSlip[];
}

export function computeLiveElapsedSeconds(
  session: ProcedureExecutionSessionSync,
  clockOffsetMs: number
): number {
  const base = Math.max(0, session.accumulatedSimulatedSeconds || 0);
  if (session.sessionStatus === 'running' && session.segmentStartedAtUtc) {
    const segStartMs = Date.parse(
      session.segmentStartedAtUtc.endsWith('Z')
        ? session.segmentStartedAtUtc
        : `${session.segmentStartedAtUtc}Z`
    );
    if (!Number.isNaN(segStartMs)) {
      const estimatedServerNowMs = Date.now() + clockOffsetMs;
      const deltaRealSec = Math.max(0, (estimatedServerNowMs - segStartMs) / 1000);
      const scale = Math.max(1, Math.min(120, session.timeScale || 1));
      return base + Math.round(deltaRealSec * scale);
    }
  }
  return base;
}

export function formatDigitalTimer(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds));
  const h = Math.floor(safe / 3600);
  const m = Math.floor((safe % 3600) / 60);
  const s = safe % 60;
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`;
}
