import { Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { ProjectService } from '../../core/services/project.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProjectDetail, ProjectMember } from '../../core/models/project.models';
import { initials } from '../../shared/task-meta';

export interface MembersDialogData {
  project: ProjectDetail;
}

/** Lists project members; owners can invite registered users by email and remove members. Closes with `true` if anything changed. */
@Component({
  selector: 'app-members-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatIconModule, MatListModule],
  template: `
    <h2 mat-dialog-title>Members</h2>
    <mat-dialog-content>
      @if (isOwner) {
        <form class="invite" (ngSubmit)="invite()">
          <mat-form-field appearance="outline" class="full-width" subscriptSizing="dynamic">
            <mat-label>Invite by email</mat-label>
            <input matInput type="email" [formControl]="email" placeholder="teammate@example.com" />
            <mat-hint>The person must already have a TaskFlow account.</mat-hint>
          </mat-form-field>
          <button mat-flat-button type="submit" [disabled]="email.invalid || busy()">Invite</button>
        </form>
      }

      <mat-list>
        @for (m of members(); track m.userId) {
          <mat-list-item>
            <span matListItemAvatar class="avatar">{{ initials(m.displayName) }}</span>
            <span matListItemTitle>{{ m.displayName }} <span class="role">{{ m.role }}</span></span>
            <span matListItemLine class="muted">{{ m.email }}</span>
            @if (isOwner && m.role !== 'Owner') {
              <button mat-icon-button matListItemMeta (click)="remove(m)" [attr.aria-label]="'Remove ' + m.displayName">
                <mat-icon>person_remove</mat-icon>
              </button>
            }
          </mat-list-item>
        }
      </mat-list>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button (click)="close()">Close</button>
    </mat-dialog-actions>
  `,
  styles: `
    .invite { display: flex; gap: 8px; align-items: flex-start; padding-top: 8px; margin-bottom: 8px; button { margin-top: 10px; } }
    .avatar { display: grid !important; place-items: center; background: var(--tf-primary); color: #fff; font-size: 12px; font-weight: 600; }
    .role { font-size: 11px; color: var(--tf-muted); margin-left: 6px; }
  `,
})
export class MembersDialogComponent {
  private readonly data = inject<MembersDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef = inject(MatDialogRef<MembersDialogComponent, boolean>);
  private readonly projects = inject(ProjectService);
  private readonly notifications = inject(NotificationService);

  protected readonly isOwner = this.data.project.myRole === 'Owner';
  protected readonly members = signal<ProjectMember[]>(this.data.project.members);
  protected readonly busy = signal(false);
  protected readonly initials = initials;
  protected readonly email = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] });

  private changed = false;

  protected invite(): void {
    if (this.email.invalid) return;
    this.busy.set(true);
    this.projects.addMember(this.data.project.id, this.email.value).subscribe({
      next: (member) => {
        this.members.update((list) => [...list, member]);
        this.notifications.success(`${member.displayName} added to the project`);
        this.email.reset();
        this.changed = true;
        this.busy.set(false);
      },
      error: (err) => {
        this.notifications.error(err);
        this.busy.set(false);
      },
    });
  }

  protected remove(member: ProjectMember): void {
    this.projects.removeMember(this.data.project.id, member.userId).subscribe({
      next: () => {
        this.members.update((list) => list.filter((m) => m.userId !== member.userId));
        this.notifications.success(`${member.displayName} removed`);
        this.changed = true;
      },
      error: (err) => this.notifications.error(err),
    });
  }

  protected close(): void {
    this.dialogRef.close(this.changed);
  }
}
