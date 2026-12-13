namespace ServiceDesk.Api.Domain;

public enum CustomerTier { Platinum, Gold, Silver, Standard }

public enum Severity { Critical, High, Medium, Low }

public enum Priority { P1, P2, P3, P4 }

public enum Category { Network, Hardware, Software, Email, Access, Security, Billing }

public enum Team { Infra, Apps, Security }

public enum TicketStatus { New, Assigned, InProgress, WaitingCustomer, Resolved, Closed }

public enum SlaState { OnTrack, Met, Paused, AtRisk, Breached }

public enum AgentRole { Agent, Manager, Director }

public enum Channel { Portal, Bot }

public enum BotOutcome { Pending, Deflected, TicketCreated }
