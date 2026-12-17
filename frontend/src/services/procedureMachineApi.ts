import axios from 'axios';
import { axiosClient } from './axiosClient';
import type {
  MachinePreCheckResult,
  ProcedureExecutionSessionSync,
  ProcedureMachineAvailability,
  ProcedureMachineItem,
  SaveProcedureMachineInput,
  SimulatorDashboardResponse,
} from '../types/procedureMachine';

// Dedicated standalone client for Machine Gateway so Simulator tabs never interfere with HRMS user JWT/cookies
const gatewayClient = axios.create({
  baseURL: '/api',
  timeout: 30_000,
});

gatewayClient.interceptors.response.use(
  (res) => res,
  (err) => {
    const msg =
      err?.response?.data?.message ||
      err?.message ||
      'Lỗi giao tiếp với Cổng Máy thủ thuật.';
    return Promise.reject(new Error(msg));
  }
);

export const procedureMachineApi = {
  list: async (filter?: {
    facilityId?: string;
    departmentId?: string;
    status?: string;
    q?: string;
  }): Promise<ProcedureMachineItem[]> => {
    const params: Record<string, string> = {};
    if (filter?.facilityId) params.facilityId = filter.facilityId;
    if (filter?.departmentId) params.departmentId = filter.departmentId;
    if (filter?.status) params.status = filter.status;
    if (filter?.q?.trim()) params.q = filter.q.trim();
    const res = await axiosClient.get<ProcedureMachineItem[]>('/procedure-machines', { params });
    return res.data;
  },

  getById: async (id: string): Promise<ProcedureMachineItem> => {
    const res = await axiosClient.get<ProcedureMachineItem>(`/procedure-machines/${id}`);
    return res.data;
  },

  create: async (input: SaveProcedureMachineInput): Promise<ProcedureMachineItem> => {
    const res = await axiosClient.post<ProcedureMachineItem>('/procedure-machines', input);
    return res.data;
  },

  update: async (id: string, input: SaveProcedureMachineInput): Promise<ProcedureMachineItem> => {
    const res = await axiosClient.put<ProcedureMachineItem>(`/procedure-machines/${id}`, input);
    return res.data;
  },

  setStatus: async (
    id: string,
    status: 'active' | 'maintenance' | 'retired'
  ): Promise<ProcedureMachineItem> => {
    const res = await axiosClient.patch<ProcedureMachineItem>(
      `/procedure-machines/${id}/status`,
      { status }
    );
    return res.data;
  },

  regenerateKey: async (id: string): Promise<ProcedureMachineItem> => {
    const res = await axiosClient.post<ProcedureMachineItem>(
      `/procedure-machines/${id}/regenerate-key`
    );
    return res.data;
  },

  getAvailability: async (params: {
    procedureDate: string;
    serviceId?: string;
    departmentId?: string;
    facilityId?: string;
    startTime?: string;
    endTime?: string;
    excludeSlipId?: string;
  }): Promise<ProcedureMachineAvailability[]> => {
    const query: Record<string, string> = { procedureDate: params.procedureDate };
    if (params.serviceId) query.serviceId = params.serviceId;
    if (params.departmentId) query.departmentId = params.departmentId;
    if (params.facilityId) query.facilityId = params.facilityId;
    if (params.startTime) query.startTime = params.startTime;
    if (params.endTime) query.endTime = params.endTime;
    if (params.excludeSlipId) query.excludeSlipId = params.excludeSlipId;
    const res = await axiosClient.get<ProcedureMachineAvailability[]>(
      '/procedure-machines/availability',
      { params: query }
    );
    return res.data;
  },
};

export const machineGatewayApi = {
  getDashboard: async (filter?: {
    facilityId?: string;
    departmentId?: string;
  }): Promise<SimulatorDashboardResponse> => {
    const params: Record<string, string> = {};
    if (filter?.facilityId) params.facilityId = filter.facilityId;
    if (filter?.departmentId) params.departmentId = filter.departmentId;
    const res = await gatewayClient.get<SimulatorDashboardResponse>(
      '/machine-gateway/simulator-dashboard',
      { params }
    );
    return res.data;
  },

  preCheck: async (
    machineApiKey: string,
    slipId?: string
  ): Promise<MachinePreCheckResult> => {
    const res = await gatewayClient.post<MachinePreCheckResult>(
      '/machine-gateway/pre-check',
      { slipId: slipId || null },
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  bindSlip: async (
    machineApiKey: string,
    payload: { slipId: string; timeScale?: number; isSimulated?: boolean }
  ): Promise<ProcedureExecutionSessionSync> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync>(
      '/machine-gateway/sessions/bind',
      {
        slipId: payload.slipId,
        timeScale: payload.timeScale ?? 1,
        isSimulated: payload.isSimulated ?? true,
      },
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  startSession: async (
    machineApiKey: string,
    payload: { sessionId: string; operatorStaffCode: string; timeScale?: number }
  ): Promise<ProcedureExecutionSessionSync> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync>(
      '/machine-gateway/sessions/start',
      payload,
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  pauseSession: async (
    machineApiKey: string,
    sessionId: string
  ): Promise<ProcedureExecutionSessionSync> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync>(
      '/machine-gateway/sessions/pause',
      { sessionId },
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  resumeSession: async (
    machineApiKey: string,
    sessionId: string
  ): Promise<ProcedureExecutionSessionSync> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync>(
      '/machine-gateway/sessions/resume',
      { sessionId },
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  changeTimeScale: async (
    machineApiKey: string,
    sessionId: string,
    timeScale: number
  ): Promise<ProcedureExecutionSessionSync> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync>(
      '/machine-gateway/sessions/time-scale',
      { sessionId, timeScale },
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  heartbeat: async (
    machineApiKey: string,
    payload?: { sessionId?: string; telemetryJson?: string }
  ): Promise<ProcedureExecutionSessionSync | null> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync | null>(
      '/machine-gateway/sessions/heartbeat',
      payload ?? {},
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  completeSession: async (
    machineApiKey: string,
    payload: { sessionId: string; telemetrySummaryJson?: string }
  ): Promise<ProcedureExecutionSessionSync> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync>(
      '/machine-gateway/sessions/complete',
      payload,
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },

  abortSession: async (
    machineApiKey: string,
    payload: { sessionId: string; reason: string }
  ): Promise<ProcedureExecutionSessionSync> => {
    const res = await gatewayClient.post<ProcedureExecutionSessionSync>(
      '/machine-gateway/sessions/abort',
      payload,
      { headers: { 'X-Machine-Key': machineApiKey } }
    );
    return res.data;
  },
};
