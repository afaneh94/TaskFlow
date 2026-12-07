import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { ProjectService } from '../../core/services/project.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProjectDetail } from '../../core/models/project.models';

export interface ProjectDialogData {
  project?: { id: number; name: string; description: string | null };
}

/** Create / edit a project. Closes with the saved ProjectDetail. */
@Component({
  selector: 'app-project-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ isEdit ? 'Edit project' : 'New project' }}</h2>
    <form [formGroup]="form" (ngSubmit)="save()">
      <mat-dialog-content>
        <mat-form-field appearance="outline" class="full-width">
          <mat-label>Name</mat-label>
          <input matInput formControlName="name" maxlength="100" cdkFocusInitial />
          @if (form.controls.name.hasError('required')) { <mat-error>Name is required.</mat-error> }
        </mat-form-field>
        <mat-form-field appearance="outline" class="full-width">
          <mat-label>Description</mat-label>
          <textarea matInput formControlName="description" rows="4" maxlength="2000"></textarea>
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>Cancel</button>
        <button mat-flat-button type="submit" [disabled]="saving()">{{ isEdit ? 'Save' : 'Create' }}</button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `mat-dialog-content { min-width: min(480px, 80vw); padding-top: 8px !important; }`,
})
export class ProjectDialogComponent {
  private readonly data = inject<ProjectDialogData>(MAT_DIALOG_DATA, { optional: true }) ?? {};
  private readonly dialogRef = inject(MatDialogRef<ProjectDialogComponent, ProjectDetail>);
  private readonly projects = inject(ProjectService);
  private readonly notifications = inject(NotificationService);

  protected readonly isEdit = !!this.data.project;
  protected readonly saving = signal(false);
  protected readonly form = inject(NonNullableFormBuilder).group({
    name: [this.data.project?.name ?? '', [Validators.required, Validators.maxLength(100)]],
    description: [this.data.project?.description ?? ''],
  });

  protected save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.saving.set(true);
    const { name, description } = this.form.getRawValue();
    const request = { name, description: description || null };
    const call = this.data.project ? this.projects.update(this.data.project.id, request) : this.projects.create(request);

    call.subscribe({
      next: (project) => this.dialogRef.close(project),
      error: (err) => {
        this.notifications.error(err);
        this.saving.set(false);
      },
    });
  }
}
