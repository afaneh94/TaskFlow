import { Component, inject, OnInit, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { filter, switchMap } from 'rxjs';
import { MatCardModule } from '@angular/material/card';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatDialog } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { ProjectService } from '../../core/services/project.service';
import { NotificationService } from '../../core/services/notification.service';
import { ProjectSummary } from '../../core/models/project.models';
import { ProjectDialogComponent, ProjectDialogData } from './project-dialog.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../shared/confirm-dialog.component';

@Component({
  selector: 'app-project-list',
  imports: [RouterLink, MatCardModule, MatButtonModule, MatIconModule, MatMenuModule, MatProgressBarModule],
  templateUrl: './project-list.component.html',
  styleUrl: './project-list.component.scss',
})
export class ProjectListComponent implements OnInit {
  private readonly projectService = inject(ProjectService);
  private readonly notifications = inject(NotificationService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);

  protected readonly projects = signal<ProjectSummary[]>([]);
  protected readonly loading = signal(true);

  ngOnInit(): void {
    this.load();
  }

  protected progress(p: ProjectSummary): number {
    return p.taskCount === 0 ? 0 : Math.round((p.doneCount / p.taskCount) * 100);
  }

  protected create(): void {
    this.dialog
      .open(ProjectDialogComponent, { data: {} satisfies ProjectDialogData })
      .afterClosed()
      .pipe(filter(Boolean))
      .subscribe((project) => {
        this.notifications.success('Project created');
        this.router.navigate(['/projects', project.id]);
      });
  }

  protected edit(project: ProjectSummary): void {
    this.dialog
      .open(ProjectDialogComponent, { data: { project } satisfies ProjectDialogData })
      .afterClosed()
      .pipe(filter(Boolean))
      .subscribe(() => {
        this.notifications.success('Project updated');
        this.load();
      });
  }

  protected remove(project: ProjectSummary): void {
    const data: ConfirmDialogData = {
      title: 'Delete project?',
      message: `"${project.name}" and all of its ${project.taskCount} tasks will be permanently deleted.`,
    };
    this.dialog
      .open(ConfirmDialogComponent, { data })
      .afterClosed()
      .pipe(
        filter(Boolean),
        switchMap(() => this.projectService.delete(project.id)),
      )
      .subscribe({
        next: () => {
          this.notifications.success('Project deleted');
          this.projects.update((list) => list.filter((p) => p.id !== project.id));
        },
        error: (err) => this.notifications.error(err),
      });
  }

  private load(): void {
    this.projectService.getMine().subscribe({
      next: (projects) => {
        this.projects.set(projects);
        this.loading.set(false);
      },
      error: (err) => {
        this.notifications.error(err, 'Could not load projects.');
        this.loading.set(false);
      },
    });
  }
}
