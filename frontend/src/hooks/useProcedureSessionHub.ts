import { useEffect, useRef, useState } from 'react';
import * as signalR from '@microsoft/signalr';
import { useAuthStore } from '../store/useAuthStore';
import type { ProcedureExecutionSessionSync } from '../types/procedureMachine';

export type HubConnectionStatus = 'connecting' | 'connected' | 'reconnecting' | 'disconnected';

interface UseProcedureSessionHubOptions {
  enabled?: boolean;
  slipId?: string | null;
  simulatorRoom?: boolean;
  onSessionUpdated?: (payload: ProcedureExecutionSessionSync) => void;
  onSlipChanged?: (payload: {
    slipId: string;
    status: string;
    message?: string | null;
    serverNowUtc?: string;
  }) => void;
}

export function useProcedureSessionHub({
  enabled = true,
  slipId,
  simulatorRoom = false,
  onSessionUpdated,
  onSlipChanged,
}: UseProcedureSessionHubOptions): HubConnectionStatus {
  const [status, setStatus] = useState<HubConnectionStatus>('disconnected');
  const sessionCbRef = useRef(onSessionUpdated);
  const slipCbRef = useRef(onSlipChanged);

  sessionCbRef.current = onSessionUpdated;
  slipCbRef.current = onSlipChanged;

  useEffect(() => {
    if (!enabled) {
      setStatus('disconnected');
      return;
    }

    let cancelled = false;
    setStatus('connecting');

    const hubUrl = simulatorRoom
      ? '/hubs/procedure-sessions?mode=simulator'
      : '/hubs/procedure-sessions';

    const builder = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, {
        accessTokenFactory: simulatorRoom
          ? undefined
          : () => useAuthStore.getState().session?.accessToken || '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 15000])
      .configureLogging(signalR.LogLevel.Warning);

    const connection = builder.build();

    const joinTargetGroups = async () => {
      try {
        if (simulatorRoom) {
          await connection.invoke('JoinSimulatorRoom');
        }
        if (slipId) {
          await connection.invoke('JoinSlip', slipId);
        }
      } catch {
        // Ignore transient group join error; next reconnect will retry
      }
    };

    connection.on('ProcedureSessionUpdated', (payload: ProcedureExecutionSessionSync) => {
      sessionCbRef.current?.(payload);
    });

    connection.on(
      'ProcedureSlipChanged',
      (payload: { slipId: string; status: string; message?: string | null; serverNowUtc?: string }) => {
        slipCbRef.current?.(payload);
      }
    );

    connection.onreconnecting(() => {
      if (!cancelled) setStatus('reconnecting');
    });

    connection.onreconnected(() => {
      if (!cancelled) {
        setStatus('connected');
        void joinTargetGroups();
      }
    });

    connection.onclose(() => {
      if (!cancelled) setStatus('disconnected');
    });

    void connection
      .start()
      .then(() => {
        if (cancelled) return;
        setStatus('connected');
        return joinTargetGroups();
      })
      .catch(() => {
        if (!cancelled) setStatus('disconnected');
      });

    return () => {
      cancelled = true;
      void connection.stop().catch(() => {});
    };
  }, [enabled, slipId, simulatorRoom]);

  return status;
}
