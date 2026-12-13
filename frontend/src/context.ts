import { createContext, useContext } from 'react';
import type { Agent, Customer, Meta, TicketFilters } from './types';

export interface AppContextValue {
  meta: Meta;
  customers: Customer[];
  agents: Agent[];
  /** Increments (debounced) on every live server event – pages refetch when it changes. */
  version: number;
  openTicket: (id: number) => void;
  toast: (message: string, kind?: '' | 'ok' | 'escalated') => void;
  filters: TicketFilters;
  setFilters: (f: TicketFilters) => void;
}

export const AppContext = createContext<AppContextValue | null>(null);

export function useApp(): AppContextValue {
  const ctx = useContext(AppContext);
  if (!ctx) throw new Error('useApp must be used inside <AppContext.Provider>');
  return ctx;
}
