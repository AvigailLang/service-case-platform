// Wire types – mirror the C# DTOs in backend/ServiceDesk.Api/Contracts/Dtos.cs

export type Tier = 'PLATINUM' | 'GOLD' | 'SILVER' | 'STANDARD';
export type Severity = 'CRITICAL' | 'HIGH' | 'MEDIUM' | 'LOW';
export type Priority = 'P1' | 'P2' | 'P3' | 'P4';
export type Category = 'NETWORK' | 'HARDWARE' | 'SOFTWARE' | 'EMAIL' | 'ACCESS' | 'SECURITY' | 'BILLING';
export type TeamCode = 'INFRA' | 'APPS' | 'SECURITY';
export type Status = 'NEW' | 'ASSIGNED' | 'IN_PROGRESS' | 'WAITING_CUSTOMER' | 'RESOLVED' | 'CLOSED';
export type SlaState = 'ON_TRACK' | 'MET' | 'PAUSED' | 'AT_RISK' | 'BREACHED';
export type Role = 'AGENT' | 'MANAGER' | 'DIRECTOR';

export const PRIORITIES: Priority[] = ['P1', 'P2', 'P3', 'P4'];

export interface Meta {
  tiers: Record<Tier, string>;
  severities: Record<Severity, { label: string; hint: string }>;
  categories: Record<Category, { label: string; team: TeamCode }>;
  statuses: Record<Status, string>;
  teams: Record<TeamCode, string>;
  transitions: Record<Status, Status[]>;
  priorityMatrix: Record<Tier, Record<Severity, Priority>>;
  slaPolicy: Record<Priority, { responseMin: number; resolutionMin: number }>;
  routingWeights: Record<Priority, RoutingWeights>;
  aiEnabled: boolean;
  now: number;
  clockOffset: number;
}

export interface Customer { id: number; name: string; tier: Tier; industry?: string }
export interface AgentRef { id: number; name: string; color: string; role: Role }

export interface SlaTimer { dueAt: number; remainingMs: number; pct: number; state: SlaState; totalMs: number }
export interface Sla { response: SlaTimer; resolution: SlaTimer; overall: SlaState; isPaused: boolean }

export interface RoutingWeights { expertise: number; availability: number; minSkill: number }
export interface RankedAgent { agentId: number; name: string; skill: number; load: number; maxLoad: number; expertiseScore: number; availabilityScore: number; score: number }
export interface ExcludedAgent { agentId: number; name: string; skill: number; load: number; maxLoad: number; reason: string }
export interface AssignmentTrace { weights: RoutingWeights; ranked: RankedAgent[]; excluded: ExcludedAgent[]; decidedAt: number }
export interface RoutingResult { chosen: RankedAgent | null; ranked: RankedAgent[]; excluded: ExcludedAgent[]; weights: RoutingWeights }

export interface TriageSummary { headline: string; impact: string; severityReason: string; attempted: string; keywords: string[]; nextStep: string }
export interface TriageResult { engine: string; category: Category; categoryConfidence: number | null; severity: Severity; title: string; summary: TriageSummary }

export interface Ticket {
  id: number;
  number: string;
  title: string;
  description: string;
  category: Category;
  severity: Severity;
  priority: Priority;
  status: Status;
  channel: 'PORTAL' | 'BOT';
  customer: { id: number; name: string; tier: Tier };
  assignee: AgentRef | null;
  escalatedTo: AgentRef | null;
  escalationLevel: number;
  aiSummary: TriageSummary | null;
  triageEngine: string | null;
  assignmentTrace: AssignmentTrace | null;
  createdAt: number;
  firstResponseAt: number | null;
  resolvedAt: number | null;
  pausedTotalMs: number;
  sla: Sla;
}

export interface TicketDetail extends Ticket {
  events: { id: number; type: string; actor: string | null; message: string; createdAt: number }[];
  comments: { id: number; author: string; authorType: string; body: string; internal: boolean; createdAt: number }[];
  allowedTransitions: Status[];
  routingPreview: RoutingResult | null;
}

export interface Agent {
  id: number;
  name: string;
  role: Role;
  team: TeamCode | null;
  managerId: number | null;
  avatarColor: string;
  online: boolean;
  maxLoad: number;
  load: number;
  openTickets: number;
  utilization: number | null;
  skills: Partial<Record<Category, number>>;
}

export interface Notification { id: number; message: string; level: number | null; ticketId: number | null; ticketNumber: string | null; recipientName: string | null; createdAt: number }

export interface Dashboard {
  now: number;
  totals: { open: number; breached: number; atRisk: number; escalated: number; unassigned: number; resolved: number };
  slaCompliance: number | null;
  responseCompliance: number | null;
  avgFirstResponseMin: number | null;
  avgResolutionHours: number | null;
  bot: { total: number; deflected: number; deflectionRate: number | null };
  byPriority: Record<Priority, number>;
  byCategory: Record<Category, number>;
  bySla: Record<'ON_TRACK' | 'AT_RISK' | 'BREACHED' | 'PAUSED', number>;
  trend: { label: string; created: number; resolved: number }[];
  hotList: Ticket[];
  agents: Agent[];
  notifications: Notification[];
}

export interface KbArticle { id: number; title: string; category: Category; tags: string[]; content: string; steps: string[]; views: number; helpful: number; notHelpful: number; confidence: number | null }

export interface BotTicketRef { id: number; number: string; priority: Priority; category: Category; severity: Severity; assignee: AgentRef | null; responseDueAt: number; resolutionDueAt: number }
export interface BotResponse { type: 'ARTICLES' | 'TICKET' | 'RESOLVED'; sessionId: number; articles?: KbArticle[]; triage?: TriageResult; ticket?: BotTicketRef; reason?: string }

export interface LiveEvent { type: string; message?: string; ticketId?: number; level?: number }

export interface TicketFilters { scope: 'open' | 'closed' | 'all'; sla: SlaState | ''; priority: Priority | ''; q: string }
