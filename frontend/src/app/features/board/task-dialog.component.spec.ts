import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { environment } from '../../../environments/environment';
import { Task } from '../../core/models/task.models';
import { TaskDialogComponent, TaskDialogData } from './task-dialog.component';

const api = environment.apiUrl;

const existing: Task = {
  id: 42, projectId: 1, title: 'Original', description: null, status: 'Todo', priority: 'Medium',
  dueDate: null, position: 0, assigneeId: null, assigneeName: null, createdById: 1, createdByName: 'Owner',
  commentCount: 0, isOverdue: false, createdAtUtc: '2030-01-01T00:00:00Z', updatedAtUtc: null, rowVersion: 'v1',
};

describe('TaskDialogComponent', () => {
  let fixture: ComponentFixture<TaskDialogComponent>;
  let http: HttpTestingController;
  let closedWith: unknown;

  beforeEach(() => {
    closedWith = undefined;
    const data: TaskDialogData = {
      projectId: 1, task: existing, defaultStatus: 'Todo', members: [], isOwner: true, currentUserId: 1,
    };
    TestBed.configureTestingModule({
      imports: [TaskDialogComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideNoopAnimations(),
        provideNativeDateAdapter(),
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: MatDialogRef, useValue: { close: (r: unknown) => (closedWith = r) } },
      ],
    });
    fixture = TestBed.createComponent(TaskDialogComponent);
    http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
    http.expectOne(`${api}/tasks/42/comments`).flush([]);
  });

  afterEach(() => http.verify());

  const el = (): HTMLElement => fixture.nativeElement as HTMLElement;
  const submit = () => el().querySelector<HTMLFormElement>('#task-form')?.dispatchEvent(new Event('submit'));

  it('sends the row version it loaded when saving', () => {
    submit();

    const req = http.expectOne(`${api}/tasks/42`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.body.rowVersion).toBe('v1');
    req.flush({ ...existing, rowVersion: 'v2' });
    expect(closedWith).toBe('saved');
  });

  it('shows a conflict banner on 409 and keeps the dialog open', () => {
    submit();
    http.expectOne(`${api}/tasks/42`).flush({ title: 'Conflict' }, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();

    expect(el().querySelector('[data-testid="conflict-banner"]')).not.toBeNull();
    expect(closedWith).toBeUndefined();
  });

  it('reload latest adopts the server version so the next save succeeds', () => {
    submit();
    http.expectOne(`${api}/tasks/42`).flush(null, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();

    el().querySelector<HTMLButtonElement>('[data-testid="conflict-banner"] button')?.click();
    http.expectOne(`${api}/tasks/42`).flush({ ...existing, title: 'Their title', rowVersion: 'v7' });
    fixture.detectChanges();

    expect(el().querySelector('[data-testid="conflict-banner"]')).toBeNull();
    expect(el().querySelector<HTMLInputElement>('input[formcontrolname="title"]')?.value).toBe('Their title');

    submit();
    const save = http.expectOne(`${api}/tasks/42`);
    expect(save.request.body.rowVersion).toBe('v7');
    save.flush({ ...existing, rowVersion: 'v8' });
  });
});
