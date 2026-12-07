import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Task } from '../../core/models/task.models';
import { TaskCardComponent } from './task-card.component';

const task = (overrides: Partial<Task> = {}): Task => ({
  id: 1,
  projectId: 1,
  title: 'Fix login',
  description: null,
  status: 'Todo',
  priority: 'High',
  dueDate: '2030-01-15',
  position: 0,
  assigneeId: 2,
  assigneeName: 'Ada Lovelace',
  createdById: 1,
  createdByName: 'Owner',
  commentCount: 0,
  isOverdue: false,
  createdAtUtc: '2030-01-01T00:00:00Z',
  updatedAtUtc: null,
  rowVersion: 'AAAAAAAAB9E=',
  ...overrides,
});

describe('TaskCardComponent', () => {
  let fixture: ComponentFixture<TaskCardComponent>;

  const render = (t: Task): HTMLElement => {
    fixture.componentRef.setInput('task', t);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  beforeEach(() => {
    fixture = TestBed.createComponent(TaskCardComponent);
  });

  it('shows title, priority and the assignee initials', () => {
    const el = render(task());

    expect(el.querySelector('.title')?.textContent).toContain('Fix login');
    expect(el.querySelector('.priority')?.classList).toContain('priority-High');
    expect(el.querySelector('.avatar')?.textContent?.trim()).toBe('AL');
  });

  it('flags overdue tasks', () => {
    const el = render(task({ isOverdue: true }));

    expect(el.querySelector('.due')?.classList).toContain('overdue');
  });

  it('shows the comment count only when there are comments', () => {
    expect(render(task()).querySelector('.comments')).toBeNull();
    expect(render(task({ commentCount: 3 })).querySelector('.comments')?.textContent).toContain('3');
  });

  it('renders unassigned tasks with a placeholder avatar', () => {
    const el = render(task({ assigneeId: null, assigneeName: null }));

    expect(el.querySelector('.avatar')?.classList).toContain('unassigned');
  });
});
