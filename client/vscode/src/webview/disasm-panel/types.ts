/** A single cheat entry from the CheatCodeArchive. */
export interface ArchiveCheat {
  name: string;
  author?: string;
  notes?: string;
  codes: string[];
  enabled: boolean;
}

/** A file launch setting (`codedesigner.ps2Emulator.<key>`) as the Connection section shows it. */
export interface LaunchSummaryFile {
  key: 'path' | 'bios' | 'nvram' | 'disc' | 'elf';
  /** As set; empty when unset. */
  value: string;
  /** Set and found on disk. */
  exists: boolean;
}

/** The launch settings as the Connection section shows them. */
export interface LaunchSummary {
  files: LaunchSummaryFile[];
  /** The options Run passes after the files, e.g. `--debug-server 127.0.0.1:28100 --window`. */
  options: string;
  /** Why Run cannot start, or empty. */
  problem: string;
}

export interface SnapshotEntry {
  label: string;
  timestamp: string;
  path: string;
  name: string;
  date: string;
  isoName: string;
  /** Disc serial (e.g. "SCUS-97275"), when known. */
  serial?: string;
  /** Disc CRC (8 hex chars), when known. */
  crc?: string;
  /** Save slot, when the snapshot has one. */
  slot?: string;
  /** Bytes of memory the snapshot holds. */
  sizeBytes?: number;
  /** File modification time in ms since epoch — used for stable date sorting. */
  mtimeMs?: number;
}

export interface DiscElfEntry {
  Path: string;
  Name: string;
  Size: number;
  IsBootElf: boolean;
}

/** One entry in the PC navigation history (server-recorded). */
export interface NavHistoryEntry {
  address: string;
  label?: string;
  /** 'user' for manual navigations, 'mcp' for AI-driven ones. */
  source: string;
  timestamp: string;
}

/** A label from the active label set, slimmed for the Recent Labels list. */
export interface RecentLabelEntry {
  name: string;
  type: string;
  address: string;
}

/** Reachability of a single Multiplayer server port. */
export interface ServerStatus {
  name: string;
  port: number;
  online: boolean;
}

/** Multiplayer server reachability + packet-capture state. */
export interface NetworkStatus {
  servers: ServerStatus[];
  capturing: boolean;
}

/** An AI agent profile, slimmed for the Agents list. */
export interface AgentSummary {
  id: number;
  name: string;
  description: string;
  /** True when this agent is the team lead (only one agent at a time). */
  isLead: boolean;
  /** Webview URI of the agent's profile picture, or '' when no match. */
  imageUri: string;
}

/** An orchestration plan, slimmed for the Orchestration list. */
export interface OrchestrationSummary {
  id: number;
  name: string;
  description: string;
  /** True when this plan is the active one (only one plan at a time). */
  isActive: boolean;
}
