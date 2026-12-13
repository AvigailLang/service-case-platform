import type { Agent, BotResponse, Customer, Dashboard, KbArticle, Meta, Status, Ticket, TicketDetail, TicketFilters } from './types';

async function request<T>(method: 'GET' | 'POST', url: string, body?: unknown): Promise<T> {
  const res = await fetch(url, {
    method,
    headers: body !== undefined ? { 'Content-Type': 'application/json' } : undefined,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  const data = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error((data as { error?: string }).error ?? `HTTP ${res.status}`);
  return data as T;
}

const get = <T,>(url: string) => request<T>('GET', url);
const post = <T,>(url: string, body: unknown = {}) => request<T>('POST', url, body);

export const api = {
  meta: () => get<Meta>('/api/meta'),
  customers: () => get<Customer[]>('/api/customers'),
  agents: () => get<Agent[]>('/api/agents'),
  dashboard: () => get<Dashboard>('/api/dashboard'),
  tickets: (f: Partial<TicketFilters>) => {
    const params = new URLSearchParams(Object.entries(f).filter(([, v]) => v) as [string, string][]);
    return get<Ticket[]>(`/api/tickets?${params}`);
  },
  ticket: (id: number) => get<TicketDetail>(`/api/tickets/${id}`),
  createTicket: (body: { customerId: number; category: string; severity: string; title: string; description: string }) => post<TicketDetail>('/api/tickets', body),
  changeStatus: (id: number, status: Status, actor?: string) => post<TicketDetail>(`/api/tickets/${id}/status`, { status, actor }),
  comment: (id: number, body: string, internal: boolean, author?: string) => post<TicketDetail>(`/api/tickets/${id}/comments`, { body, internal, author }),
  assign: (id: number, agentId?: number) => post<TicketDetail>(`/api/tickets/${id}/assign`, { agentId: agentId ?? null, actor: 'מנהל/ת צוות' }),
  setOnline: (id: number, online: boolean) => post<Agent>(`/api/agents/${id}/online`, { online }),
  kb: (q?: string) => get<KbArticle[]>(`/api/kb${q ? `?q=${encodeURIComponent(q)}` : ''}`),
  botAsk: (customerId: number, text: string) => post<BotResponse>('/api/bot/ask', { customerId, text }),
  botFeedback: (sessionId: number, helpful: boolean, articleId?: number) => post<BotResponse>('/api/bot/feedback', { sessionId, helpful, articleId: articleId ?? null }),
  advance: (minutes: number) => post<{ now: number; offset: number }>('/api/sim/advance', { minutes }),
};
