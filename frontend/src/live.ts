import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type { LiveEvent } from './types';

// ---------------------------------------------------------------- server clock
// The server may run with a "time machine" offset, so countdowns use server time, not local time.
let skew = 0;
let tick = Date.now();
const tickListeners = new Set<() => void>();
setInterval(() => {
  tick = Date.now();
  tickListeners.forEach((l) => l());
}, 1000);

export const syncServerClock = (serverNow: number) => { skew = serverNow - Date.now(); };
export const serverNow = () => Date.now() + skew;
export const clockOffsetFromWall = () => skew;

/** Re-renders the calling component once a second (single shared timer) and returns server "now". */
export function useServerNow(): number {
  useSyncExternalStore((cb) => { tickListeners.add(cb); return () => tickListeners.delete(cb); }, () => tick);
  return serverNow();
}

// ---------------------------------------------------------------- SignalR
const connection = new HubConnectionBuilder()
  .withUrl('/hubs/live')
  .withAutomaticReconnect()
  .configureLogging(LogLevel.Warning)
  .build();

const eventListeners = new Set<(e: LiveEvent) => void>();
connection.on('event', (e: LiveEvent) => eventListeners.forEach((l) => l(e)));

let starting: Promise<void> | null = null;
function ensureStarted() {
  if (connection.state === HubConnectionState.Disconnected && !starting) {
    starting = connection.start().catch(() => undefined).finally(() => { starting = null; });
  }
}

/** Subscribe to live server events (ticket created / escalated / updated ...). */
export function useLiveEvents(handler: (e: LiveEvent) => void) {
  const ref = useRef(handler);
  ref.current = handler;
  useEffect(() => {
    ensureStarted();
    const l = (e: LiveEvent) => ref.current(e);
    eventListeners.add(l);
    return () => { eventListeners.delete(l); };
  }, []);
}

export function useConnectionState(): boolean {
  const [connected, setConnected] = useState(connection.state === HubConnectionState.Connected);
  useEffect(() => {
    ensureStarted();
    const id = setInterval(() => setConnected(connection.state === HubConnectionState.Connected), 1000);
    return () => clearInterval(id);
  }, []);
  return connected;
}
