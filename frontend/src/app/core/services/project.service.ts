import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ProjectDetail, ProjectMember, ProjectSummary, SaveProjectRequest } from '../models/project.models';

@Injectable({ providedIn: 'root' })
export class ProjectService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/projects`;

  getMine(): Observable<ProjectSummary[]> {
    return this.http.get<ProjectSummary[]>(this.baseUrl);
  }

  get(id: number): Observable<ProjectDetail> {
    return this.http.get<ProjectDetail>(`${this.baseUrl}/${id}`);
  }

  create(request: SaveProjectRequest): Observable<ProjectDetail> {
    return this.http.post<ProjectDetail>(this.baseUrl, request);
  }

  update(id: number, request: SaveProjectRequest): Observable<ProjectDetail> {
    return this.http.put<ProjectDetail>(`${this.baseUrl}/${id}`, request);
  }

  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  addMember(id: number, email: string): Observable<ProjectMember> {
    return this.http.post<ProjectMember>(`${this.baseUrl}/${id}/members`, { email });
  }

  removeMember(id: number, userId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}/members/${userId}`);
  }
}
