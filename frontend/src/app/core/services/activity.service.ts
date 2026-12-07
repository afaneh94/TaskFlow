import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Activity } from '../models/activity.models';
import { Paged } from '../models/notification.models';

@Injectable({ providedIn: 'root' })
export class ActivityService {
  private readonly http = inject(HttpClient);

  getForProject(projectId: number, page = 1, pageSize = 15): Observable<Paged<Activity>> {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<Paged<Activity>>(`${environment.apiUrl}/projects/${projectId}/activity`, { params });
  }
}
