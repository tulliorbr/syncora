// Wire types mirroring backend/src/Syncora.Api/Shared/Dtos.cs (SPEC-RT §6, FR-X-009).

export type Guid = string
export type ProjectRole = 'Viewer' | 'Editor' | 'ProjectAdmin'
export type OrgRole = 'Member' | 'Admin' | 'Owner'
export type Priority = 'none' | 'low' | 'medium' | 'high' | 'urgent'
export type ColumnCategory = 'todo' | 'in_progress' | 'done'
export type TaskField = 'title' | 'description' | 'priority' | 'dueDate' | 'position'

export interface FieldVersions {
  title: number
  description: number
  priority: number
  dueDate: number
  position: number
}

export interface Task {
  id: Guid
  projectId: Guid
  boardId: Guid
  columnId: Guid
  number: number
  key: string
  title: string
  description: string | null
  priority: Priority
  dueDate: string | null
  rank: string
  assigneeIds: Guid[]
  labelIds: Guid[]
  commentCount: number
  createdBy: Guid
  createdAt: string
  updatedAt: string
  completedAt: string | null
  archivedAt: string | null
  version: number
  fieldVersions: FieldVersions
}

export interface Column {
  id: Guid
  boardId: Guid
  name: string
  category: ColumnCategory
  rank: string
  wipLimit: number | null
  archivedAt: string | null
  version: number
}

export interface Board {
  id: Guid
  projectId: Guid
  name: string
  archivedAt: string | null
  version: number
}

export interface Label {
  id: Guid
  projectId: Guid
  name: string
  color: string
  archivedAt: string | null
}

export interface Project {
  id: Guid
  orgId: Guid
  name: string
  key: string
  description: string | null
  createdAt: string
  archivedAt: string | null
  version: number
  keyLocked: boolean
}

export interface Member {
  userId: Guid
  displayName: string
  email: string
  avatarColor: string
  role: ProjectRole
  via: string
}

export interface BoardSnapshot {
  board: Board
  columns: Column[]
  tasks: Task[]
  labels: Label[]
  members: Member[]
  project: Project
  myRole: ProjectRole
  seq: number
  truncated: boolean
}

export interface Comment {
  id: Guid
  taskId: Guid
  authorId: Guid
  authorName: string
  body: string | null
  createdAt: string
  editedAt: string | null
  deletedAt: string | null
  version: number
  mentions: Guid[]
}

export interface Mutation<T> {
  data: T
  seq: number
}

export interface Page<T> {
  items: T[]
  nextCursor: string | null
}

export interface MeOrg {
  id: Guid
  name: string
  slug: string
  role: OrgRole
}

export interface Me {
  id: Guid
  email: string
  displayName: string
  avatarColor: string
  lastOrgId: Guid | null
  orgs: MeOrg[]
}

export interface ProjectListItem {
  project: Project
  role: ProjectRole
  openTasks: number
  myOpenTasks: number
}

export interface ProjectDetails {
  project: Project
  myRole: ProjectRole
  boards: Board[]
  seq: number
}

export interface PresenceUser {
  userId: Guid
  displayName: string
  avatarColor: string
}

export interface EventEnvelope<P = Record<string, unknown>> {
  eventId: Guid
  type: string
  version: number
  projectId: Guid
  seq: number
  occurredAt: string
  actor: { userId: Guid | null; displayName: string }
  resource: { type: string; id: Guid; version: number | null }
  commandId: string | null
  correlationId: string | null
  payload: P
}

export interface EventsPage {
  events: EventEnvelope[]
  currentSeq: number
  hasMore: boolean
}

export interface Notification {
  id: Guid
  projectId: Guid
  type: 'Mentioned' | 'TaskAssigned' | 'CommentOnAssignedTask' | 'AddedToProject'
  eventId: Guid
  data: {
    actorName?: string
    taskId?: Guid
    taskKey?: string
    taskTitle?: string
    projectId?: Guid
    projectKey?: string
    orgId?: Guid
    excerpt?: string
    projectName?: string
  }
  createdAt: string
  readAt: string | null
}

export interface InviteResult {
  invitation: { id: Guid; email: string } | null
  link: string | null
  addedDirectly: boolean
}

export const roleRank: Record<ProjectRole, number> = { Viewer: 1, Editor: 2, ProjectAdmin: 3 }
export const can = (role: ProjectRole | undefined, needed: ProjectRole) => !!role && roleRank[role] >= roleRank[needed]
