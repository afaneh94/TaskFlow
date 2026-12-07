export type ProjectRole = 'Owner' | 'Member';

export interface ProjectSummary {
  id: number;
  name: string;
  description: string | null;
  myRole: ProjectRole;
  memberCount: number;
  taskCount: number;
  doneCount: number;
  createdAtUtc: string;
}

export interface ProjectMember {
  userId: number;
  email: string;
  displayName: string;
  role: ProjectRole;
  joinedAtUtc: string;
}

export interface ProjectDetail {
  id: number;
  name: string;
  description: string | null;
  myRole: ProjectRole;
  createdAtUtc: string;
  members: ProjectMember[];
}

export interface SaveProjectRequest {
  name: string;
  description: string | null;
}
